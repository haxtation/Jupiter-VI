[CmdletBinding()]
param(
    [string] $OutputRoot = "artifacts"
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $repoRoot
try {
    $rustExe = Join-Path $env:USERPROFILE ".cargo\bin\cargo.exe"
    if (-not (Test-Path $rustExe)) { $rustExe = "cargo" }
    $outputPath = if ([IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot } else { Join-Path $repoRoot $OutputRoot }
    $outputPath = [IO.Path]::GetFullPath($outputPath)
    $stage = Join-Path $outputPath "Jupiter-VI-Windows-x64"
    $zipPath = Join-Path $outputPath "Jupiter-VI-Windows-x64.zip"

    if ([string]::IsNullOrWhiteSpace($outputPath) -or $outputPath -eq [IO.Path]::GetPathRoot($outputPath)) {
        throw "Refusing to package into a filesystem root."
    }
    New-Item -ItemType Directory -Path $outputPath -Force | Out-Null
    if (Test-Path $stage) {
        $resolvedStage = (Resolve-Path $stage).Path
        if (-not $resolvedStage.StartsWith($outputPath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to replace a staging directory outside the selected output directory."
        }
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
    if (Test-Path $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null

    & $rustExe build --release --locked --target x86_64-pc-windows-msvc -p victory
    if ($LASTEXITCODE -ne 0) { throw "Rust emulator build failed with exit code $LASTEXITCODE." }

    dotnet publish .\gui\NeptuneVI.csproj -c Release -r win-x64 --self-contained true -p:UseAppHost=true -o $stage
    if ($LASTEXITCODE -ne 0) { throw "WPF publish failed with exit code $LASTEXITCODE." }
    Get-ChildItem -LiteralPath $stage -Filter "*.pdb" -File -Recurse | Remove-Item -Force

    $corePath = Join-Path $repoRoot "target\x86_64-pc-windows-msvc\release\victory.exe"
    $launcherPath = Join-Path $stage "NeptuneVI.exe"
    foreach ($required in @($corePath, $launcherPath, (Join-Path $repoRoot "LICENSE"), (Join-Path $repoRoot "README.md"))) {
        if (-not (Test-Path $required -PathType Leaf)) { throw "Required package input is missing: $required" }
    }

    function Get-PeMachine([string] $Path) {
        $stream = [IO.File]::OpenRead($Path)
        try {
            $reader = [IO.BinaryReader]::new($stream)
            try {
                $stream.Position = 0x3c
                $peOffset = $reader.ReadInt32()
                if ($peOffset -lt 0 -or $peOffset -gt ($stream.Length - 6)) { throw "Invalid PE header: $Path" }
                $stream.Position = $peOffset
                if ($reader.ReadUInt32() -ne 0x00004550) { throw "Invalid PE signature: $Path" }
                return $reader.ReadUInt16()
            }
            finally { $reader.Dispose() }
        }
        finally { $stream.Dispose() }
    }

    foreach ($binary in @($corePath, $launcherPath)) {
        if ((Get-PeMachine $binary) -ne 0x8664) { throw "Expected an x64 PE executable: $binary" }
    }

    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere -PathType Leaf)) { throw "vswhere.exe was not found; install Visual Studio Build Tools with the MSVC x64 toolchain." }
    $vsInstall = (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($vsInstall)) { throw "A Visual Studio installation with the MSVC x64 toolchain was not found." }
    $redistRoot = Join-Path $vsInstall "VC\Redist\MSVC"
    $crtVersion = Get-ChildItem -LiteralPath $redistRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending |
        Select-Object -First 1
    if (-not $crtVersion) { throw "The MSVC x64 redistributable folder was not found under $redistRoot." }
    $vcRuntimePath = Join-Path $crtVersion.FullName "x64\Microsoft.VC143.CRT\vcruntime140.dll"
    if (-not (Test-Path $vcRuntimePath -PathType Leaf)) { throw "Required app-local VC runtime is missing: $vcRuntimePath" }

    Copy-Item -LiteralPath $corePath -Destination (Join-Path $stage "victory.exe")
    Copy-Item -LiteralPath $vcRuntimePath -Destination (Join-Path $stage "vcruntime140.dll")
    $readmeTxt = @(
        "Jupiter-VI for Windows x64 - portable experimental build",
        "",
        "START: Extract the entire ZIP, then run NeptuneVI.exe from this folder.",
        "Keep victory.exe, vcruntime140.dll, and all runtime files beside it.",
        "Do not move or run NeptuneVI.exe by itself.",
        "",
        "On first use, choose a game folder you are legally authorized to use.",
        "Folder checks only inspect expected files; they do not prove compatibility.",
        "GTA VI compatibility is experimental and has NOT been verified to launch successfully.",
        "No game files, firmware, keys, or account/store services are included.",
        "",
        "This unsigned experimental application may trigger a Windows SmartScreen warning.",
        "Get packages only from https://github.com/haxtation/Jupiter-VI/releases/latest",
        "",
        "To report an error, use https://github.com/haxtation/Jupiter-VI/issues.",
        "In the launcher, export diagnostics and review the preview before sharing it.",
        "Settings and caches are stored in your local AppData folders.",
        "See README.md, LICENSE, and docs for full instructions and notices."
    ) -join [Environment]::NewLine
    Set-Content -LiteralPath (Join-Path $stage "README.txt") -Value $readmeTxt -Encoding utf8

    Copy-Item -LiteralPath (Join-Path $repoRoot "LICENSE") -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repoRoot "README.md") -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repoRoot "CONTRIBUTING.md") -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repoRoot "SECURITY.md") -Destination $stage
    $packageDocs = Join-Path $stage "docs"
    New-Item -ItemType Directory -Path $packageDocs -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\BUILDING.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\COMPATIBILITY.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\DIAGNOSTICS.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\CONFIGURATION.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\SETUP.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\TROUBLESHOOTING.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\RELEASE.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\NEPTUNE-README.txt") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\UPSTREAM-README.md") -Destination $packageDocs
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\asset-policy.md") -Destination $packageDocs
    $commit = (& git rev-parse --short HEAD).Trim()
    $manifest = @(
        "Jupiter-VI Windows x64 portable package",
        "Project version: 0.1.0",
        "Source revision: $commit",
        "Architecture: x86_64-pc-windows-msvc / win-x64 (verified from PE headers)",
        "Runtime: self-contained .NET 8 WPF publish; app-local vcruntime140.dll",
        "Required OS components: Windows x64 with Direct3D 12 support",
        "No game files, firmware, keys, or user data are included.",
        "A successful package build does not establish GTA VI compatibility."
    ) -join [Environment]::NewLine
    Set-Content -LiteralPath (Join-Path $stage "PACKAGE-INFO.txt") -Value $manifest -Encoding utf8

    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zipPath -CompressionLevel Optimal
    $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$zipPath.sha256" -Value "$hash  $(Split-Path $zipPath -Leaf)" -Encoding ascii
    Write-Host "Package: $zipPath"
    Write-Host "SHA-256: $hash"
}
finally {
    Pop-Location
}
