# Jupiter-VI

Jupiter-VI is an open-source experimental Xbox emulator project exploring
GTA VI compatibility, hardware-aware configuration, and a Windows frontend.
It is based on Neptune and VIctory. **This source revision has not been
verified to launch or render GTA VI.** The frontend can validate some files
and start the emulator process, but neither action proves that the title is
compatible.

The current HLE does not provide an authorized Xbox account or store service.
Account-dependent operations and game/add-on license queries fail closed.
Titles that require those services stop there. No account, entitlement, DRM, or
console-security bypass is provided.

No game files, firmware, keys, or other proprietary game data are included.
Use only software and materials you are authorized to use. This project is not
affiliated with Rockstar Games, Take-Two Interactive, or Microsoft.

## Current status

- Windows WPF frontend and the Rust Victory-derived emulator core build from
  this repository.
- The current graphics backend uses Direct3D 12. D3D12 availability alone
  does not mean a host supports the shader operations or pipelines a title
  needs.
- The Intel UHD shader-suite run on this host completed 233 tests, with 9
  hardware-backed failures and 2 ignored tests. It is not a successful game
  launch. See [compatibility](docs/COMPATIBILITY.md) for the limits and test
  scope.
- The interface does not currently provide a real host FPS limiter, general
  resolution scaling, user profiles, or a verified installer.
- The launcher can export a locally saved diagnostics ZIP after showing a
  sanitized preview. It never uploads the archive.
- A Windows x64 portable package can be built with
  [the packaging script](scripts/package-windows.ps1); it requires the .NET 8
  Windows Desktop Runtime and has not been verified on a clean PC.
- Previous Neptune package notes describe a different build and one reported
  test configuration. They are retained for attribution and historical
  context in [docs/NEPTUNE-README.txt](docs/NEPTUNE-README.txt); those reports
  are not verification of this source revision.

## Build on Windows

Requirements: Windows x64, Visual Studio Build Tools with MSVC and the Windows
SDK, Rust 1.98.1 (pinned in `rust-toolchain.toml`), and the .NET 8 SDK with
Windows Desktop support.

```powershell
cargo build --release -p victory
dotnet build .\gui\NeptuneVI.csproj -c Release
```

The Rust executable is written to `target\release\victory.exe`. The WPF
frontend output is under `gui\bin\Release\net8.0-windows\`. These builds do
not verify title launch behavior. There is no verified standalone release
package yet.

## Documentation

- [Build instructions](docs/BUILDING.md)
- [First-run setup](docs/SETUP.md)
- [Compatibility status](docs/COMPATIBILITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Diagnostics export](docs/DIAGNOSTICS.md)
- [Launcher configuration](docs/CONFIGURATION.md)
- [Release process](docs/RELEASE.md)
- [Contributing](CONTRIBUTING.md)
- [Security reporting](SECURITY.md)
- [Asset policy](docs/asset-policy.md)

## Credits and license

This work retains the GPL-3.0-or-later license and the original project
attributions. It is based on Marvisak/VIctory and includes work from Neptune
(Traffic and imgone), fxceless, myokex, soldsawn, Belobug, ShakiraRED-dt,
ZSlayerHQ, JoshuuDev, skornuta, Trexies, zm0kie, and other contributors. See
[docs/NEPTUNE-README.txt](docs/NEPTUNE-README.txt) and
[docs/UPSTREAM-README.md](docs/UPSTREAM-README.md) for the inherited attribution
details. Dependencies and third-party components retain their own licenses.

See [LICENSE](LICENSE). Do not redistribute proprietary game files, firmware,
keys, or user data with this project.
