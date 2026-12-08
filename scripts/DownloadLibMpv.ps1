$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Destination = Join-Path $Root 'deps/libmpv'
$RuntimeDir = Join-Path $Root '.runtime'
$DownloadDir = Join-Path $RuntimeDir 'downloads'
$StagingDir = Join-Path $RuntimeDir 'staging/libmpv'

if ((Test-Path (Join-Path $Destination 'mpv-2.dll')) -or (Test-Path (Join-Path $Destination 'libmpv-2.dll'))) {
    Write-Host 'libmpv is already installed.'
    exit 0
}

$sevenZipPath = if ($env:WINNA_7ZIP -and (Test-Path $env:WINNA_7ZIP)) { $env:WINNA_7ZIP } else { $null }
$sevenZip = Get-Command '7z.exe' -ErrorAction SilentlyContinue
if (-not $sevenZip) { $sevenZip = Get-Command '7z' -ErrorAction SilentlyContinue }
if (-not $sevenZipPath) {
    if ($sevenZip) { $sevenZipPath = $sevenZip.Source }
}
foreach ($candidate in @(
    (Join-Path $env:ProgramFiles '7-Zip/7z.exe'),
    (Join-Path ${env:ProgramFiles(x86)} '7-Zip/7z.exe')
)) {
    if (-not $sevenZipPath -and $candidate -and (Test-Path $candidate)) { $sevenZipPath = $candidate }
}
if (-not $sevenZipPath) {
    Write-Warning '7-Zip is required to extract libmpv. Install 7-Zip and run setup again.'
    exit 2
}

New-Item -ItemType Directory -Force $DownloadDir, $Destination | Out-Null
$release = Invoke-RestMethod -Uri 'https://api.github.com/repos/shinchiro/mpv-winbuild-cmake/releases/latest' `
    -Headers @{ 'User-Agent' = 'Winna-Dependency-Setup' }
$asset = $release.assets | Where-Object {
    $_.name -match '^mpv-dev-x86_64-.*\.7z$' -and $_.name -notmatch 'v3'
} | Select-Object -First 1
if (-not $asset) { throw 'No mpv-dev x64 asset was found in the latest release.' }

$archive = Join-Path $DownloadDir $asset.name
if (-not (Test-Path $archive)) {
    Write-Host "Downloading $($asset.name)..."
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $archive -Headers @{ 'User-Agent' = 'Winna-Dependency-Setup' }
} else {
    Write-Host "Using cached $($asset.name)..."
}
if (Test-Path $StagingDir) { Remove-Item $StagingDir -Recurse -Force }
New-Item -ItemType Directory -Force $StagingDir | Out-Null
& $sevenZipPath x $archive "-o$StagingDir" -y
if ($LASTEXITCODE -ne 0) { throw '7-Zip extraction failed.' }
$mpv = Get-ChildItem $StagingDir -Recurse -Filter '*mpv-*.dll' | Select-Object -First 1
if (-not $mpv) { throw 'The archive did not contain an mpv DLL.' }
Get-ChildItem $mpv.Directory.FullName -Filter '*.dll' | Copy-Item -Destination $Destination -Force
$release | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $Destination 'source-release.json') -Encoding utf8
Write-Host "libmpv installed to $Destination"
