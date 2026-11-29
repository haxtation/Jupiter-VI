# Building the Windows frontend and emulator

## Requirements

- Windows x64
- Visual Studio Build Tools with MSVC and the Windows SDK
- Rust toolchain selected by `rust-toolchain.toml`
- .NET 8 SDK with Windows Desktop targeting support

The project already includes a GPL-3.0 license and original project credits
in `LICENSE`, `README.md`, and `docs/NEPTUNE-README.txt`. Preserve those when
redistributing modified builds. Do not package game files, console firmware,
keys, or other proprietary assets.

## Build

From the project root:

```powershell
cargo build --release -p victory
dotnet build .\gui\NeptuneVI.csproj -c Release
```

The Rust executable is written to `target\release\victory.exe`. The WPF
build is written under `gui\bin\Release\net8.0-windows\`.

## Build a portable Windows package

Run this from the repository root on Windows:

```powershell
.\scripts\package-windows.ps1
```

The script explicitly builds the Rust core for `x86_64-pc-windows-msvc` and
publishes the WPF launcher as a self-contained `win-x64` application. It puts
`NeptuneVI.exe`, `victory.exe`, the .NET runtime files, and the directly
required Microsoft `VCRUNTIME140.dll` at the ZIP root. No extra configuration
file is needed for defaults; the GUI creates per-user settings under
`%LOCALAPPDATA%\NeptuneVI` when saved. Windows supplies the D3D12 system DLLs.

The output is `artifacts\Jupiter-VI-Windows-x64.zip`, with a SHA-256 sidecar.
Extract the complete archive and run `NeptuneVI.exe` from that extracted
folder. Do not move the EXE by itself. The ZIP has a short root-level
`README.txt` with launch and compatibility instructions. It includes the
project license and retained upstream attribution documents, but excludes
game files, user settings, cache contents, and debug symbols.

The command is repeatable from a clean checkout with the requirements above.
It does not publish or upload a GitHub Release. The CI workflow stores the
package as a workflow artifact only. A successful build or package start does
not establish GTA VI compatibility.

See [Release process](RELEASE.md) for validation and publishing steps.
The GUI also reports cache size and supports guarded cleanup of the generated
Victory cache; it does not provide cache-integrity verification.

## Verify changes

Use the existing Rust tests for the components changed. GUI compilation
checks XAML and C# build correctness, but does not test launch behavior.
Never report a game launch based only on a successful build, directory
validation, PE mapping, or import binding.
