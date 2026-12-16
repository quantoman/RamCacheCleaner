# RamCacheCleaner

[Русская документация](README.ru.md) · [Download releases](https://github.com/quantoman/RamCacheCleaner/releases)

A small Windows console utility that requests a flush of the Windows file system cache using a documented Win32 API. Version 1.0.1 is a standalone .NET Framework executable. It runs locally and does not download anything.

## Download and run

1. Open [Releases](https://github.com/quantoman/RamCacheCleaner/releases) and download `RamCacheCleaner-v1.0.1-windows.zip` from version 1.0.1.
2. Extract the ZIP and open `RamCacheCleaner.exe` with a double click.
3. Review the Windows UAC prompt. Administrator rights are required for the operation. Cancel the prompt if you do not want to proceed.
4. The console reports available physical memory before and after the request. Press any key to close it.

The archive includes English and Russian documentation and a SHA-256 checksum for the executable. The executable is unsigned, so Windows may display an unknown-publisher warning. Verify the source and checksum before running it. Do not bypass security warnings you do not understand.

## How it works

Windows caches file data in RAM to make subsequent reads faster. RamCacheCleaner opens its own process token, temporarily enables `SeIncreaseQuotaPrivilege`, and calls `SetSystemFileCacheSize` with both sizes set to `(SIZE_T)-1` and flags set to `0`. Microsoft documents these values for flushing the file system cache. The program restores the previous privilege state and closes the token handle, including on failure.

This operation targets the file system cache. Windows may move pages into the standby list, where they remain available for reuse. The utility does not purge the entire standby list, clear CPU caches, or free memory allocated by other applications. Windows can refill the file cache immediately. A change in the available-memory figure is not a measurement of how many bytes the operation cleared.

Windows normally reuses standby memory when applications need it. Routine clearing is usually unnecessary and can temporarily slow file reads while the cache warms again. Use the utility only when you have a reason to test this behavior. It does not guarantee better performance or a particular amount of free RAM.

## Safety and scope

- The program starts with the current permissions. For a flush, it launches the same executable through Windows UAC if elevation is needed. A second console may appear. Canceling UAC prevents the flush.
- Does not terminate applications, delete user files, edit the registry, change the page file, or set persistent cache limits.
- Does not install a service, schedule tasks, transmit data, or require a network connection.
- If privilege adjustment or the cache request fails, it reports the Windows error and exits without trying alternative methods.
- The program can affect system-wide file-cache behavior temporarily. Save important work before experimenting with system utilities.

## Build from source

Requirements are Windows, .NET Framework 4.5 or later, and the .NET Framework C# compiler (`csc.exe`), normally included with Windows. From PowerShell in the repository directory, run `./build.ps1`. It creates `RamCacheCleaner.exe` beside the source. Follow local script execution policy. The script includes the compiler command for review.

To assemble the release ZIP, run `./build-release.ps1`. It builds the executable, stages both README files and a checksum under `dist`, and creates the versioned ZIP. The build does not require external packages.

For a read-only diagnostic, run `./RamCacheCleaner.exe --check`. This mode reports available memory without elevation or a cache flush. The console uses Russian messages. Exit codes are 0 for success, 1 for an operation error, and 2 for invalid arguments.

## Checks in v1.0.1

Run `./test.ps1` in the source directory. The script builds the program, runs its read-only diagnostic, then runs 18 simulated scenarios in both AnyCPU and x86 builds. The tests replace `Win32.cs` with `Tests.cs`. They cover UAC cancellation, the exact cache request arguments, privilege restoration, and error handling. They do not issue a real flush or open a UAC prompt. Actual elevated cache clearing has not been tested for this release.

The program reports an error if restoring the privilege or closing the token fails. A cache request may already have succeeded in this situation. The elevated process exits without waiting for input on failure. The packaging script includes only the four expected files and checks the archive contents.

## Troubleshooting

- **UAC or access denied** — the account must be able to approve elevation. If policy prevents elevation, ask the system administrator.
- **Privilege unavailable / error 1300 or 1314** — the required privilege is unavailable in the process token. The program stops.
- **No increase in available RAM** — standby pages already count as available and other processes may change memory usage during the operation.
- **File reads become slower** — the cache may need to warm again. Avoid repeated clearing.

## Verify the download

After extraction, compare `Get-FileHash .\RamCacheCleaner.exe -Algorithm SHA256` with `SHA256SUMS.txt` in the archive. A matching checksum detects accidental changes relative to the published checksum. It does not establish a trusted publisher identity.

## References

- [SetSystemFileCacheSize](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-setsystemfilecachesize)
- [AdjustTokenPrivileges](https://learn.microsoft.com/en-us/windows/win32/api/securitybaseapi/nf-securitybaseapi-adjusttokenprivileges)
- [GlobalMemoryStatusEx](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex)
