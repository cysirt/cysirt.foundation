using System.Globalization;
using System.Runtime.InteropServices;

namespace cysirt.foundation
{
    /// <summary>
    /// WMI through its COM interfaces of Windows, called through their function tables: trimming switches off the COM support of .NET,
    /// and no library has to be extracted.
    /// </summary>
    /// <remarks>
    /// Only on the thread that created it, it initializes COM of that thread.
    /// </remarks>
    public sealed unsafe partial class CyWmiConnection : IDisposable
    {
        private const int ConnectUseMaxWait = 0x80;
        private const int ReturnImmediately = 0x10;
        private const int ForwardOnly = 0x20;

        // Steps of the wait for the next object, the cancellation is checked between them
        private const int WaitMilliseconds = 500;

        // WBEM_S_TIMEDOUT: no object yet
        private const int TimedOut = 0x40004;

        private const int MultiThreaded = 0x0;
        private const int ChangedMode = unchecked((int)0x80010106);
        private const int InprocServer = 0x1;

        // RPC_C_AUTHN_WINNT, RPC_C_AUTHZ_NONE, RPC_C_AUTHN_LEVEL_CALL, RPC_C_IMP_LEVEL_IMPERSONATE
        private const int AuthenticationWinNt = 10;
        private const int AuthorizationNone = 0;
        private const int AuthenticationLevelCall = 3;
        private const int ImpersonationLevelImpersonate = 3;

        private static readonly Guid WbemLocator = new("4590f811-1d3a-11d0-891f-00aa004b2e24");
        private static readonly Guid IWbemLocator = new("dc12a687-737f-11cf-884d-00aa004b2e24");

        private readonly bool _uninitialize;
        private nint _services;

        /// <param name="path">Namespace, e.g. "\\.\ROOT\StandardCimv2".</param>
        /// <exception cref="CyWmiException">The namespace cannot be opened.</exception>
        public CyWmiConnection(string path)
        {
            var result = CoInitializeEx(0, MultiThreaded);

            // A single-threaded apartment of the caller works as well
            if (result < 0 && result != ChangedMode)
            {
                throw new CyWmiException("Initializing COM", result);
            }

            _uninitialize = result >= 0;

            nint locator = 0;
            var pathString = Marshal.StringToBSTR(path);

            try
            {
                var clsid = WbemLocator;
                var iid = IWbemLocator;

                Check(CoCreateInstance(&clsid, 0, InprocServer, &iid, &locator), "Creating the WMI locator");

                // IWbemLocator::ConnectServer
                nint services;
                Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint, int, nint, nint, nint*, int>)Method(locator, 3))
                    (locator, pathString, 0, 0, 0, ConnectUseMaxWait, 0, 0, &services), $"Connecting to \"{path}\"");

                _services = services;
                SetProxyBlanket(_services);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                Marshal.FreeBSTR(pathString);
                Release(locator);
            }
        }

        /// <summary>
        /// Runs a WQL query; the objects must be disposed.
        /// </summary>
        /// <param name="cancellationToken">Also checked while waiting for the next object.</param>
        /// <exception cref="CyWmiException">The query fails, e.g. an unknown class.</exception>
        /// <exception cref="OperationCanceledException">The query is cancelled.</exception>
        public IEnumerable<CyWmiObject> CreateQuery(string query, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_services == 0, this);

            var enumerator = ExecQuery(query);

            try
            {
                while (Next(enumerator, cancellationToken) is { } item)
                {
                    yield return item;
                }
            }
            finally
            {
                Release(enumerator);
            }
        }

        public void Dispose()
        {
            Release(_services);
            _services = 0;

            if (_uninitialize)
            {
                CoUninitialize();
            }
        }

        /// <summary>
        /// Method of a COM object by its index in the function table (IUnknown: 0 to 2).
        /// </summary>
        internal static void* Method(nint instance, int index) => (*(void***)instance)[index];

        internal static void Release(nint instance)
        {
            if (instance != 0)
            {
                ((delegate* unmanaged[Stdcall]<nint, uint>)Method(instance, 2))(instance);
            }
        }

        /// <exception cref="CyWmiException">The result is an error.</exception>
        internal static void Check(int result, string action)
        {
            if (result < 0)
            {
                throw new CyWmiException(action, result);
            }
        }

        // Calls with the identity of the caller, as WMI requires
        private static void SetProxyBlanket(nint proxy) =>
            Check(CoSetProxyBlanket(proxy, AuthenticationWinNt, AuthorizationNone, 0, AuthenticationLevelCall, ImpersonationLevelImpersonate, 0, 0), "Setting the security of the WMI proxy");

        private nint ExecQuery(string query)
        {
            var language = Marshal.StringToBSTR("WQL");
            var text = Marshal.StringToBSTR(query);

            try
            {
                // IWbemServices::ExecQuery
                nint enumerator;
                Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, int, nint, nint*, int>)Method(_services, 20))
                    (_services, language, text, ReturnImmediately | ForwardOnly, 0, &enumerator), $"Query \"{query}\"");

                SetProxyBlanket(enumerator);

                return enumerator;
            }
            finally
            {
                Marshal.FreeBSTR(language);
                Marshal.FreeBSTR(text);
            }
        }

        /// <returns>Null at the end.</returns>
        private static CyWmiObject? Next(nint enumerator, CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // IEnumWbemClassObject::Next, WBEM_S_FALSE at the end
                nint item;
                uint returned;
                var result = ((delegate* unmanaged[Stdcall]<nint, int, uint, nint*, uint*, int>)Method(enumerator, 4))
                    (enumerator, WaitMilliseconds, 1, &item, &returned);

                Check(result, "Reading the result of a query");

                if (returned == 1)
                {
                    return new CyWmiObject(item);
                }

                if (result != TimedOut)
                {
                    return null;
                }
            }
        }

        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int CoInitializeEx(nint reserved, int coInit);

        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial void CoUninitialize();

        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int CoCreateInstance(Guid* clsid, nint outer, int context, Guid* iid, nint* instance);

        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int CoSetProxyBlanket(nint proxy, int authentication, int authorization, nint principal, int authenticationLevel,
            int impersonationLevel, nint identity, int capabilities);
    }

    /// <summary>
    /// A WMI object, its properties in the .NET types of their CIM types (e.g. uint32 as uint).
    /// </summary>
    public sealed unsafe partial class CyWmiObject : IDisposable
    {
        // CIM types, arrays with the flag
        private const int CimSInt8 = 16;
        private const int CimUInt8 = 17;
        private const int CimSInt16 = 2;
        private const int CimUInt16 = 18;
        private const int CimSInt32 = 3;
        private const int CimUInt32 = 19;
        private const int CimSInt64 = 20;
        private const int CimUInt64 = 21;
        private const int CimReal32 = 4;
        private const int CimReal64 = 5;
        private const int CimBoolean = 11;
        private const int CimChar16 = 103;
        private const int CimObject = 13;
        private const int CimFlagArray = 0x2000;

        // Variant types
        private const ushort VtEmpty = 0;
        private const ushort VtNull = 1;
        private const ushort VtBstr = 8;
        private const ushort VtArray = 0x2000;

        private static readonly Guid IWbemClassObject = new("dc12a681-737f-11cf-884d-00aa004b2e24");

        private nint _handle;

        internal CyWmiObject(nint handle)
        {
            _handle = handle;
        }

        /// <summary>Class name, e.g. "MSFT_TaskExecAction".</summary>
        public string? Class => this["__CLASS"] as string;

        /// <summary>
        /// Value of a property, null if it has none; arrays of objects as <see cref="CyWmiObject"/>[], other arrays as object[].
        /// </summary>
        /// <exception cref="CyWmiException">The class has no such property.</exception>
        public object? this[string name]
        {
            get
            {
                ObjectDisposedException.ThrowIf(_handle == 0, this);

                Variant variant = default;
                int type;

                fixed (char* namePointer = name)
                {
                    // IWbemClassObject::Get
                    CyWmiConnection.Check(((delegate* unmanaged[Stdcall]<nint, char*, int, Variant*, int*, int*, int>)CyWmiConnection.Method(_handle, 4))
                        (_handle, namePointer, 0, &variant, &type, null), $"Reading property \"{name}\"");
                }

                try
                {
                    if (variant.Type is VtEmpty or VtNull)
                    {
                        return null;
                    }

                    return (type & CimFlagArray) != 0
                        ? ToArray((SafeArray*)variant.Pointer, (ushort)(variant.Type & ~VtArray), type & ~CimFlagArray)
                        : ToValue(&variant.Data, variant.Type, type);
                }
                finally
                {
                    VariantClear(&variant);
                }
            }
        }

        public void Dispose()
        {
            CyWmiConnection.Release(_handle);
            _handle = 0;
        }

        // Variant types of the CIM types: uint16 and uint32 as VT_I4, 64 bit as VT_BSTR, sint8 and char16 as VT_I2
        private static object? ToValue(void* data, ushort variantType, int cimType) => cimType switch
        {
            CimSInt8 => (sbyte)*(short*)data,
            CimUInt8 => *(byte*)data,
            CimSInt16 => *(short*)data,
            CimUInt16 => unchecked((ushort)*(int*)data),
            CimSInt32 => *(int*)data,
            CimUInt32 => unchecked((uint)*(int*)data),
            CimSInt64 => long.Parse(ToString(data), CultureInfo.InvariantCulture),
            CimUInt64 => ulong.Parse(ToString(data), CultureInfo.InvariantCulture),
            CimReal32 => *(float*)data,
            CimReal64 => *(double*)data,
            CimBoolean => *(short*)data != 0,
            CimChar16 => (char)*(short*)data,
            CimObject => ToObject(*(nint*)data),

            // String, datetime, reference
            _ => variantType == VtBstr ? ToString(data) : null
        };

        private static string ToString(void* data) => Marshal.PtrToStringBSTR(*(nint*)data);

        // Own reference, the variant releases its own
        private static CyWmiObject? ToObject(nint unknown)
        {
            if (unknown == 0)
            {
                return null;
            }

            var iid = IWbemClassObject;
            nint instance;

            // IUnknown::QueryInterface
            CyWmiConnection.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)CyWmiConnection.Method(unknown, 0))(unknown, &iid, &instance),
                "Reading an embedded object");

            return new CyWmiObject(instance);
        }

        private static Array ToArray(SafeArray* array, ushort variantType, int cimType)
        {
            if (array == null || array->Dimensions != 1)
            {
                return Array.Empty<object>();
            }

            var count = (int)array->Bound.Elements;
            var elements = (byte*)array->Data;

            if (cimType == CimObject)
            {
                var objects = new CyWmiObject[count];

                for (int i = 0; i < count; i++)
                {
                    objects[i] = ToObject(*(nint*)(elements + i * array->ElementSize))!;
                }

                return objects;
            }

            var values = new object?[count];

            for (int i = 0; i < count; i++)
            {
                values[i] = ToValue(elements + i * array->ElementSize, variantType, cimType);
            }

            return values;
        }

        [LibraryImport("oleaut32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int VariantClear(Variant* variant);

        // VARIANT: 16 bytes on x86, 24 on x64
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct Variant
        {
            [FieldOffset(0)]
            public ushort Type;

            [FieldOffset(8)]
            public long Data;

            [FieldOffset(8)]
            public nint Pointer;
        }

        // SAFEARRAY with one dimension
        [StructLayout(LayoutKind.Sequential)]
        private struct SafeArray
        {
            public ushort Dimensions;
            public ushort Features;
            public uint ElementSize;
            public uint Locks;
            public nint Data;
            public SafeArrayBound Bound;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SafeArrayBound
        {
            public uint Elements;
            public int LowerBound;
        }
    }

    public sealed class CyWmiException(string action, int result) : Exception($"{action} failed ({Describe(result)})")
    {
        /// <summary>HRESULT, e.g. 0x80041003 (WBEM_E_ACCESS_DENIED).</summary>
        public int Result { get; } = result;

        private static string Describe(int result) => unchecked((uint)result) switch
        {
            0x80041002 => "not found",
            0x80041003 => "access denied",
            0x8004100E => "invalid namespace",
            0x80041010 => "invalid class",
            0x80041017 => "invalid query",
            0x80070005 => "access denied",
            _ => $"0x{result:X8}"
        };
    }
}
