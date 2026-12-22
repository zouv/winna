param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('setup', 'doctor', 'dev', 'run', 'build', 'test', 'verify', 'package', 'clean')]
    [string]$Action
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Solution = Join-Path $Root 'Winna.slnx'
$RuntimeDir = Join-Path $Root '.runtime'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

function Invoke-DotNet {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Invoke-Build([string]$Configuration = 'Debug') {
    Invoke-DotNet build $Solution --configuration $Configuration
}

function Invoke-Test([string]$Configuration = 'Debug') {
    Invoke-DotNet test $Solution --configuration $Configuration
}

function Get-ApplicationPath([string]$Configuration = 'Debug') {
    $bin = Join-Path $Root "src/Winna.App/bin/$Configuration"
    if (-not (Test-Path $bin)) {
        throw "Application output is missing. Run 'sh manager.sh build' first."
    }
    $application = Get-ChildItem $bin -Filter 'Winna.exe' -Recurse |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($null -eq $application) {
        throw "Winna.exe is missing under $bin"
    }
    return $application.FullName
}

function Get-RepositoryAppProcesses {
    $rootPrefix = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $processes = Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object {
        if (-not $_.Name -or -not $_.ExecutablePath) { return $false }
        if ($_.Name -ine 'Winna.exe') { return $false }
        $_.ExecutablePath.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)
    }
    return @($processes | ForEach-Object {
        [pscustomobject]@{ ProcessId = $_.ProcessId; Name = $_.Name; ExecutablePath = $_.ExecutablePath }
    })
}

function Format-ProcessList {
    param([object[]]$Processes)
    return ($Processes | ForEach-Object {
        "  PID $($_.ProcessId) $($_.Name)  $($_.ExecutablePath)"
    }) -join [Environment]::NewLine
}

function Invoke-ProcessGuard {
    param(
        [ValidateSet('Force', 'Prompt')][string]$Mode = 'Prompt',
        [string]$Purpose = 'packaging'
    )

    $processes = Get-RepositoryAppProcesses
    if ($processes.Count -eq 0) { return }

    Write-Warning 'The running app from this repository is using the build/package output:'
    Write-Host (Format-ProcessList $processes)
    Write-Warning 'Force-closing discards any unsaved state in the running app.'
    Write-Host '       Only processes whose executable is inside this repository are touched.'

    if ($Mode -eq 'Prompt' -and $env:WINNA_FORCE_CLOSE -ne '1') {
        if ([Console]::IsInputRedirected -or [Console]::IsOutputRedirected) {
            throw "Cannot confirm interactively. Close the processes above and retry, or set WINNA_FORCE_CLOSE=1 to force-close them."
        }

        $answer = Read-Host "Force-close these processes and continue $Purpose? Enter Y to confirm; anything else cancels"
        if ($answer.Trim() -notmatch '^[Yy]([Ee][Ss])?$') {
            Write-Host '[INFO] Cancelled; the running app was left alone.'
            exit 2
        }
    }

    foreach ($item in $processes) {
        try {
            & taskkill.exe /PID $item.ProcessId /T /F 2>$null | Out-Null
        } catch {
            # The process may have exited; the re-check below reports the outcome.
        }
    }

    Start-Sleep -Milliseconds 800
    $remaining = Get-RepositoryAppProcesses
    if ($remaining.Count -gt 0) {
        throw "Could not close the running app:" + [Environment]::NewLine + (Format-ProcessList $remaining)
    }

    Write-Host '[OK] Closed the running app instance(s); continuing.'
}

function Start-Winna([string]$Configuration = 'Debug') {
    $existing = Get-RepositoryAppProcesses
    if ($existing.Count -gt 0) {
        Write-Host 'Winna is already running from this repository.'
        return
    }

    if ($Configuration -eq 'Debug') {
        $env:WINNA_INSTANCE_SUFFIX = 'dev'
    }

    New-Item -ItemType Directory -Force $RuntimeDir | Out-Null
    $process = Start-Process -FilePath (Get-ApplicationPath $Configuration) -WorkingDirectory $Root -PassThru
    Set-Content -Path (Join-Path $RuntimeDir 'winna.pid') -Value $process.Id -Encoding ascii
    Write-Host "Winna started (PID $($process.Id))."
}

function Invoke-Doctor {
    & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw '.NET SDK is unavailable.' }
    Write-Host "PowerShell $($PSVersionTable.PSVersion)"
    $nativeDirectory = Join-Path $Root 'deps/libmpv'
    $native = Get-ChildItem $nativeDirectory -Filter '*mpv-*.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($native) {
        Write-Host "libmpv: $($native.Name)"
    } else {
        Write-Warning "libmpv is not installed. Run 'sh manager.sh setup'."
    }
}

function Get-ProductVersion {
    $props = [xml](Get-Content (Join-Path $Root 'Directory.Build.props'))
    $version = $props.Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$') {
        throw "Invalid product version: $version"
    }
    return $version
}

function Write-Utf8NoBom {
    param([string]$Path, [string]$Content)
    [IO.File]::WriteAllText($Path, $Content, (New-Object Text.UTF8Encoding($false)))
}

function Save-PackageSnapshot {
    $snapshot = [ordered]@{}
    foreach ($folder in @('release', 'dev')) {
        $directory = Join-Path $Root "dist/$folder"
        if (-not (Test-Path $directory)) { continue }
        Get-ChildItem $directory -File | Sort-Object Name | ForEach-Object {
            $snapshot["$folder/$($_.Name)"] = "$($_.Length):$($_.LastWriteTimeUtc.Ticks)"
        }
    }

    New-Item -ItemType Directory -Force $RuntimeDir | Out-Null
    $snapshotPath = Join-Path $RuntimeDir 'package-snapshot.json'
    Write-Utf8NoBom $snapshotPath (($snapshot | ConvertTo-Json -Depth 4) + [Environment]::NewLine)
    Write-Host "[INFO] Recorded $($snapshot.Count) existing release/dev artifact(s) before build."
}

function Write-UnpackReadme {
    param([string]$Path, [string]$Version, [string]$Mode = 'Release')
    $lines = @(
        "Winna $Version (Windows x64, $Mode) - unpacked distribution",
        "",
        "Double-click Winna.exe to run. No installation is required.",
        "Run winna-cli.exe for command-line launching.",
        "",
        "Keep the whole folder together; Winna needs the DLLs under libmpv\.",
        "Settings, history and logs are stored in %LOCALAPPDATA%\Winna.",
        "",
        "This is a local build. See LICENSE and THIRD_PARTY_NOTICES.md."
    )
    [IO.File]::WriteAllText($Path, ($lines -join "`r`n") + "`r`n", (New-Object Text.UTF8Encoding($false)))
}

function New-UnpackManifest {
    param([string]$Unpack, [string]$Version)
    $files = Get-ChildItem $Unpack -Recurse -File |
        Where-Object { $_.Name -ne 'unpack-manifest.json' } |
        Sort-Object FullName |
        ForEach-Object {
            $relative = $_.FullName.Substring($Unpack.Length).TrimStart('\', '/').Replace('\', '/')
            [ordered]@{
                path = $relative
                size = $_.Length
                sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            }
        }

    $manifest = [ordered]@{
        format = 1
        product = 'Winna'
        version = $Version
        mode = 'Release'
        platform = 'win-x64'
        createdAt = (Get-Date).ToUniversalTime().ToString('o')
        files = @($files)
    }
    Write-Utf8NoBom (Join-Path $Unpack 'unpack-manifest.json') (($manifest | ConvertTo-Json -Depth 6) + [Environment]::NewLine)
}

function Get-RelativeFiles {
    param([string]$Directory)
    Get-ChildItem $Directory -Recurse -File |
        ForEach-Object { $_.FullName.Substring($Directory.Length).TrimStart('\', '/').Replace('\', '/') } |
        Sort-Object
}

function New-Zip {
    param([string]$Source, [string]$ZipPath, [string]$Prefix = '')
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    $archive = [IO.Compression.ZipFile]::Open($ZipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $base = [IO.Path]::GetFullPath($Source).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
        foreach ($file in Get-ChildItem -LiteralPath $Source -Recurse -File | Sort-Object FullName) {
            $relative = $file.FullName.Substring($base.Length).Replace('\', '/')
            $entryName = if ([string]::IsNullOrEmpty($Prefix)) { $relative } else { "$Prefix/$relative" }
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entryName) | Out-Null
        }
    } finally {
        $archive.Dispose()
    }
}

function Verify-UnpackArchive {
    param([string]$Archive, [string]$Unpack, [string]$Prefix = '')
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $archived = @($zip.Entries |
            Where-Object { -not $_.FullName.EndsWith('/') } |
            ForEach-Object { $_.FullName.Replace('\', '/') } |
            Sort-Object)
    } finally {
        $zip.Dispose()
    }

    $expected = @(Get-RelativeFiles $Unpack | ForEach-Object {
        if ([string]::IsNullOrEmpty($Prefix)) { $_ } else { "$Prefix/$_" }
    })
    if (($archived -join "`n") -ne ($expected -join "`n")) {
        throw "Unpack archive entry mismatch: $Archive"
    }
}

function Invoke-Package {
    $version = Get-ProductVersion
    Invoke-ProcessGuard -Mode Prompt -Purpose 'packaging'
    Save-PackageSnapshot

    $appProject = Join-Path $Root 'src/Winna.App/Winna.App.csproj'
    $cliProject = Join-Path $Root 'src/Winna.Cli/Winna.Cli.csproj'
    $staging = Join-Path $RuntimeDir 'staging/package'
    $releaseStage = Join-Path $staging 'release'
    $unpack = Join-Path $releaseStage 'unpack'
    $devStage = Join-Path $staging 'dev'
    $devFolder = "Winna_${version}_x64-unpack-debug"
    $devSource = Join-Path $staging "source/$devFolder"
    $devZip = Join-Path $devStage "$devFolder.zip"
    $release = Join-Path $Root 'dist/release'
    $devTarget = Join-Path $Root 'dist/dev'
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    New-Item -ItemType Directory -Force $unpack, $devSource, $devStage | Out-Null

    Invoke-DotNet publish $appProject --configuration Release --runtime win-x64 --self-contained true --output $unpack
    Invoke-DotNet publish $cliProject --configuration Release --runtime win-x64 --self-contained true --output $unpack
    Get-ChildItem $unpack -Recurse -File -Filter '*.pdb' | Remove-Item -Force
    $native = Get-ChildItem (Join-Path $unpack 'libmpv') -Filter '*.dll' -ErrorAction SilentlyContinue
    if (-not $native) {
        throw "libmpv was not copied into the package. Run 'sh manager.sh setup' first."
    }
    Copy-Item (Join-Path $Root 'LICENSE') (Join-Path $unpack 'LICENSE') -Force
    Copy-Item (Join-Path $Root 'THIRD_PARTY_NOTICES.md') (Join-Path $unpack 'THIRD_PARTY_NOTICES.md') -Force
    Write-UnpackReadme (Join-Path $unpack 'README.txt') $version
    New-UnpackManifest $unpack $version

    Invoke-DotNet publish $appProject --configuration Debug --runtime win-x64 --self-contained true --output $devSource
    Invoke-DotNet publish $cliProject --configuration Debug --runtime win-x64 --self-contained true --output $devSource
    $nativeDev = Get-ChildItem (Join-Path $devSource 'libmpv') -Filter '*.dll' -ErrorAction SilentlyContinue
    if (-not $nativeDev) {
        throw "libmpv was not copied into the debug package. Run 'sh manager.sh setup' first."
    }
    Copy-Item (Join-Path $Root 'LICENSE') (Join-Path $devSource 'LICENSE') -Force
    Copy-Item (Join-Path $Root 'THIRD_PARTY_NOTICES.md') (Join-Path $devSource 'THIRD_PARTY_NOTICES.md') -Force
    Write-UnpackReadme (Join-Path $devSource 'README.txt') $version 'Debug'

    $archiveName = "Winna_${version}_x64-unpack.zip"
    $archive = Join-Path $releaseStage $archiveName
    New-Zip $unpack $archive ''
    Verify-UnpackArchive $archive $unpack ''
    New-Zip $devSource $devZip $devFolder
    Verify-UnpackArchive $devZip $devSource $devFolder

    $releaseHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    $devHash = (Get-FileHash -LiteralPath $devZip -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Utf8NoBom (Join-Path $releaseStage 'SHA256SUMS.txt') "$releaseHash *$archiveName`n$devHash *$devFolder.zip`n"

    Invoke-ProcessGuard -Mode Prompt -Purpose 'publishing artifacts'

    New-Item -ItemType Directory -Force (Join-Path $Root 'dist') | Out-Null
    $pairs = @(
        @{ Stage = $releaseStage; Target = $release },
        @{ Stage = $devStage; Target = $devTarget }
    )
    $moved = @()
    try {
        foreach ($pair in $pairs) {
            $parent = Split-Path -Parent $pair.Target
            $leaf = Split-Path -Leaf $pair.Target
            Get-ChildItem $parent -Directory -Filter "$leaf.old-*" -ErrorAction SilentlyContinue |
                ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
            $quarantine = $null
            if (Test-Path -LiteralPath $pair.Target) {
                $quarantine = "$($pair.Target).old-$PID"
                if (Test-Path -LiteralPath $quarantine) { Remove-Item -LiteralPath $quarantine -Recurse -Force }
                Move-Item -LiteralPath $pair.Target -Destination $quarantine
            }
            $moved += [pscustomobject]@{ Stage = $pair.Stage; Target = $pair.Target; Quarantine = $quarantine }
        }
        foreach ($item in $moved) {
            Move-Item -LiteralPath $item.Stage -Destination $item.Target
        }
    } catch {
        foreach ($item in $moved) {
            if (Test-Path -LiteralPath $item.Target) {
                Remove-Item -LiteralPath $item.Target -Recurse -Force -ErrorAction SilentlyContinue
            }
            if ($item.Quarantine -and (Test-Path -LiteralPath $item.Quarantine)) {
                Move-Item -LiteralPath $item.Quarantine -Destination $item.Target -ErrorAction SilentlyContinue
            }
        }
        throw "Could not replace dist artifacts. Close any app or Explorer window using those folders and retry. ($($_.Exception.Message))"
    }
    foreach ($item in $moved) {
        if ($item.Quarantine -and (Test-Path -LiteralPath $item.Quarantine)) {
            try {
                Remove-Item -LiteralPath $item.Quarantine -Recurse -Force
            } catch {
                Write-Warning "Previous artifacts are still in use and were left at $($item.Quarantine)"
            }
        }
    }

    Write-Host '[OK] Unpack folder and zip are under dist\release\; debug zip is under dist\dev\'
}

function Invoke-Clean {
    Get-ChildItem $Root -Directory -Recurse -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -in @('bin', 'obj') -and $_.FullName -notmatch '\\.git\\' } |
        Sort-Object { $_.FullName.Length } -Descending |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($path in @('dist', '.runtime/staging')) {
        $target = Join-Path $Root $path
        if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    }
}

switch ($Action) {
    'setup' {
        & (Join-Path $PSScriptRoot 'DownloadLibMpv.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'libmpv setup failed.' }
        Invoke-DotNet restore $Solution
    }
    'doctor' { Invoke-Doctor }
    'dev' { Invoke-ProcessGuard -Mode Force -Purpose 'the dev build'; Invoke-Build Debug; Start-Winna Debug }
    'run' { Start-Winna Debug }
    'build' { Invoke-Build Debug }
    'test' { Invoke-Test Debug }
    'verify' {
        Invoke-Test Release
        Invoke-Build Release
        & bash (Join-Path $Root 'check-docs.sh') --strict
        if ($LASTEXITCODE -ne 0) { throw 'Documentation verification failed.' }
    }
    'package' { Invoke-Package }
    'clean' { Invoke-Clean }
}
