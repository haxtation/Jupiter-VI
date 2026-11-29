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
    $stage = Join-Path $outputPath "jupiter-vi-win-x64"
    $zipPath = Join-Path $outputPath "jupiter-vi-win-x64.zip"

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

    & $rustExe build --release --locked -p victory
    if ($LASTEXITCODE -ne 0) { throw "Rust emulator build failed with exit code $LASTEXITCODE." }

    dotnet publish .\gui\NeptuneVI.csproj -c Release -r win-x64 --self-contained false -o (Join-Path $stage "launcher")
    if ($LASTEXITCODE -ne 0) { throw "WPF publish failed with exit code $LASTEXITCODE." }
    Get-ChildItem -LiteralPath (Join-Path $stage "launcher") -Filter "*.pdb" -File | Remove-Item -Force

    $corePath = Join-Path $repoRoot "target\release\victory.exe"
    $launcherPath = Join-Path $stage "launcher\NeptuneVI.exe"
    foreach ($required in @($corePath, $launcherPath, (Join-Path $repoRoot "LICENSE"), (Join-Path $repoRoot "README.md"))) {
        if (-not (Test-Path $required -PathType Leaf)) { throw "Required package input is missing: $required" }
    }

    Copy-Item -LiteralPath $corePath -Destination (Join-Path $stage "launcher\victory.exe")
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
    Copy-Item -LiteralPath (Join-Path $repoRoot "docs\asset-policy.md") -Destination $packageDocs
    $packageScripts = Join-Path $stage "scripts"
    New-Item -ItemType Directory -Path $packageScripts -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot "scripts\package-windows.ps1") -Destination $packageScripts

    $commit = (& git rev-parse --short HEAD).Trim()
    $manifest = @(
        "Jupiter-VI Windows x64 portable package",
        "Project version: 0.1.0",
        "Source revision: $commit",
        "Runtime: .NET 8 Windows Desktop Runtime required",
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
