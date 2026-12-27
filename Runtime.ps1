#Requires -Version 5.1

function Get-NativeRuntimes([string]$Rid) {
    # Use the registered native host, not a different architecture or a private SDK on PATH.
    $arch = $Rid.Substring(4)
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', 'Registry32')
    try {
        $key = $registry.OpenSubKey("SOFTWARE\dotnet\Setup\InstalledVersions\$arch")
        try {
            $root = if ($key) { $key.GetValue('InstallLocation') }
        }
        finally { if ($key) { $key.Dispose() } }
    }
    finally { $registry.Dispose() }
    if (-not $root) {
        $programs = if ($env:ProgramW6432) { $env:ProgramW6432 } else { $env:ProgramFiles }
        $root = Join-Path $programs 'dotnet'
    }
    $dotnet = Join-Path $root 'dotnet.exe'
    if (Test-Path -LiteralPath $dotnet -PathType Leaf) {
        & $dotnet --list-runtimes
        if ($LASTEXITCODE -ne 0) { throw "Could not list the runtimes using $dotnet." }
    }
}

function Get-RuntimePlan([string[]]$Runtimes) {
    $best = $null
    # Try .NET 11 first; switch to 10 only if it needs fewer installers.
    foreach ($major in 11, 10) {
        $versions = " $major\.0\.\d+ \["
        $missing = @(
            # On Windows the Desktop installer also provides Microsoft.NETCore.App.
            if (-not ($Runtimes -match "^Microsoft\.WindowsDesktop\.App$versions")) {
                'windowsdesktop-runtime'
            }
            elseif (-not ($Runtimes -match "^Microsoft\.NETCore\.App$versions")) {
                'dotnet-runtime'
            }
            if (-not ($Runtimes -match "^Microsoft\.AspNetCore\.App$versions")) {
                'aspnetcore-runtime'
            }
        )
        if (-not $best -or $missing.Count -lt $best.Missing.Count) {
            $best = [pscustomobject]@{ Major = $major; Missing = $missing }
        }
    }
    return $best
}

function Get-RuntimeInstaller($Metadata, [int]$Major, [string]$Rid, [string]$Component) {
    $version = $Metadata.'latest-release'
    if ($Major -notin 10, 11 -or $version -notmatch "^$Major\.0\.\d+$") {
        throw "No stable .NET $Major.0 release found."
    }
    $release = $Metadata.releases | Where-Object { $_.'release-version' -eq $version }
    $section = switch ($Component) {
        'windowsdesktop-runtime' { 'windowsdesktop' }
        'aspnetcore-runtime'     { 'aspnetcore-runtime' }
        'dotnet-runtime'         { 'runtime' }
        default { throw "Unsupported runtime: $Component." }
    }
    $file = @($release.$section.files | Where-Object {
        $_.rid -eq $Rid -and $_.name -eq "$Component-$Rid.exe"
    })
    $leaf = [regex]::Escape("$Component-$version-$Rid.exe")
    if ($file.Count -ne 1 -or $file[0].hash -notmatch '^[a-fA-F0-9]{128}$' -or
        $file[0].url -notmatch "^https://builds\.dotnet\.microsoft\.com/dotnet/(WindowsDesktop|aspnetcore/Runtime|Runtime)/$([regex]::Escape($version))/$leaf$") {
        throw "Missing or unexpected Microsoft installer metadata for $Component $version ($Rid)."
    }
    return $file[0]
}

function Assert-RuntimeInstaller([string]$Path, [string]$ExpectedHash) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA512).Hash -ne $ExpectedHash) {
        throw "The SHA-512 hash does not match Microsoft's release metadata."
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    # Some runtime certificates use ".NET" as the common name and Microsoft as the organization.
    if ($signature.Status -ne 'Valid' -or
        $signature.SignerCertificate.Subject -notmatch '^CN=(?:\.NET|Microsoft Corporation),\s*O=Microsoft Corporation(?:,|$)') {
        throw 'The runtime installer does not have a valid Microsoft signature.'
    }
}

function Install-RuntimePack($File) {
    $path = Join-Path ([IO.Path]::GetTempPath()) ("AlfredConnector-" + [guid]::NewGuid().ToString('N') + '.exe')
    try {
        Write-Host "Downloading $($File.url)"
        Invoke-WebRequest -UseBasicParsing -Uri $File.url -OutFile $path -MaximumRedirection 0 -TimeoutSec 300
        Assert-RuntimeInstaller $path $File.hash
        $process = Start-Process -FilePath $path -Verb RunAs -ArgumentList '/install','/passive','/norestart' -Wait -PassThru
        if ($process.ExitCode -eq 3010) { throw 'Restart Windows, then run Install.ps1 again.' }
        if ($process.ExitCode -ne 0) { throw "Runtime setup failed with exit code $($process.ExitCode)." }
    }
    finally {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
}
