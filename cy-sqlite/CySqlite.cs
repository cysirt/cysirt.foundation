using System.Runtime.InteropServices;

namespace cysirt.foundation
{
    /// <summary>
    /// SQLite databases through the SQLite library of Windows (winsqlite3.dll, Windows 10 and later): no library is shipped.
    /// </summary>
    /// <remarks>
    /// Existing databases only as copies: SQLite writes to a database it opens (write-ahead log, rollback of an unfinished
    /// transaction).
    /// </remarks>
    public sealed partial class CySqliteDatabase : IDisposable
    {
        internal const string Library = "winsqlite3.dll";

        private const int Ok = 0;
        private const int OpenReadWrite = 0x00000002;
        private const int OpenCreate = 0x00000004;

        private static readonly Lazy<bool> Available = new(() => NativeLibrary.TryLoad(Library, typeof(CySqliteDatabase).Assembly, DllImportSearchPath.System32, out _));

        private nint _handle;

        private CySqliteDatabase(nint handle)
        {
            _handle = handle;
        }

        public static bool IsAvailable => Available.Value;

        /// <summary>
        /// Opens a copy of a database (see the remarks of the class).
        /// </summary>
        /// <exception cref="CySqliteException">The database cannot be opened.</exception>
        public static CySqliteDatabase Open(string fileName) => Open(fileName, OpenReadWrite);

        /// <summary>
        /// Creates a database, or opens it if it exists.
        /// </summary>
        /// <exception cref="CySqliteException">The database cannot be created.</exception>
        public static CySqliteDatabase Create(string fileName) => Open(fileName, OpenReadWrite | OpenCreate);

        /// <summary>Row id of the last insert.</summary>
        public long LastInsertRowId => sqlite3_last_insert_rowid(_handle);

        /// <summary>
        /// Runs a statement without result, e.g. "BEGIN" or "CREATE TABLE".
        /// </summary>
        /// <exception cref="CySqliteException">The statement is invalid or fails.</exception>
        public void Execute(string sql)
        {
            using var statement = Prepare(sql);

            while (statement.Step())
            {
            }
        }

        /// <exception cref="CySqliteException">The statement is invalid, e.g. a table does not exist.</exception>
        public CySqliteStatement Prepare(string sql)
        {
            ObjectDisposedException.ThrowIf(_handle == 0, this);

            var result = sqlite3_prepare16_v2(_handle, sql, -1, out var statement, 0);

            if (result != Ok)
            {
                throw new CySqliteException($"Preparing statement failed: {GetErrorMessage(_handle)}", result);
            }

            return new CySqliteStatement(this, statement);
        }

        /// <summary>
        /// Gets the columns of a table (the schema can differ between versions of an application), empty if it does not exist.
        /// </summary>
        public HashSet<string> GetColumns(string table)
        {
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using var statement = Prepare($"PRAGMA table_info(\"{table.Replace("\"", "\"\"")}\")");

            while (statement.Step())
            {
                if (statement.GetString(1) is { } name)
                {
                    columns.Add(name);
                }
            }

            return columns;
        }

        public void Dispose()
        {
            if (_handle != 0)
            {
                sqlite3_close_v2(_handle);
                _handle = 0;
            }
        }

        internal string GetErrorMessage() => GetErrorMessage(_handle);

        private static CySqliteDatabase Open(string fileName, int flags)
        {
            var result = sqlite3_open_v2(fileName, out var handle, flags, null);

            if (result != Ok)
            {
                var message = handle != 0 ? GetErrorMessage(handle) : $"error {result}";

                sqlite3_close_v2(handle);

                throw new CySqliteException($"Opening database \"{fileName}\" failed: {message}", result);
            }

            return new CySqliteDatabase(handle);
        }

        private static string GetErrorMessage(nint handle) => Marshal.PtrToStringUni(sqlite3_errmsg16(handle)) ?? "unknown error";

        // winsqlite3 uses stdcall on x86, the default of LibraryImport

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_open_v2(string fileName, out nint database, int flags, string? vfs);

        [LibraryImport(Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_close_v2(nint database);

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_prepare16_v2(nint database, string sql, int bytes, out nint statement, nint tail);

        [LibraryImport(Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial nint sqlite3_errmsg16(nint database);

        [LibraryImport(Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial long sqlite3_last_insert_rowid(nint database);
    }

    /// <summary>
    /// A prepared statement.
    /// </summary>
    public sealed partial class CySqliteStatement : IDisposable
    {
        private const int Ok = 0;
        private const int Row = 100;
        private const int Done = 101;

        // Column type
        private const int Null = 5;

        // SQLITE_TRANSIENT: SQLite copies the value before the bind returns
        private static readonly nint Transient = -1;

        private readonly CySqliteDatabase _database;
        private nint _handle;

        internal CySqliteStatement(CySqliteDatabase database, nint handle)
        {
            _database = database;
            _handle = handle;
        }

        /// <param name="index">Starting at 1, e.g. "?1".</param>
        public void Bind(int index, long value) => Check(sqlite3_bind_int64(_handle, index, value), index);

        public void Bind(int index, double value) => Check(sqlite3_bind_double(_handle, index, value), index);

        /// <param name="value">Null binds NULL.</param>
        public unsafe void Bind(int index, string? value)
        {
            if (value == null)
            {
                BindNull(index);
                return;
            }

            fixed (char* text = value)
            {
                Check(sqlite3_bind_text16(_handle, index, text, value.Length * 2, Transient), index);
            }
        }

        public unsafe void Bind(int index, ReadOnlySpan<byte> value)
        {
            // A null pointer would bind NULL instead of an empty blob
            if (value.IsEmpty)
            {
                Check(sqlite3_bind_zeroblob(_handle, index, 0), index);
                return;
            }

            fixed (byte* data = value)
            {
                Check(sqlite3_bind_blob(_handle, index, data, value.Length, Transient), index);
            }
        }

        public void BindNull(int index) => Check(sqlite3_bind_null(_handle, index), index);

        /// <summary>
        /// Resets the statement and clears its parameters, to run it again.
        /// </summary>
        public void Reset()
        {
            // Returns the error of a failed step, already thrown by Step
            sqlite3_reset(_handle);
            sqlite3_clear_bindings(_handle);
        }

        /// <returns>False at the end.</returns>
        /// <exception cref="CySqliteException">Reading fails, e.g. a corrupt database.</exception>
        public bool Step()
        {
            var result = sqlite3_step(_handle);

            return result switch
            {
                Row => true,
                Done => false,
                _ => throw new CySqliteException($"Reading failed: {_database.GetErrorMessage()}", result)
            };
        }

        public int ColumnCount => sqlite3_column_count(_handle);

        public string? GetColumnName(int column) => Marshal.PtrToStringUni(sqlite3_column_name16(_handle, column));

        public bool IsNull(int column) => sqlite3_column_type(_handle, column) == Null;

        public long? GetInt64(int column) => IsNull(column) ? null : sqlite3_column_int64(_handle, column);

        public double? GetDouble(int column) => IsNull(column) ? null : sqlite3_column_double(_handle, column);

        public string? GetString(int column)
        {
            if (IsNull(column))
            {
                return null;
            }

            var text = sqlite3_column_text16(_handle, column);

            // After the text: the conversion to UTF-16 may change it
            var bytes = sqlite3_column_bytes16(_handle, column);

            return text == 0 ? null : Marshal.PtrToStringUni(text, bytes / 2);
        }

        public byte[]? GetBytes(int column)
        {
            if (IsNull(column))
            {
                return null;
            }

            var data = sqlite3_column_blob(_handle, column);

            // After the data, like the text
            var bytes = sqlite3_column_bytes(_handle, column);
            var result = new byte[bytes];

            if (bytes > 0)
            {
                Marshal.Copy(data, result, 0, bytes);
            }

            return result;
        }

        public void Dispose()
        {
            if (_handle != 0)
            {
                sqlite3_finalize(_handle);
                _handle = 0;
            }
        }

        private void Check(int result, int index)
        {
            if (result != Ok)
            {
                throw new CySqliteException($"Binding parameter {index} failed: {_database.GetErrorMessage()}", result);
            }
        }

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_bind_int64(nint statement, int index, long value);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_bind_double(nint statement, int index, double value);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static unsafe partial int sqlite3_bind_text16(nint statement, int index, char* text, int bytes, nint destructor);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static unsafe partial int sqlite3_bind_blob(nint statement, int index, byte* data, int bytes, nint destructor);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_bind_zeroblob(nint statement, int index, int bytes);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_bind_null(nint statement, int index);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_reset(nint statement);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_clear_bindings(nint statement);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_step(nint statement);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_finalize(nint statement);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_column_type(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial long sqlite3_column_int64(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial double sqlite3_column_double(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial nint sqlite3_column_text16(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_column_bytes16(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial nint sqlite3_column_blob(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_column_bytes(nint statement, int column);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial int sqlite3_column_count(nint statement);

        [LibraryImport(CySqliteDatabase.Library)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static partial nint sqlite3_column_name16(nint statement, int column);
    }

    public sealed class CySqliteException(string message, int result) : Exception(message)
    {
        /// <summary>SQLite result code, e.g. 11 (SQLITE_CORRUPT).</summary>
        public int Result { get; } = result;
    }
}
