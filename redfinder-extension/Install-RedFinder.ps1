$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'native-host\RedFinderHost.csproj'
$publishDir = Join-Path $root 'native-host\publish'
$exe = Join-Path $publishDir 'RedFinderHost.exe'
$hostName = 'com.redfinder.native'
$extensionId = 'ghilgdibfdggpfhjjihnchdbmfmbfobb'

Write-Host ''
Write-Host ' RedFinder - Windows helper installer' -ForegroundColor Cyan
Write-Host '--------------------------------------'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'The .NET 8 SDK is required to build the Windows helper.' -ForegroundColor Yellow
    Write-Host 'Install it from https://dotnet.microsoft.com/download/dotnet/8.0 and run this installer again.'
    Read-Host 'Press Enter to close'
    exit 1
}

Write-Host '[1/3] Publishing the native Windows helper…'
New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
& dotnet publish $project -c Release --self-contained false -o $publishDir
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $exe)) { throw 'Build failed. Check the .NET SDK installation and build output.' }

Write-Host '[2/3] Registering Chrome Native Messaging host…'
$manifestPath = Join-Path $publishDir 'com.redfinder.native.json'
$manifest = [ordered]@{
    name = $hostName
    description = 'RedFinder Windows desktop mouse helper'
    path = $exe
    type = 'stdio'
    allowed_origins = @("chrome-extension://$extensionId/")
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 $manifestPath
$registryPath = "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName"
New-Item -Path $registryPath -Force | Out-Null
Set-Item -Path $registryPath -Value $manifestPath

Write-Host '[3/3] Installation complete.' -ForegroundColor Green
Write-Host ''
Write-Host 'Next: load the extension in Chrome:' -ForegroundColor Cyan
Write-Host '  1. Open chrome://extensions'
Write-Host '  2. Enable Developer mode'
Write-Host "  3. Click 'Load unpacked' and select: $(Join-Path $root 'extension')"
Write-Host "  4. Extension ID should be: $extensionId"
Write-Host '  5. Pin RedFinder, open it, and press Start scanning.'
Write-Host ''
Write-Host 'The helper runs only when started from the extension. Stop it from the popup.'
Read-Host 'Press Enter to close'
