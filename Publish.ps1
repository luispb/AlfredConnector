#Requires -Version 5.1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = Join-Path $PSScriptRoot 'src\AlfredConnector.csproj'
$out = Join-Path $PSScriptRoot 'artifacts'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('AlfredConnector-' + [guid]::NewGuid().ToString('N'))
$package = Join-Path $temp 'package'
$null = New-Item -ItemType Directory -Path $package -Force
try {
    foreach ($rid in 'win-x64', 'win-arm64') {
        $dest = Join-Path $package $rid
        $build = Join-Path $temp 'build'
        dotnet publish $project -c Release -r $rid --self-contained true --disable-build-servers `
            --artifacts-path $build -o $dest
        if ($LASTEXITCODE -ne 0) { throw "Failed to publish AlfredConnector for $rid." }

        # Include the notices from the exact runtime versions bundled by the SDK.
        $assets = Get-ChildItem -LiteralPath $build -Filter project.assets.json -Recurse | Select-Object -First 1
        $folders = (Get-Content -Raw -LiteralPath $assets.FullName | ConvertFrom-Json).packageFolders.PSObject.Properties.Name
        $deps = Get-Content -Raw -LiteralPath (Join-Path $dest 'AlfredConnector.deps.json') | ConvertFrom-Json
        $packs = $deps.libraries.PSObject.Properties.Name -like 'runtimepack.*'
        if (-not $packs) { throw "No runtime packs found for $rid." }
        foreach ($pack in $packs) {
            $name, $version = $pack.Substring('runtimepack.'.Length).Split('/')
            $paths = $folders | ForEach-Object { Join-Path $_ "$name\$version" }
            $path = $paths | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            $notices = Get-ChildItem -LiteralPath $path -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$'
            if (-not $notices) { throw "No license or third-party notices found for $pack." }
            $licenses = New-Item -ItemType Directory -Path (Join-Path $dest "licenses\$name")
            $notices | Copy-Item -Destination $licenses.FullName
        }
    }
    foreach ($file in 'Install.ps1', 'README.md', 'LICENSE') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $package
    }
    $zip = Join-Path $temp 'AlfredConnector-Windows.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($package, $zip)
    $null = New-Item -ItemType Directory -Path $out -Force
    Move-Item -LiteralPath $zip -Destination (Join-Path $out 'AlfredConnector-Windows.zip') -Force
    Write-Host "Package: $out\AlfredConnector-Windows.zip"
}
finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
