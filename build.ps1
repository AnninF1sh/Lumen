param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) {
    throw "vswhere.exe not found. Install Visual Studio with the Desktop development with C++ workload."
}
$vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vsPath) {
    throw "Visual Studio C++ tools were not found."
}
$msbuild = Join-Path $vsPath "MSBuild\Current\Bin\MSBuild.exe"
if (-not (Test-Path $msbuild)) {
    throw "MSBuild not found at $msbuild"
}

Write-Host "== Building filter hook =="
& $msbuild (Join-Path $root "native\lumen_filter\lumen_filter.vcxproj") "/p:Configuration=$Configuration" /p:Platform=x64 /m /nologo /v:minimal
if ($LASTEXITCODE -ne 0) { throw "lumen_filter build failed." }

Write-Host "== Building display bridge =="
& $msbuild (Join-Path $root "native\displaybridge\displaybridge.vcxproj") "/p:Configuration=$Configuration" /p:Platform=x64 /m /nologo /v:minimal
if ($LASTEXITCODE -ne 0) { throw "displaybridge build failed." }

Write-Host "== Publishing Lumen app =="
$dist = Join-Path $root "dist\Lumen"
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
dotnet publish (Join-Path $root "src\Lumen.App\Lumen.App.csproj") -c $Configuration -r win-x64 --self-contained false -o $dist --nologo
if ($LASTEXITCODE -ne 0) { throw "Lumen publish failed." }

# Some workspace/sandbox folders carry a Low mandatory integrity label. Windows
# then starts Lumen.exe at Low integrity even when it is launched "as
# administrator", and DWM loading fails. Mark the published app High integrity
# so the executable can be launched with the caller's elevated token.
Write-Host "== Fixing integrity label of published files =="
& icacls $dist /setintegritylevel "(OI)(CI)High" /T | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Warning "Could not set High integrity label on $dist" }

$docs = Join-Path $dist "docs"
New-Item -ItemType Directory -Force -Path $docs | Out-Null
foreach ($image in @("screenshot.png", "screenshot-whitepoint.png", "slider-spectrum.png", "whitepoint-chromaticity.png", "image-comparison.png")) {
    if (Test-Path (Join-Path $root "docs\$image")) {
        Copy-Item (Join-Path $root "docs\$image") (Join-Path $docs $image) -Force
    }
}
foreach ($document in @("README.md", "COMPATIBILITY.md", "THIRD_PARTY_NOTICES.md", "LICENSE", "LICENSE-MinHook.txt")) {
    if (Test-Path (Join-Path $root $document)) {
        Copy-Item (Join-Path $root $document) (Join-Path $dist $document) -Force
    }
}
if (Test-Path (Join-Path $root "LICENSE")) {
    Copy-Item (Join-Path $root "LICENSE") (Join-Path $dist "LICENSE-colordwm-GPL-3.0.txt") -Force
}

Write-Host "Done: $dist"
