#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'
# Use the native CPU, not the architecture of an emulated PowerShell process.
$cpu = Get-CimInstance -ClassName Win32_Processor -Property Architecture | Select-Object -First 1
$rid = switch ($cpu.Architecture) {
    9  { 'win-x64' }
    12 { 'win-arm64' }
    default { throw "Arquitectura no compatible: $($cpu.Architecture). Se requiere Windows x64 o ARM64." }
}
$source = Join-Path $PSScriptRoot $rid
foreach ($file in 'AlfredConnector.exe', 'AlfredConnector.dll', 'coreclr.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) {
        throw "Falta $rid\$file. Extrae el ZIP completo y ejecuta Install.ps1 desde esa carpeta."
    }
}

$root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'AlfredConnector\v2'
$app = Join-Path $root 'app'
if (Test-Path -LiteralPath $app) {
    throw "Ya existe $app. Deten el conector y renombra esa carpeta antes de actualizar."
}
if (-not $PSCmdlet.ShouldProcess($app, "Instalar AlfredConnector ($rid)")) { return }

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
Write-Host "Instalado ($rid): $app\AlfredConnector.exe"
Write-Host 'Siguiente paso: ejecuta --configure y --probe como indica README.md.'
