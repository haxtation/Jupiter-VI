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
dotnet build .\gui\JupiterVI.csproj -c Release
```

The Rust executable is written to `target\release\victory.exe`. The WPF
build is written under `gui\bin\Release\net8.0-windows\`.

## Build a portable Windows package

Run this from the repository root on Windows:

```powershell
.\scripts\package-windows.ps1
```

For a reproducible package build, use the same x64 MSVC redistributable DLL
each time. The script records its SHA-256 in `PACKAGE-INFO.txt`. If that DLL
is stored outside Visual Studio's redistributable directory, pass its path
explicitly with `-VCRuntimePath <path-to-vcruntime140.dll>`.

The script explicitly builds the Rust core for `x86_64-pc-windows-msvc` and
publishes the WPF launcher as a self-contained `win-x64` application. It puts
`JupiterVI.exe`, `victory.exe`, the .NET runtime files, and the directly
required Microsoft `VCRUNTIME140.dll` at the ZIP root. No extra configuration
file is needed for defaults; the GUI creates per-user settings under
`%LOCALAPPDATA%\JupiterVI` when saved. If the prior Neptune-named settings
file exists, it is read without moving or deleting it and copied into the new
settings file only when the user saves. A D3D12 Agility runtime is copied from
the Rust build output when present. If it is absent, the host OS and driver
must supply the needed D3D12 features; D3D12 availability alone is not enough.

The output is `artifacts\Jupiter-VI-Windows-x64.zip`, with a SHA-256 sidecar.
Extract the complete archive and run `JupiterVI.exe` from that extracted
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
