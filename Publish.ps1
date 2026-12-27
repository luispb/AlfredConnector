#Requires -Version 5.1
[CmdletBinding()]
param([switch]$SelfContained)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project = Join-Path $PSScriptRoot 'src\AlfredConnector.csproj'
$out = Join-Path $PSScriptRoot 'artifacts'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('AlfredConnector-' + [guid]::NewGuid().ToString('N'))
$package = Join-Path $temp 'package'
$build = Join-Path $temp 'build'
$archive = if ($SelfContained) { 'AlfredConnector-Windows-Offline.zip' } else { 'AlfredConnector-Windows.zip' }
$null = New-Item -ItemType Directory -Path $package -Force
try {
    foreach ($rid in 'win-x64', 'win-arm64') {
        $dest = Join-Path $package $rid
        if (-not $SelfContained) {
            foreach ($framework in 'net10.0-windows', 'net11.0-windows') {
                dotnet publish $project -c Release -f $framework -r $rid --no-self-contained `
                    --disable-build-servers --artifacts-path $build -o (Join-Path $dest $framework)
                if ($LASTEXITCODE -ne 0) { throw "Failed to publish $framework for $rid." }
            }
            continue
        }
        dotnet publish $project -c Release -f net11.0-windows -r $rid --self-contained true --disable-build-servers `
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
    if (-not $SelfContained) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Runtime.ps1') -Destination $package
    }
    $zip = Join-Path $temp $archive
    [IO.Compression.ZipFile]::CreateFromDirectory($package, $zip)
    $null = New-Item -ItemType Directory -Path $out -Force
    Move-Item -LiteralPath $zip -Destination (Join-Path $out $archive) -Force
    Write-Host "Package: $out\$archive"
}
finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
