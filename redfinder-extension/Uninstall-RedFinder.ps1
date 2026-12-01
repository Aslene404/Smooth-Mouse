$ErrorActionPreference = 'SilentlyContinue'
$hostName = 'com.redfinder.native'
Remove-Item "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName" -Recurse -Force
Write-Host 'RedFinder native host registration removed. You can now delete this folder.' -ForegroundColor Green
Read-Host 'Press Enter to close'
