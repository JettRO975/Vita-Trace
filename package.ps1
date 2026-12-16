param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.1.3'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$projectVersion = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if ($Version -ne $projectVersion) {
    throw "Package version $Version does not match project version $projectVersion."
}

# Build a self-contained single-file exe, then stage a portable folder and zip.
& (Join-Path $root 'build.ps1') -Configuration Release -Publish
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$publish = Join-Path $root 'artifacts\publish\win-x64'
$exe = Join-Path $publish 'VitaTrace.exe'
if (-not (Test-Path $exe)) {
    throw "Publish output not found: $exe"
}

$dist = Join-Path $root 'dist'
$stage = Join-Path $dist "VitaTrace-$Version-win-x64"
$zip = Join-Path $dist "VitaTrace-$Version-win-x64.zip"

if (Test-Path $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
New-Item -ItemType Directory -Path $stage -Force | Out-Null

Copy-Item -LiteralPath $exe -Destination $stage
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stage
$assets = New-Item -ItemType Directory -Path (Join-Path $stage 'assets') -Force
Copy-Item -LiteralPath (Join-Path $root 'assets\main-demo.png') -Destination $assets.FullName

# Local release helpers are optional in a clean source checkout.
$install = Join-Path $root 'packaging\install.ps1'
$uninstall = Join-Path $root 'packaging\uninstall.ps1'
if ((Test-Path -LiteralPath $install) -and (Test-Path -LiteralPath $uninstall)) {
    Copy-Item -LiteralPath $install, $uninstall -Destination $stage
}

# Keep the portable package small: no PDBs, no build cache, no user data.
if (Test-Path $zip) {
    Remove-Item -LiteralPath $zip -Force
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal

$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
Set-Content -LiteralPath "$zip.sha256" -Value "$hash  $(Split-Path $zip -Leaf)" -Encoding ASCII

Write-Host "package : $zip"
Write-Host "sha256  : $hash"
