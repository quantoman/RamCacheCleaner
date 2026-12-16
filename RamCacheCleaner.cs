using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

[assembly: AssemblyTitle("RamCacheCleaner")]
[assembly: AssemblyDescription("Windows file system cache flush utility")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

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

    private static void ClearCache(bool purgeStandby)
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
            string privilege = purgeStandby ? "SeProfileSingleProcessPrivilege" : "SeIncreaseQuotaPrivilege";
            if (!LookupPrivilegeValue(null, privilege, out luid))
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

            if (purgeStandby)
            {
                // Internal Windows memory-list interface. No other commands or fallback.
                const int SystemMemoryListInformation = 0x50, MemoryPurgeStandbyList = 4;
                int command = MemoryPurgeStandbyList;
                int status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
                if (status != 0)
                    throw new Win32Exception((int)RtlNtStatusToDosError(status),
                        "Windows отклонила очистку Standby. NTSTATUS 0x" + status.ToString("X8"));
            }
            else
            {
                UIntPtr flush = UIntPtr.Size == 8 ? new UIntPtr(ulong.MaxValue) : new UIntPtr(uint.MaxValue);
                if (!SetSystemFileCacheSize(flush, flush, 0))
                    throw new Win32Exception(LastError());
            }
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

    private static ulong? ShowMemory()
    {
        ulong available = ReadAvailable();
        ulong? standby = ReadStandby(ref available);
        Console.WriteLine("Доступная RAM     {0}", GiB(available));
        Console.WriteLine("Включая Standby   {0}", standby.HasValue ? GiB(standby.Value) : "нет данных");
        return standby;
    }

    // Internal child results must stay distinct from positive Win32 errors.
    private const int Unconfirmed = -3, StandbyEmpty = -4, CountersUnavailable = -5;
    private static string StandbyMessage(int result)
    {
        if (result == StandbyEmpty) return "Standby уже пуста. Запрос очистки не отправлялся.";
        if (result == CountersUnavailable) return "Счётчики недоступны. Запрос очистки не отправлялся.";
        return "Запрос выполнен. Снижение Standby не подтверждено. Повторной попытки не было.";
    }

    private static int Run(string[] args)
    {
        bool checkOnly = args.Length == 1 && args[0] == "--check";
        bool purge = args.Length == 1 && args[0] == "--elevated-standby";
        bool elevatedChild = purge || (args.Length == 1 && args[0] == "--elevated");
        if (args.Length != 0 && !checkOnly && !elevatedChild)
        {
            Console.Error.WriteLine("Неизвестный параметр. Для диагностики используйте --check.");
            return 2;
        }
        try
        {
            Console.WriteLine("RamCacheCleaner 1.1.0\n");
            if (!elevatedChild)
            {
                ShowMemory();
                int mode = checkOnly ? 0 : ChooseMode();
                if (mode == 0)
                {
                    Console.WriteLine("Очистка не выполнялась.");
                    return 0;
                }
                purge = mode == 1;
            }
            if (!IsAdministrator())
            {
                if (elevatedChild)
                    throw new UnauthorizedAccessException("Нет прав администратора.");
                Console.WriteLine("Для очистки Windows запросит права администратора.");
                int code = RunElevated(purge);
                if (code == 0) return 0;
                bool standbyResult = purge && (code == Unconfirmed || code == StandbyEmpty || code == CountersUnavailable);
                if (standbyResult)
                    Console.Error.WriteLine(StandbyMessage(code));
                else
                    Console.Error.WriteLine("Ошибка при очистке (код {0}). {1}", code, new Win32Exception(code).Message);
                PauseIfInteractive();
                return standbyResult ? 3 : 1;
            }

            Console.WriteLine(purge ? "Очистка Standby" : "Сокращение активного файлового кэша");
            Console.WriteLine("\nДо операции");
            ulong? before = ShowMemory();
            if (purge && (!before.HasValue || before.Value == 0))
            {
                int reason = before.HasValue ? StandbyEmpty : CountersUnavailable;
                Console.WriteLine(StandbyMessage(reason));
                if (!elevatedChild) PauseIfInteractive();
                return elevatedChild ? reason : 3;
            }
            ClearCache(purge);
            if (purge) WaitForCounters();
            Console.WriteLine("\nПосле операции");
            ulong? after = ShowMemory();
            if (purge)
            {
                if (!after.HasValue || after.Value >= before.Value)
                {
                    Console.WriteLine(StandbyMessage(Unconfirmed));
                    if (!elevatedChild) PauseIfInteractive();
                    return elevatedChild ? Unconfirmed : 3;
                }
                Console.WriteLine("Standby уменьшилась на {0:F1} МиБ.", (before.Value - after.Value) / 1048576.0);
            }
            else Console.WriteLine("Windows приняла запрос. Список Standby отдельно не очищался.");
            Console.WriteLine("Доступная память уже включает Standby и может почти не измениться.");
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
