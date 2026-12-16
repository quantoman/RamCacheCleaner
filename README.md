# RamCacheCleaner 1.1.0

[Download for Windows (ZIP)](https://github.com/quantoman/RamCacheCleaner/releases/download/v1.1.0/RamCacheCleaner-v1.1.0-windows.zip) · [Русская инструкция](README.ru.md)

RamCacheCleaner is a portable Windows console utility for checking available RAM and clearing selected caches. Windows normally reuses standby memory automatically.

**Standby cleanup was tested and confirmed working in v1.1.0.** A user ran mode 1 on their Windows PC and confirmed that it cleared standby memory. The mode remains experimental because it uses an internal Windows interface that may change between versions.

Extract the ZIP to its own directory. Double-click RamCacheCleaner.exe and check the version. The Russian console shows available physical RAM and how much of it is on standby. No changes are made until you select a mode.

## Controls

- **1 — Standby (experimental).** Request a one-time, system-wide purge of standby pages. Applications may take longer to start afterward.
- **2 — Active file cache.** Use the same operation as 1.0.1. Windows may move pages to standby and the Cached figure may barely change.
- **Esc** exits without changes. Run `.\RamCacheCleaner.exe --check` from PowerShell for read-only diagnostics.

Windows prompts for elevation if needed. Cancelling UAC stops the operation. A second console may appear. This build is unsigned. Cancel if you do not trust its source. Compare `Get-FileHash .\RamCacheCleaner.exe -Algorithm SHA256` with SHA256SUMS.txt to check file integrity. The included hash cannot authenticate the publisher.

## Interpreting results

Standby pages are already available for reuse. Moving 15 GiB from standby to free memory can leave the available total at 16 GiB. This does not resolve application memory leaks. Task Manager's Cached figure can include modified pages, and Windows will refill the cache.

The program sums Core, Normal Priority and Reserve standby counters using one PDH query. Mode 1 skips the request if the initial measurement is unavailable or zero. After a successful request, it measures again after 1.1 seconds and reports the observed change. Other activity may affect this difference. There is no automatic retry. Exit code 3 indicates a skipped or unconfirmed reduction, 1 an error, 2 invalid arguments and 0 normal completion including Esc.

## Scope and compatibility

Mode 1 uses the internal NtSetSystemInformation interface with MemoryPurgeStandbyList and SeProfileSingleProcessPrivilege. This interface may change between Windows versions. Mode 2 uses SetSystemFileCacheSize with both sizes set to (SIZE_T)-1 and flags set to zero with SeIncreaseQuotaPrivilege. Only the selected privilege is requested. The program attempts to restore its original state and closes the token handle. A failed operation does not trigger a fallback.

The utility does not close applications, trim their working sets, flush modified pages, change persistent settings or schedule cleanup. Routine clearing is usually unnecessary. Read-only diagnostics were tested on Windows. The 35 simulated cases ran in both AnyCPU and x86 builds.

See [how Windows accounts for standby memory](https://learn.microsoft.com/en-us/windows-hardware/test/assessments/results-for-the-memory-footprint-assessment) and the [technical reference for the internal memory list command](https://www.geoffchappell.com/studies/windows/km/ntoskrnl/api/ex/sysinfo/set.htm).

## Build and tests

From the source folder on Windows with .NET Framework 4.5 or later, run `.\build.ps1` in PowerShell. Use `.\test.ps1` to run diagnostics and tests and `.\build-release.ps1` to create the ZIP. Tests compile Tests.cs in place of Win32.cs and never flush the cache.
