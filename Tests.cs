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
        return scenario != "cancel" && scenario != "denied" && scenario != "child";
    }
    private static int RunElevated()
    {
        calls += "U";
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
        badArguments |= system != null || name != "SeIncreaseQuotaPrivilege";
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
        error = (enable && scenario == "missing") || (!enable && scenario == "restoreMissing") ? 1300 : 0;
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
        if (badArguments || code != expected || calls != sequence ||
            (code != 0 && log.ToString().Contains("Windows приняла")))
            throw new Exception(name + " failed: " + code + " " + calls + " " + log);
        Console.WriteLine("PASS " + name);
    }
}

internal static class Tests
{
    private static void Main()
    {
        RamCacheCleaner.Test("check", 0, "M", "--check");
        RamCacheCleaner.Test("invalid", 2, "", "--invalid");
        RamCacheCleaner.Test("mixed", 2, "", "--check", "--elevated");
        RamCacheCleaner.Test("cancel", 1, "AU");
        RamCacheCleaner.Test("child", 1, "AUP");
        RamCacheCleaner.Test("denied", 1, "A", "--elevated");
        RamCacheCleaner.Test("read", 1, "AM");
        RamCacheCleaner.Test("open", 1, "AMO");
        RamCacheCleaner.Test("lookup", 1, "AMOLC");
        RamCacheCleaner.Test("enable", 1, "AMOLEC");
        RamCacheCleaner.Test("missing", 1, "AMOLEC");
        RamCacheCleaner.Test("flush", 1, "AMOLEFRC");
        RamCacheCleaner.Test("restore", 1, "AMOLEFRC");
        RamCacheCleaner.Test("restoreMissing", 1, "AMOLEFRC");
        RamCacheCleaner.Test("restoreMissing", 1300, "AMOLEFRC", "--elevated");
        RamCacheCleaner.Test("close", 1, "AMOLEFRC");
        RamCacheCleaner.Test("already", 0, "AMOLEFCMP");
        RamCacheCleaner.Test("success", 0, "AMOLEFRCMP", "--elevated");
    }
}
