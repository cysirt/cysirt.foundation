using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;

namespace cysirt.foundation
{
    /// <summary>
    /// Privileges of the current process.
    /// </summary>
    public static class CyPrivileges
    {
        /// <summary>
        /// Opens processes of other users.
        /// </summary>
        public const string DebugPrivilege = "SeDebugPrivilege";

        /// <summary>
        /// Reads the audit policy and the Security event log.
        /// </summary>
        public const string SecurityPrivilege = "SeSecurityPrivilege";

        /// <summary>
        /// Reads files regardless of their permissions (with backup semantics).
        /// </summary>
        public const string BackupPrivilege = "SeBackupPrivilege";

        // Membership does not change while the process runs
        private static readonly Lazy<bool> Administrator = new(GetAdministrator);

        /// <summary>
        /// True if the process runs elevated, false also if the check fails.
        /// </summary>
        public static bool IsAdministrator() => Administrator.Value;

        /// <summary>
        /// Enables a privilege that the account holds (most require elevation).
        /// </summary>
        /// <returns>False if the account does not hold it or enabling failed.</returns>
        public static unsafe bool EnablePrivilege(string privilege)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(privilege);

            try
            {
                using var process = PInvoke.GetCurrentProcess_SafeHandle();

                if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, out SafeFileHandle token))
                {
                    return false;
                }

                using (token)
                {
                    if (!PInvoke.LookupPrivilegeValue(null, privilege, out LUID luid))
                    {
                        return false;
                    }

                    var privileges = new TOKEN_PRIVILEGES { PrivilegeCount = 1 };

                    privileges.Privileges[0] = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED };

                    // Also succeeds if the token does not hold the privilege, then the error is ERROR_NOT_ALL_ASSIGNED
                    return PInvoke.AdjustTokenPrivileges(token, false, &privileges, Span<byte>.Empty) &&
                           Marshal.GetLastPInvokeError() != (int)WIN32_ERROR.ERROR_NOT_ALL_ASSIGNED;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Gets the enabled privileges, sorted; empty if they cannot be read.
        /// </summary>
        public static unsafe string[] GetEnabledPrivileges()
        {
            try
            {
                using var process = PInvoke.GetCurrentProcess_SafeHandle();

                if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, out SafeFileHandle token))
                {
                    return [];
                }

                using (token)
                {
                    PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenPrivileges, Span<byte>.Empty, out uint length);

                    if (length == 0)
                    {
                        return [];
                    }

                    var buffer = new byte[length];

                    if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenPrivileges, buffer, out _))
                    {
                        return [];
                    }

                    var result = new List<string>();

                    fixed (byte* bufferPtr = buffer)
                    {
                        var privileges = (TOKEN_PRIVILEGES*)bufferPtr;

                        // Variable length array
                        var entries = (LUID_AND_ATTRIBUTES*)&privileges->Privileges;

                        for (int i = 0; i < privileges->PrivilegeCount; i++)
                        {
                            if ((entries[i].Attributes & TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED) == 0)
                            {
                                continue;
                            }

                            if (GetPrivilegeName(entries[i].Luid) is { } name)
                            {
                                result.Add(name);
                            }
                        }
                    }

                    result.Sort(StringComparer.Ordinal);

                    return [.. result];
                }
            }
            catch
            {
                return [];
            }
        }

        private static unsafe string? GetPrivilegeName(LUID luid)
        {
            // Names have about 40 characters
            uint length = 64;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                var name = new char[length];

                fixed (char* namePtr = name)
                {
                    // Length of the name on success, the required size if the buffer is too small
                    if (PInvoke.LookupPrivilegeName(null, &luid, namePtr, &length))
                    {
                        return new string(namePtr, 0, (int)length);
                    }
                }

                if (Marshal.GetLastPInvokeError() != (int)WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
                {
                    break;
                }
            }

            return null;
        }

        private static bool GetAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }
}
