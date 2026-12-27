#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'
# Use the native CPU, not the architecture of an emulated PowerShell process.
$cpu = Get-CimInstance -ClassName Win32_Processor -Property Architecture | Select-Object -First 1
$rid = switch ($cpu.Architecture) {
    9  { 'win-x64' }
    12 { 'win-arm64' }
    default { throw "Unsupported processor architecture: $($cpu.Architecture). Windows x64 or ARM64 is required." }
}
$source = Join-Path $PSScriptRoot $rid
$plan = $null
$files = @('AlfredConnector.exe', 'AlfredConnector.dll', 'AlfredConnector.runtimeconfig.json', 'AlfredConnector.deps.json')
if (Test-Path -LiteralPath (Join-Path $source 'coreclr.dll') -PathType Leaf) {
    Write-Host "Using the offline package ($rid)."
}
else {
    . (Join-Path $PSScriptRoot 'Runtime.ps1')
    $plan = Get-RuntimePlan -Runtimes @(Get-NativeRuntimes $rid)
    $framework = "net$($plan.Major).0-windows"
    $source = Join-Path $source $framework
    Write-Host "Selected $framework ($rid)."
    if ($plan.Missing.Count) { Write-Host "Required downloads: $($plan.Missing -join ', ')" }
}
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) {
        throw "Missing $source\$file. Extract the entire ZIP and run Install.ps1 from the extracted folder."
    }
}

$root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AlfredConnector\v2'
$app = Join-Path $root 'app'
if (Test-Path -LiteralPath $app) {
    throw "$app already exists. Stop AlfredConnector and rename that folder before upgrading."
}
if (-not $PSCmdlet.ShouldProcess($app, "Install AlfredConnector ($rid)")) { return }

if ($plan -and $plan.Missing.Count) {
    $channel = "$($plan.Major).0"
    if (-not $PSCmdlet.ShouldContinue(
        "Download and install $($plan.Missing -join ', ') for .NET $channel ($rid) system-wide? Only Microsoft's installers will request administrator privileges.",
        'Missing Microsoft runtimes')) {
        throw 'Installation canceled. Use the offline package to avoid installing shared runtimes.'
    }
    $url = "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/$channel/releases.json"
    $metadata = Invoke-RestMethod -UseBasicParsing -Uri $url -MaximumRedirection 0 -TimeoutSec 60
    foreach ($component in $plan.Missing) {
        $file = Get-RuntimeInstaller $metadata $plan.Major $rid $component
        Install-RuntimePack $file
    }
    $check = Get-RuntimePlan -Runtimes @(Get-NativeRuntimes $rid)
    if ($check.Major -ne $plan.Major -or $check.Missing.Count) {
        throw "The required .NET $channel runtimes are still unavailable. Check the installation and retry."
    }
}

if (-not (Test-Path -LiteralPath $root)) {
    $null = New-Item -ItemType Directory -Path $root -Force
    $acl = [Security.AccessControl.DirectorySecurity]::new()
    $acl.SetAccessRuleProtection($true, $false)
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().User
    $system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
    foreach ($sid in $user, $system) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
            $sid, 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow'))
    }
    Set-Acl -LiteralPath $root -AclObject $acl
}
Copy-Item -LiteralPath $source -Destination $app -Recurse
Write-Host "Installed ($rid): $app\AlfredConnector.exe"
Write-Host 'Next, run --configure and --probe as described in README.md.'
