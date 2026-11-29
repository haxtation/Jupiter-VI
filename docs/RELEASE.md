# Windows release process

## Build an artifact

On a Windows x64 machine with Rust/MSVC, the Windows SDK, and the .NET 8 SDK:

```powershell
.\scripts\package-windows.ps1
```

The script creates a framework-dependent portable folder and ZIP. The launcher
and `victory.exe` are placed together so the GUI can discover the core. The ZIP
includes the license and compatibility, build, troubleshooting, diagnostics,
and attribution notes. It does not contain game files, firmware, keys, local
configuration, saved data, or caches. A SHA-256 file is written next to it.

## Verify before publishing

1. Run the full CI workflow, including Clippy and the Rust workspace tests.
2. Download and extract the ZIP on a clean Windows x64 test machine with the
   .NET 8 Windows Desktop Runtime and Visual C++ Redistributable installed.
3. Start the GUI and verify it discovers the adjacent Victory executable.
4. Exercise setup, diagnostics preview, and exit handling without launching
   proprietary title content unless the test operator is authorized and
   explicitly records that compatibility test.
5. Review the archive contents and SHA-256 checksum. Keep test results separate
   from claims about game launch or rendering.

CI currently retains ZIP and checksum files as workflow artifacts. It does not
create or publish a GitHub Release. A maintainer must review the exact commit,
CI results, package, checksum, notices, and compatibility evidence before
publishing a release.
