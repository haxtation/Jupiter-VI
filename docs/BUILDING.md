# Building the Windows frontend and emulator

## Requirements

- Windows x64
- Visual Studio Build Tools with MSVC and the Windows SDK
- Rust toolchain pinned by `rust-toolchain.toml`
- .NET 8 SDK with Windows Desktop targeting support

The project uses GPL-3.0-or-later and retains upstream attributions in the
source README and historical documentation. Preserve those notices when
redistributing modified builds. Do not package game files, firmware, keys, or
other proprietary assets.

## Build

From the project root, configure development storage before invoking build
tools. The helper refuses to place project data on C: and defaults to
`E:\JupiterVIData` when the checkout is on E:.

```powershell
. .\scripts\dev-env.ps1
cargo build --release -p victory
dotnet build .\gui\JupiterVI.csproj -c Release
```

Cargo output is written to `E:\JupiterVIData\cargo-target`. WPF intermediates
stay in the E: checkout; NuGet, .NET CLI state, and temporary files are
redirected under `E:\JupiterVIData`.

## Build a portable Windows package

```powershell
. .\scripts\dev-env.ps1
.\scripts\package-windows.ps1
```

The package script builds the Rust core for `x86_64-pc-windows-msvc` and
publishes the WPF launcher as a self-contained `win-x64` app. Use the same
x64 Microsoft VC runtime DLL for reproducible package contents; its SHA-256 is
recorded in `PACKAGE-MANIFEST.txt`. If the DLL is outside the Visual Studio
redistributable directory, pass it with `-VCRuntimePath`.

The application’s small settings file is stored under the Windows user
profile. Emulator data and caches default to a writable `user-data` directory
beside the launcher, with a user-selectable folder in Settings. Users are not
required to have an E: drive. A D3D12 Agility runtime is copied from the Rust
build output when present; otherwise the host OS and driver must supply the
needed D3D12 features.

The default output is
`E:\JupiterVIData\releases\Jupiter-VI-Windows-x64.zip`, with a SHA-256
sidecar. The ZIP root contains `JupiterVI.exe`, required runtime files,
`victory.exe`, `README.txt`, `JUPITER-VI-LICENSE.txt`, `THIRD-PARTY-NOTICES.txt`, and
`PACKAGE-MANIFEST.txt`. Extract the complete archive and start `JupiterVI.exe`
in that folder. Do not move the EXE by itself. The build verifies x64 PE
architecture, required files, absence of debug symbols and obsolete
Neptune-branded product files, then extracts the ZIP into an E: temporary
folder and smoke-tests that the launcher creates a window.

No game files, firmware, keys, credentials, or user data are included. A clean
package build does not verify GTA VI compatibility. It does not publish or
upload a GitHub Release.

See [Release process](RELEASE.md) for validation and publishing steps. The GUI
also reports cache size and supports guarded cleanup of generated emulator
cache contents.

## Verify changes

Use `cargo test --workspace --locked`,
`cargo clippy --workspace --all-targets --locked -- -D warnings`, and the GUI
hardware suite in `gui.tests`. GUI compilation checks XAML and C# build
correctness but does not test game launch behavior. Never claim title launch
from a successful build, directory validation, PE mapping, or import binding.
