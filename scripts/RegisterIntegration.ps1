param(
    [Parameter(Mandatory = $true)]
    [string]$AppPath,
    [switch]$Unregister
)

$ErrorActionPreference = 'Stop'
$progId = 'Winna.Media'
$extensions = @('.mp4', '.mkv', '.webm', '.avi', '.mov', '.m4v', '.flv', '.ts', '.m3u8', '.mp3', '.flac', '.wav', '.m4a', '.ogg')
$classes = 'HKCU:\Software\Classes'

if ($Unregister) {
    Remove-Item (Join-Path $classes $progId) -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $classes 'winna') -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $classes 'Applications\Winna.exe') -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($extension in $extensions) {
        $key = Join-Path $classes "$extension\OpenWithProgids"
        if (Test-Path $key) {
            Remove-ItemProperty -Path $key -Name $progId -ErrorAction SilentlyContinue
        }
    }

    Write-Host 'Winna per-user integration removed.'
    exit 0
}

$resolvedApp = (Resolve-Path $AppPath -ErrorAction Stop).Path
if (-not (Test-Path $resolvedApp)) {
    throw "Winna.exe was not found: $AppPath"
}

$progIdKey = Join-Path $classes $progId
New-Item -Path (Join-Path $progIdKey 'shell\open\command') -Force | Out-Null
New-Item -Path (Join-Path $progIdKey 'DefaultIcon') -Force | Out-Null
Set-ItemProperty -Path $progIdKey -Name '(default)' -Value 'Winna media file'
Set-ItemProperty -Path (Join-Path $progIdKey 'shell\open\command') -Name '(default)' -Value ('"' + $resolvedApp + '" "%1"')
Set-ItemProperty -Path (Join-Path $progIdKey 'DefaultIcon') -Name '(default)' -Value ('"' + $resolvedApp + '",0')

$protocolKey = Join-Path $classes 'winna'
New-Item -Path (Join-Path $protocolKey 'shell\open\command') -Force | Out-Null
Set-ItemProperty -Path $protocolKey -Name '(default)' -Value 'URL:Winna Protocol'
Set-ItemProperty -Path $protocolKey -Name 'URL Protocol' -Value ''
Set-ItemProperty -Path (Join-Path $protocolKey 'shell\open\command') -Name '(default)' -Value ('"' + $resolvedApp + '" "%1"')

$applicationKey = Join-Path $classes 'Applications\Winna.exe'
New-Item -Path (Join-Path $applicationKey 'shell\open\command') -Force | Out-Null
New-Item -Path (Join-Path $applicationKey 'SupportedTypes') -Force | Out-Null
Set-ItemProperty -Path (Join-Path $applicationKey 'shell\open\command') -Name '(default)' -Value ('"' + $resolvedApp + '" "%1"')
foreach ($extension in $extensions) {
    New-Item -Path (Join-Path $classes "$extension\OpenWithProgids") -Force | Out-Null
    Set-ItemProperty -Path (Join-Path $classes "$extension\OpenWithProgids") -Name $progId -Value ''
    Set-ItemProperty -Path (Join-Path $applicationKey 'SupportedTypes') -Name $extension -Value ''
}

Write-Host "Winna integration registered for the current user: $resolvedApp"
Write-Host 'Use Windows Settings > Default apps to choose Winna as a default player.'
