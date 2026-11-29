# Windows release process

## Build an artifact

On a Windows x64 machine with Rust/MSVC, the Windows SDK, and the .NET 8 SDK:

```powershell
.\scripts\package-windows.ps1
```

The script explicitly targets x64 and creates
`artifacts\Jupiter-VI-Windows-x64.zip`. The ZIP root contains the self-contained
`NeptuneVI.exe`, `victory.exe`, runtime files, the app-local VC runtime DLL,
and `README.txt`. It also includes the project license and inherited
attribution documents. It does not contain game files, firmware, keys, local
configuration, saved data, caches, or debug symbols. A SHA-256 file is written
next to the ZIP.

## Verify before publishing

1. Run the full CI workflow, including Clippy and the Rust workspace tests.
2. Extract the ZIP into a new directory on a Windows x64 test machine.
3. Start the root-level `NeptuneVI.exe` and verify it discovers the adjacent
   Victory executable without relying on a separately installed .NET runtime.
4. Exercise setup, diagnostics preview, and exit handling without launching
   proprietary title content unless the test operator is authorized and
   explicitly records that compatibility test.
5. Review the archive contents and SHA-256 checksum. Keep test results separate
   from claims about game launch or rendering.

CI currently retains ZIP and checksum files as workflow artifacts. It does not
create or publish a GitHub Release. A maintainer must review the exact commit,
CI results, package, checksum, notices, and compatibility evidence before
publishing a release.
