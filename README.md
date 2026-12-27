# AlfredConnector

AlfredConnector connects **OpenClaw Windows Companion** to a Gateway protected by **Cloudflare Access**. Companion connects to `ws://127.0.0.1:18943` on your PC. AlfredConnector then opens a secure WebSocket to `wss://gateway.example.org/` using a Cloudflare Access service token for that PC. Replace the example domain with your own. OpenClaw still handles node authentication and pairing.

Both downloads support **Windows x64 and ARM64**. The installer detects your processor architecture. In the setup dialog, choose the edition of Companion you installed, regardless of your processor.

| Package | When to use it |
| --- | --- |
| `AlfredConnector-Windows.zip` | Recommended. Reuses a compatible system installation of .NET 10 or 11. Downloads missing components only with your approval. |
| `AlfredConnector-Windows-Offline.zip` | Includes .NET 11. Use it without an internet connection during setup or if you cannot install system-wide runtimes. |

The lightweight installer looks for stable, native versions of the .NET Runtime, Windows Desktop Runtime, and ASP.NET Core Runtime **in the same major version**. Windows Desktop includes the base runtime. The installer ignores previews, other architectures, and untested versions such as .NET 12.

Setup chooses the version that needs fewer installers. **If the counts are equal, it chooses .NET 11.** This includes PCs with both versions fully installed and PCs with neither version installed. If only .NET 10 is complete, setup uses it without downloading .NET 11.

If anything is missing, setup asks for permission before downloading the latest stable patch in the selected channel. It checks each installer against Microsoft's SHA-512 hash and verifies its Microsoft Authenticode signature. Only the Microsoft installers request elevation. If the required runtimes are already present, setup does not contact Microsoft.

| Companion edition | Required identity in the current Windows session |
| --- | --- |
| Direct installation | `%LOCALAPPDATA%\OpenClawTray\OpenClaw.Tray.WinUI.exe` |
| Microsoft Store | Package family `OpenClawFoundation.OpenClaw_rfcbke2p71se2` and `OpenClaw.Tray.WinUI.exe` in the versioned package folder that Windows identifies under `%ProgramFiles%\WindowsApps` |

AlfredConnector accepts connections only from the selected edition. Before opening the remote WebSocket, it checks the local request headers, TCP connection, owning process, Windows session, and executable path. The filename alone is not enough. Verify the source and digital signature of Companion before installing it, especially for a direct installation, where your account can modify the executable.

## Install for the current user

1. Install Companion. Make sure the Gateway accepts WebSocket connections over TLS at the root of your domain on port 443 and that Cloudflare Access protects it.
2. In Cloudflare Zero Trust, create a **Service Token** for this PC only. In the Gateway application, add a **Service Auth** policy with **Include → Service Token** and select that token. Keep your existing policies.
3. Extract **all files** from one package into a new local folder. If you downloaded the source code instead, see [Build from source](#build-from-source).
4. Open PowerShell in the extracted folder as the Windows user who runs Companion. **Do not run PowerShell as administrator.** Run `.\Install.ps1 -WhatIf` to preview the selection without downloading or installing anything. The installer leaves existing profiles, scheduled tasks, and previous installations untouched.

```powershell
.\Install.ps1
if (-not $?) { throw 'Resolve the installation error before continuing.' }
$dir = Join-Path $env:LOCALAPPDATA 'AlfredConnector\v2'
$exe = Join-Path $dir 'app\AlfredConnector.exe'
$config = Start-Process -FilePath $exe -ArgumentList '--configure' -Wait -PassThru
if ($config.ExitCode -ne 0) { throw 'Setup was canceled or did not finish.' }
```

In **Gateway domain**, enter **only the DNS name**, without `https://`, a port, or a path. Check the domain carefully: it will receive the Cloudflare Access headers. Choose your **Windows Companion** edition and **Local port** (default `18943`). Enter the service token's **Client ID** and **Client Secret**, not your password or OpenClaw token. Select **Encrypt and save**.

AlfredConnector uses Windows DPAPI to encrypt the domain, port, edition, and credentials together for the current user. It stores them in `%LOCALAPPDATA%\AlfredConnector\v2\connection.dpapi`. Do not share this file, your profiles, or your backups. DPAPI does not isolate applications running under the same Windows account.

## Test the Gateway and start AlfredConnector

Before changing Companion, run this command in the same PowerShell session:

```powershell
$probe = Start-Process -FilePath $exe -ArgumentList '--probe' -Wait -PassThru
if ($probe.ExitCode -ne 0) { throw "Do not change Companion yet. Probe exit code: $($probe.ExitCode)" }
```

`--probe` tests only the remote Gateway. Exit code `0` means the Gateway returned `connect.challenge`. It does not confirm the selected Companion edition or node pairing.

**Migrating from a legacy installation:** AlfredConnector does not read or overwrite the old `access.dpapi` file, which did not include the domain. Enter your credentials again or create a new service token if you no longer have the secret. You can run the probe while the old connector is running. Once the probe succeeds, record the old executable path, stop the scheduled task, and change its action to run the new `$exe`. Do not run both connectors on the same port. If the local URL stays the same, **do not edit the profile or pair the node again**.

**New installation:** In Windows Task Scheduler, create a task that starts at sign-in and runs only while the current user is signed in, without elevated privileges. Use the full path in `$exe` with no arguments and set **Start in** to its `app` folder. Allow the task to run on battery power, remove the time limit, and prevent simultaneous instances. Set it to retry up to three times at one-minute intervals.

1. Start the task and run `Get-NetTCPConnection -LocalPort 18943 -State Listen`. Confirm that the new executable owns the listening process and that it listens only on `127.0.0.1`. If you chose a different port, use it throughout these steps.
2. If you need to change the URL, exit Companion completely and make a private backup of the profile without overwriting earlier backups. In the active Gateway entry, change **only** `url` to `ws://127.0.0.1:18943`. Keep `id`, `activeId`, `identityDirName`, and all other fields unchanged.
   - Direct installation: `%APPDATA%\OpenClawTray\gateways.json`
   - Microsoft Store: `%LOCALAPPDATA%\Packages\OpenClawFoundation.OpenClaw_rfcbke2p71se2\LocalCache\Roaming\OpenClawTray\gateways.json`
3. Open Companion. For a new node, complete the standard OpenClaw pairing process first. Run `openclaw nodes status --json` on the server. Check the node's identity and confirm that it reports `paired: true` and `connected: true`. Repeat the check after signing out of Windows and back in.

## Maintenance

- **Rotate a token or change settings:** Run `--configure` again, enter both token fields, and run `--probe`. Restart the task after the probe succeeds because AlfredConnector reads its settings at startup. Confirm the connection before revoking the old token.
- **Upgrade or change packages:** Stop the task, rename only `v2\app` to keep a backup, and run `Install.ps1` from the newly extracted ZIP. The installer will not overwrite an existing `app` folder. Your settings stay in place. Run the probe again and start the task.
- **Keep .NET current:** The lightweight build uses shared runtime patches for the major version selected at installation. Keep that version updated through Microsoft Update or your organization's servicing process. Reinstall before removing the selected major version. The offline build requires an updated package or a rebuild to pick up runtime patches.
- **Roll back:** Stop the new task. Restore the previous task action if you used another connector, or disable the task if you are returning to a direct connection. If you changed the URL, exit Companion and restore only the original URL. Verify the node before removing old files or revoking credentials.

## Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Success. |
| `1` | Setup canceled. |
| `2` | Unsupported command-line arguments. |
| `3` | Settings are missing, unreadable, or invalid. Run `--configure` as the user who runs Companion. |
| `4` | The Gateway did not return the expected challenge. |
| `5` | The WebSocket connection failed. |
| `6` | The operation timed out. |
| `7` | I/O error starting the local server. Check the port and look for other running instances. |
| `300`–`599` | HTTP response from the remote endpoint. For `302`, `401`, or `403`, check the domain, service token, and Access policy. |

## Build from source

On Windows, use the .NET 11 SDK and NuGet access to build both targets. To run both test suites, install the matching Desktop and ASP.NET Core runtimes for .NET 10 and 11. From the repository root, run:

```powershell
.\tests\Runtime.Tests.ps1
foreach ($framework in 'net10.0-windows', 'net11.0-windows') {
    dotnet run --project .\tests\AlfredConnector.Tests.csproj -c Release -f $framework
    if ($LASTEXITCODE -ne 0) { throw "Tests failed for $framework." }
}
.\Publish.ps1
.\Publish.ps1 -SelfContained
```

The tests use sample data, a temporary DPAPI file, and a local connection. They do not access installed profiles. `Publish.ps1` creates the lightweight ZIP in `artifacts`; `-SelfContained` creates the separate offline ZIP. Distribute ZIP files as release assets rather than committing them to the repository. Keep local installation data out of source control.

## License

AlfredConnector is available under the [MIT License](LICENSE). The .NET components retain their own licenses and third-party notices. See the `licenses` folder for each architecture in the offline ZIP.
