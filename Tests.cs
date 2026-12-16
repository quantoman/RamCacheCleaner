// Compiled instead of Win32.cs. No native calls or elevation in this test binary.
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

internal static partial class RamCacheCleaner
{
    private static string scenario, calls;
    private static int error;
    private static bool badArguments;
    private static int LastError() { return error; }
    private static bool IsAdministrator()
    {
        calls += "A";
        return !scenario.StartsWith("standbyChild") && scenario != "cancel" && scenario != "denied" && scenario != "child";
    }
    private static void WaitForCounters() { }
    private static int ChooseMode()
    {
        if (scenario == "escape") return 0;
        return scenario.StartsWith("standby") ? 1 : 2;
    }
    private static ulong? ReadStandby(ref ulong available)
    {
        if (scenario == "standbyNA") return null;
        if (scenario == "standbyEmpty") return 0;
        if (calls.Contains("S"))
        {
            if (scenario == "standbyLost") return null;
            if (scenario != "standbySame") return 0;
        }
        return 800000000;
    }
    private static int NtSetSystemInformation(int info, ref int command, uint size)
    {
        calls += "S";
        badArguments |= info != 80 || command != 4 || size != 4;
        return scenario == "standbyError" ? -1 : 0;
    }
    private static uint RtlNtStatusToDosError(int status) { return 5; }
    private static int RunElevated(bool purge)
    {
        calls += "U";
        badArguments |= purge != scenario.StartsWith("standbyChild");
        if (scenario == "standbyChildNA") return -5;
        if (scenario == "standbyChildEmpty") return -4;
        if (scenario == "standbyChildCancel") throw new Win32Exception(1223);
        if (scenario == "standbyChild") return -3;
        if (scenario == "cancel") throw new Win32Exception(1223);
        return 1;
    }
    private static void PauseIfInteractive() { calls += "P"; }
    private static bool GlobalMemoryStatusEx(ref MemoryStatus status)
    {
        calls += "M";
        badArguments |= status.Length != 64;
        status.AvailPhys = 1073741824;
        return scenario != "read";
    }
    private static IntPtr GetCurrentProcess() { return new IntPtr(-1); }
    private static bool OpenProcessToken(IntPtr process, uint access, out IntPtr token)
    {
        calls += "O";
        badArguments |= access != 0x28 || process != new IntPtr(-1);
        token = new IntPtr(7);
        return scenario != "open";
    }
    private static bool LookupPrivilegeValue(string system, string name, out Luid luid)
    {
        calls += "L";
        badArguments |= system != null || name != (scenario.StartsWith("standby") ? "SeProfileSingleProcessPrivilege" : "SeIncreaseQuotaPrivilege");
        luid = new Luid { Low = 42 };
        return scenario != "lookup";
    }
    private static bool AdjustTokenPrivileges(IntPtr token, bool all, ref TokenPrivileges state,
        uint length, out TokenPrivileges previous, out uint returned)
    {
        bool enable = state.Attributes == 2;
        calls += enable ? "E" : "R";
        badArguments |= token != new IntPtr(7) || all || length != 16 || state.Count != 1
            || state.Luid.Low != 42 || (!enable && state.Attributes != 0);
        previous = new TokenPrivileges { Count = scenario == "already" ? 0u : 1u, Luid = state.Luid };
        returned = length;
        error = (enable && (scenario == "missing" || scenario == "standbyMissing")) ||
            (!enable && (scenario == "restoreMissing" || scenario == "standbyRestoreMissing")) ? 1300 : 0;
        return enable ? scenario != "enable" : scenario != "restore";
    }
    private static bool SetSystemFileCacheSize(UIntPtr min, UIntPtr max, uint flags)
    {
        calls += "F";
        ulong expected = UIntPtr.Size == 8 ? ulong.MaxValue : uint.MaxValue;
        badArguments |= min.ToUInt64() != expected || max.ToUInt64() != expected || flags != 0;
        return scenario != "flush";
    }
    private static bool CloseHandle(IntPtr token)
    {
        calls += "C";
        badArguments |= token != new IntPtr(7);
        return scenario != "close";
    }
    internal static void Test(string name, int expected, string sequence, params string[] args)
    {
        scenario = name;
        calls = "";
        badArguments = false;
        error = 5;
        TextWriter output = Console.Out, errors = Console.Error;
        var log = new StringWriter();
        int code;
        try
        {
            Console.SetOut(log);
            Console.SetError(log);
            code = Run(args);
        }
        finally { Console.SetOut(output); Console.SetError(errors); }
        string message = log.ToString();
        if (badArguments || code != expected || calls != sequence ||
            (scenario == "standbyChildNA" && !message.Contains("Счётчики недоступны")) ||
            (scenario == "standbyChildEmpty" && !message.Contains("уже пуста")) ||
            (scenario == "standbyChild" && !message.Contains("Снижение Standby не подтверждено")) ||
            (code != 0 && (message.Contains("Windows приняла") || message.Contains("Standby уменьшилась"))))
            throw new Exception(name + " failed: " + code + " " + calls + " " + log);
        Console.WriteLine("PASS " + name);
    }
}

internal static class Tests
{
    private static void Main()
    {
        RamCacheCleaner.Test("escape", 0, "M");
        RamCacheCleaner.Test("standbyOK", 0, "MAMOLESRCMP");
        RamCacheCleaner.Test("standbyElevated", 0, "AMOLESRCMP", "--elevated-standby");
        RamCacheCleaner.Test("standbySame", 3, "MAMOLESRCMP");
        RamCacheCleaner.Test("standbyError", 1, "MAMOLESRC");
        RamCacheCleaner.Test("standbyLost", 3, "MAMOLESRCMP");
        RamCacheCleaner.Test("standbyNA", 3, "MAMP");
        RamCacheCleaner.Test("standbyEmpty", 3, "MAMP");
        RamCacheCleaner.Test("standbyChild", 3, "MAUP");
        RamCacheCleaner.Test("standbyChildNA", 3, "MAUP");
        RamCacheCleaner.Test("standbyChildEmpty", 3, "MAUP");
        RamCacheCleaner.Test("standbyChildCancel", 1, "MAU");
        RamCacheCleaner.Test("standbyNA", -5, "AM", "--elevated-standby");
        RamCacheCleaner.Test("standbyEmpty", -4, "AM", "--elevated-standby");
        RamCacheCleaner.Test("standbySame", -3, "AMOLESRCM", "--elevated-standby");
        RamCacheCleaner.Test("standbyMissing", 1300, "AMOLEC", "--elevated-standby");
        RamCacheCleaner.Test("standbyRestoreMissing", 1300, "AMOLESRC", "--elevated-standby");
        RamCacheCleaner.Test("check", 0, "M", "--check");
        RamCacheCleaner.Test("invalid", 2, "", "--invalid");
        RamCacheCleaner.Test("mixed", 2, "", "--check", "--elevated");
        RamCacheCleaner.Test("cancel", 1, "MAU");
        RamCacheCleaner.Test("child", 1, "MAUP");
        RamCacheCleaner.Test("denied", 1, "A", "--elevated");
        RamCacheCleaner.Test("read", 1, "M");
        RamCacheCleaner.Test("open", 1, "MAMO");
        RamCacheCleaner.Test("lookup", 1, "MAMOLC");
        RamCacheCleaner.Test("enable", 1, "MAMOLEC");
        RamCacheCleaner.Test("missing", 1, "MAMOLEC");
        RamCacheCleaner.Test("flush", 1, "MAMOLEFRC");
        RamCacheCleaner.Test("restore", 1, "MAMOLEFRC");
        RamCacheCleaner.Test("restoreMissing", 1, "MAMOLEFRC");
        RamCacheCleaner.Test("restoreMissing", 1300, "AMOLEFRC", "--elevated");
        RamCacheCleaner.Test("close", 1, "MAMOLEFRC");
        RamCacheCleaner.Test("already", 0, "MAMOLEFCMP");
        RamCacheCleaner.Test("success", 0, "AMOLEFRCMP", "--elevated");
    }
}
