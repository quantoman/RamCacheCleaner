using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

internal static partial class RamCacheCleaner
{
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(IntPtr source, UIntPtr data, out IntPtr query);
    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr data, out IntPtr counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct CounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public long Bytes;
    }

    private static ulong? ReadStandby(ref ulong available)
    {
        IntPtr query;
        if (PdhOpenQueryW(IntPtr.Zero, UIntPtr.Zero, out query) != 0) return null;
        try
        {
            string[] names = { "Available Bytes", "Standby Cache Core Bytes", "Standby Cache Normal Priority Bytes", "Standby Cache Reserve Bytes" };
            IntPtr[] counters = new IntPtr[names.Length];
            for (int i = 0; i < names.Length; ++i)
            {
                string path = @"\Memory\" + names[i];
                if (PdhAddEnglishCounterW(query, path, UIntPtr.Zero, out counters[i]) != 0) return null;
            }
            if (PdhCollectQueryData(query) != 0) return null;
            const uint LargeNoScale = 0x400 | 0x1000;
            ulong sum = 0;
            for (int i = 0; i < counters.Length; ++i)
            {
                CounterValue value;
                if (PdhGetFormattedCounterValue(counters[i], LargeNoScale, IntPtr.Zero, out value) != 0 ||
                    value.Status > 1 || value.Bytes < 0) return null;
                if (i == 0) available = (ulong)value.Bytes;
                else sum = checked(sum + (ulong)value.Bytes);
            }
            return sum <= available ? (ulong?)sum : null;
        }
        finally { PdhCloseQuery(query); }
    }

    private static void PauseIfInteractive()
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) return;
        Console.WriteLine("Нажмите любую клавишу для выхода.");
        Console.ReadKey(true);
    }

    private static bool IsAdministrator()
    {
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static void WaitForCounters() { System.Threading.Thread.Sleep(1100); }

    private static int ChooseMode()
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) return 0;
        Console.WriteLine("\n1   Очистить Standby (экспериментальный режим)");
        Console.WriteLine("2   Сократить только активный файловый кэш (как в версии 1.0.1)");
        Console.WriteLine("Esc Выйти без изменений\n");
        Console.WriteLine("После очистки чтение файлов может временно замедлиться.");
        Console.WriteLine("Standby уже доступна программам. Режим 1 использует внутренний API Windows.");
        for (;;)
        {
            ConsoleKey key = Console.ReadKey(true).Key;
            if (key == ConsoleKey.Escape) return 0;
            if (key == ConsoleKey.D1 || key == ConsoleKey.NumPad1) return 1;
            if (key == ConsoleKey.D2 || key == ConsoleKey.NumPad2) return 2;
        }
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern int NtSetSystemInformation(int infoClass, ref int command, uint size);
    [DllImport("ntdll.dll", ExactSpelling = true)]
    private static extern uint RtlNtStatusToDosError(int status);

    private static int RunElevated(bool purgeStandby)
    {
        var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
            purgeStandby ? "--elevated-standby" : "--elevated")
        {
            UseShellExecute = true,
            WorkingDirectory = Environment.SystemDirectory,
            Verb = "runas"
        };
        using (Process child = Process.Start(start))
        {
            if (child == null) throw new InvalidOperationException("Не удалось запустить программу.");
            child.WaitForExit();
            return child.ExitCode;
        }
    }

    private static int LastError() { return Marshal.GetLastWin32Error(); }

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
}
