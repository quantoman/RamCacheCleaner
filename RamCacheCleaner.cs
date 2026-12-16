using System;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

[assembly: AssemblyTitle("RamCacheCleaner")]
[assembly: AssemblyDescription("Windows file system cache flush utility")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

internal static class RamCacheCleaner
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile;
        public ulong TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint Count;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetSystemFileCacheSize(UIntPtr min, UIntPtr max, uint flags);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(IntPtr token,
        [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivileges state,
        uint length, out TokenPrivileges previous, out uint returnLength);

    private static ulong ReadAvailable()
    {
        MemoryStatus status = new MemoryStatus();
        status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
        if (!GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return status.AvailPhys;
    }

    private static string GiB(ulong bytes)
    {
        return (bytes / 1073741824.0).ToString("F2") + " ГиБ";
    }

    private static void FlushFileCache()
    {
        const uint TokenQuery = 0x0008, TokenAdjustPrivileges = 0x0020;
        const uint PrivilegeEnabled = 0x0002;
        IntPtr token;
        if (!OpenProcessToken(GetCurrentProcess(), TokenQuery | TokenAdjustPrivileges, out token))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        TokenPrivileges previous = new TokenPrivileges();
        bool restore = false;
        try
        {
            Luid luid;
            if (!LookupPrivilegeValue(null, "SeIncreaseQuotaPrivilege", out luid))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            TokenPrivileges requested = new TokenPrivileges();
            requested.Count = 1;
            requested.Luid = luid;
            requested.Attributes = PrivilegeEnabled;
            uint returned;
            bool adjusted = AdjustTokenPrivileges(token, false, ref requested,
                (uint)Marshal.SizeOf(typeof(TokenPrivileges)), out previous, out returned);
            int error = Marshal.GetLastWin32Error();
            if (!adjusted || error != 0)
                throw new Win32Exception(error);
            restore = previous.Count != 0;

            // Microsoft documents (SIZE_T)-1 for both sizes as a cache flush.
            UIntPtr flush = UIntPtr.Size == 8 ? new UIntPtr(ulong.MaxValue) : new UIntPtr(uint.MaxValue);
            if (!SetSystemFileCacheSize(flush, flush, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            if (restore)
            {
                TokenPrivileges ignored;
                uint returned;
                bool ok = AdjustTokenPrivileges(token, false, ref previous,
                    (uint)Marshal.SizeOf(typeof(TokenPrivileges)), out ignored, out returned);
                int error = Marshal.GetLastWin32Error();
                if (!ok || error != 0)
                    Console.Error.WriteLine("Предупреждение: не удалось восстановить привилегию (код {0}).", error);
            }
            CloseHandle(token);
        }
    }

    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); }
        catch (Exception) { }
        bool checkOnly = args.Length == 1 && args[0] == "--check";
        if (args.Length != 0 && !checkOnly)
        {
            Console.Error.WriteLine("Неизвестный параметр. Допустим только --check.");
            return 2;
        }
        int result = 0;
        try
        {
            Console.WriteLine("Очистка файлового кэша Windows");
            Console.WriteLine();
            Console.WriteLine("Доступная RAM до: {0}", GiB(ReadAvailable()));
            if (checkOnly)
            {
                Console.WriteLine("Проверка завершена. Очистка не выполнялась.");
            }
            else
            {
                FlushFileCache();
                Console.WriteLine("Windows приняла запрос на очистку файлового кэша.");
                Console.WriteLine("Доступная RAM после: {0}", GiB(ReadAvailable()));
                Console.WriteLine("Показатели меняются в реальном времени.");
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Операция не завершена: {0}", ex.Message);
            Console.Error.WriteLine("Код ошибки: {0}", ex is Win32Exception ? ((Win32Exception)ex).NativeErrorCode : ex.HResult);
            result = 1;
        }
        if (!checkOnly && !Console.IsInputRedirected)
        {
            Console.WriteLine();
            Console.WriteLine("Нажмите любую клавишу для выхода.");
            Console.ReadKey(true);
        }
        return result;
    }
}
