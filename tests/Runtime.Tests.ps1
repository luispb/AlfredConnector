#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\Runtime.ps1')

function Assert-Plan([string[]]$Installed, [int]$Major, [string]$Downloads) {
    $plan = Get-RuntimePlan -Runtimes $Installed
    if ($plan.Major -ne $Major -or ($plan.Missing -join ',') -ne $Downloads) {
        throw "Unexpected plan for [$Installed]: .NET $($plan.Major), downloads [$($plan.Missing)]."
    }
}

$desktop10 = @('Microsoft.NETCore.App 10.0.2 [Core]', 'Microsoft.WindowsDesktop.App 10.0.2 [Desktop]')
$asp10 = 'Microsoft.AspNetCore.App 10.0.2 [ASP]'
$desktop11 = @('Microsoft.NETCore.App 11.0.1 [Core]', 'Microsoft.WindowsDesktop.App 11.0.1 [Desktop]')
$asp11 = 'Microsoft.AspNetCore.App 11.0.1 [ASP]'
Assert-Plan @() 11 'windowsdesktop-runtime,aspnetcore-runtime'
Assert-Plan ($desktop10 + $asp10) 10 ''
Assert-Plan ($desktop11 + $asp11) 11 ''
Assert-Plan ($desktop10 + $desktop11 + $asp11) 11 ''
Assert-Plan ($desktop10 + $asp10 + $desktop11) 10 ''
Assert-Plan ($desktop10 + $asp10 + $desktop11 + $asp11) 11 ''
Assert-Plan ($desktop10 + $asp11) 11 'windowsdesktop-runtime'
Assert-Plan ($desktop10 + $desktop11) 11 'aspnetcore-runtime'
Assert-Plan $desktop11 11 'aspnetcore-runtime'
Assert-Plan @($asp10) 10 'windowsdesktop-runtime'
Assert-Plan @($desktop10[1], $asp10) 10 'dotnet-runtime'
Assert-Plan ($desktop10 + 'Microsoft.AspNetCore.App 10.0.3-preview.1 [ASP]') 10 'aspnetcore-runtime'
Assert-Plan (($desktop11 + $asp11) -replace '11\.0\.', '12.0.') 11 'windowsdesktop-runtime,aspnetcore-runtime'

$file = @{
    name = 'windowsdesktop-runtime-win-arm64.exe'
    rid = 'win-arm64'
    url = 'https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/11.0.1/windowsdesktop-runtime-11.0.1-win-arm64.exe'
    hash = 'a' * 128
}
$metadata = @{
    'latest-release' = '11.0.1'
    releases = @(@{ 'release-version' = '11.0.1'; windowsdesktop = @{ files = @($file) } })
}
$null = Get-RuntimeInstaller $metadata 11 win-arm64 windowsdesktop-runtime
$file.url = $file.url.Replace('builds.dotnet.microsoft.com', 'example.org')
try {
    $null = Get-RuntimeInstaller $metadata 11 win-arm64 windowsdesktop-runtime
    throw 'Unexpected download host accepted.'
}
catch {
    if ($_.Exception.Message -notlike 'Missing or unexpected Microsoft installer metadata*') { throw }
}
Write-Host 'OK: runtime selection, missing components, stable channels, and installer metadata.'
