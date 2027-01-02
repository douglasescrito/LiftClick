$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$staging = Join-Path $PSScriptRoot "staging"
$outDir = Join-Path $PSScriptRoot "out"
$assetsSrc = Join-Path $PSScriptRoot "Assets"
$manifestSrc = Join-Path $PSScriptRoot "AppxManifest.xml"
$msixPath = Join-Path $outDir "LiftClick_1.4.1.0_x64.msix"
$makeAppx = "C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe"

if (-not (Test-Path $makeAppx)) {
    throw "makeappx.exe not found at $makeAppx"
}

Write-Host "Cleaning MSIX staging and output folders..."
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $staging, $outDir | Out-Null

Write-Host "Publishing LiftClick (self-contained, multi-file layout for MSIX)..."
dotnet publish (Join-Path $root "LiftClick.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -o $staging

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Write-Host "Copying AppxManifest.xml and Store visual assets..."
Copy-Item $manifestSrc -Destination (Join-Path $staging "AppxManifest.xml") -Force
$stagingAssets = Join-Path $staging "Assets"
New-Item -ItemType Directory -Force -Path $stagingAssets | Out-Null
Copy-Item (Join-Path $assetsSrc "*") -Destination $stagingAssets -Recurse -Force

# Remove PDBs from Store package to keep MSIX slim and clean
Get-ChildItem $staging -Filter "*.pdb" -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "Packing MSIX with makeappx.exe..."
& $makeAppx pack /o /d $staging /p $msixPath
if ($LASTEXITCODE -ne 0) {
    throw "makeappx.exe failed with exit code $LASTEXITCODE"
}

$fi = Get-Item $msixPath
$hash = (Get-FileHash $msixPath -Algorithm SHA256).Hash.ToLower()
Write-Host ""
Write-Host "MSIX READY:"
Write-Host "  Path:   $($fi.FullName)"
Write-Host "  Size:   $([math]::Round($fi.Length / 1MB, 2)) MB ($($fi.Length) bytes)"
Write-Host "  SHA256: $hash"
