using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

[assembly: AssemblyTitle("RamCacheCleaner")]
[assembly: AssemblyDescription("Windows file system cache flush utility")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

internal static partial class RamCacheCleaner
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

    private static ulong ReadAvailable()
    {
        MemoryStatus status = new MemoryStatus();
        status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
        if (!GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(LastError());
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
            throw new Win32Exception(LastError());

        TokenPrivileges previous = new TokenPrivileges();
        bool restore = false;
        try
        {
            Luid luid;
            if (!LookupPrivilegeValue(null, "SeIncreaseQuotaPrivilege", out luid))
                throw new Win32Exception(LastError());
            TokenPrivileges requested = new TokenPrivileges();
            requested.Count = 1;
            requested.Luid = luid;
            requested.Attributes = PrivilegeEnabled;
            uint returned;
            bool adjusted = AdjustTokenPrivileges(token, false, ref requested,
                (uint)Marshal.SizeOf(typeof(TokenPrivileges)), out previous, out returned);
            int error = LastError();
            if (!adjusted || error != 0)
                throw new Win32Exception(error);
            restore = previous.Count != 0;

            // Microsoft documents (SIZE_T)-1 for both sizes as a cache flush.
            UIntPtr flush = UIntPtr.Size == 8 ? new UIntPtr(ulong.MaxValue) : new UIntPtr(uint.MaxValue);
            if (!SetSystemFileCacheSize(flush, flush, 0))
                throw new Win32Exception(LastError());
        }
        finally
        {
            try
            {
                if (restore)
                {
                    TokenPrivileges ignored;
                    uint returned;
                    bool ok = AdjustTokenPrivileges(token, false, ref previous,
                        (uint)Marshal.SizeOf(typeof(TokenPrivileges)), out ignored, out returned);
                    int error = LastError();
                    if (!ok || error != 0)
                        throw new Win32Exception(error, "Не удалось восстановить привилегию процесса.");
                }
            }
            finally
            {
                if (!CloseHandle(token))
                    throw new Win32Exception(LastError(), "Не удалось закрыть дескриптор токена.");
            }
        }
    }

    private static int Run(string[] args)
    {
        bool checkOnly = args.Length == 1 && args[0] == "--check";
        bool elevatedChild = args.Length == 1 && args[0] == "--elevated";
        if (args.Length != 0 && !checkOnly && !elevatedChild)
        {
            Console.Error.WriteLine("Неизвестный параметр. Для диагностики используйте --check.");
            return 2;
        }
        try
        {
            if (checkOnly)
            {
                Console.WriteLine("Доступная RAM: {0}", GiB(ReadAvailable()));
                Console.WriteLine("Проверка завершена. Очистка не выполнялась.");
                return 0;
            }
            if (!IsAdministrator())
            {
                if (elevatedChild)
                    throw new UnauthorizedAccessException("Нет прав администратора.");
                Console.WriteLine("Для очистки файлового кэша Windows запросит права администратора.");
                int code = RunElevated();
                if (code == 0) return 0;
                Console.Error.WriteLine("Ошибка при очистке (код {0}). {1}", code, new Win32Exception(code).Message);
                PauseIfInteractive();
                return 1;
            }

            Console.WriteLine("Очистка файлового кэша Windows");
            Console.WriteLine("Доступная RAM до: {0}", GiB(ReadAvailable()));
            FlushFileCache();
            Console.WriteLine("Windows приняла запрос на очистку файлового кэша.");
            Console.WriteLine("Доступная RAM после: {0}", GiB(ReadAvailable()));
            Console.WriteLine("Показатели меняются в реальном времени.");
            PauseIfInteractive();
            return 0;
        }
        catch (Win32Exception ex)
        {
            Console.Error.WriteLine("Ошибка Windows {0}. {1}", ex.NativeErrorCode, ex.Message);
            if (elevatedChild && ex.NativeErrorCode > 0) return ex.NativeErrorCode;
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Ошибка. {0}", ex.Message);
            return 1;
        }
    }

    private static int Main(string[] args)
    {
        Encoding original = null;
        bool changed = false;
        try
        {
            try
            {
                original = Console.OutputEncoding;
                Console.OutputEncoding = new UTF8Encoding(false);
                changed = true;
            }
            catch (IOException) { /* No attached console. Keep the default encoding. */ }
            return Run(args);
        }
        finally
        {
            if (changed)
            {
                try { Console.OutputEncoding = original; }
                catch (IOException) { /* Console detached during execution. */ }
            }
        }
    }
}
