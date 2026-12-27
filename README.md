# AlfredConnector

Conecta **OpenClaw Windows Companion** a un Gateway protegido por **Cloudflare Access**. Companion habla con `ws://127.0.0.1:18943` y el conector abre `wss://gateway.example.org/` con el Service Token del equipo. Sustituye el dominio de ejemplo por el tuyo. OpenClaw sigue gestionando la autenticación y el emparejamiento del nodo.

Un solo ZIP incluye los ejecutables autónomos para **Windows x64 y ARM64**. El instalador elige el procesador; en el formulario eliges la edición de Companion. La edición no depende del procesador.

| Edición | Identidad admitida en la sesión actual |
| --- | --- |
| Instalación directa | `%LOCALAPPDATA%\OpenClawTray\OpenClaw.Tray.WinUI.exe` |
| Microsoft Store | Familia `OpenClawFoundation.OpenClaw_rfcbke2p71se2` y `OpenClaw.Tray.WinUI.exe` en la carpeta del paquete que Windows identifica bajo `%ProgramFiles%\WindowsApps` |

Solo se permite la edición elegida. El conector comprueba la conexión TCP, el proceso, la sesión, la ruta y las cabeceras locales antes de abrir el WebSocket remoto. No identifica al cliente solo por el nombre del ejecutable. Comprueba el origen y la firma de Companion antes de instalarlo, especialmente si usas la edición directa: su ruta es modificable por tu cuenta.

## Instalación por usuario

1. Instala Companion. Verifica que el Gateway esté publicado con TLS en la raíz del dominio, puerto 443, con WebSockets habilitados y protegido por Cloudflare Access.
2. En Cloudflare Zero Trust crea un **Service Token** exclusivo para este equipo. En la aplicación del Gateway añade una política **Service Auth → Include → Service Token** para ese token. Conserva las políticas existentes.
3. Extrae **todo** `AlfredConnector-Windows.zip` en una carpeta local. Si tienes el código fuente en vez del ZIP, consulta [Compilar](#compilar).
4. Abre PowerShell en la carpeta extraída como el usuario de Companion, **sin elevar**. No necesitas instalar .NET. El script no cambia perfiles, tareas ni instalaciones anteriores.

```powershell
.\Install.ps1
$dir = Join-Path $env:LOCALAPPDATA 'AlfredConnector\v2'
$exe = Join-Path $dir 'app\AlfredConnector.exe'
$config = Start-Process -FilePath $exe -ArgumentList '--configure' -Wait -PassThru
if ($config.ExitCode -ne 0) { throw 'Configuración cancelada o incompleta' }
```

En el formulario introduce **solo el nombre DNS** (sin `https://`, puerto ni ruta), elige la edición de Companion y el puerto local (por defecto `18943`). Comprueba el dominio: recibirá las cabeceras de Access. Introduce el **Client ID** y el **Client Secret** del Service Token, no la contraseña ni el token de OpenClaw.

El dominio, puerto, edición y credenciales se guardan juntos en `%LOCALAPPDATA%\AlfredConnector\v2\connection.dpapi` mediante DPAPI para el usuario actual. No compartas ese archivo, los perfiles ni las copias de seguridad. DPAPI no aísla unos programas de otros dentro de la misma cuenta.

## Comprobar y activar

En la misma consola, antes de modificar Companion:

```powershell
$probe = Start-Process -FilePath $exe -ArgumentList '--probe' -Wait -PassThru
if ($probe.ExitCode -ne 0) { throw "No cambiar Companion. Código: $($probe.ExitCode)" }
```

`--probe` solo prueba el Gateway remoto. Un `0` confirma `connect.challenge`, no la edición seleccionada ni el emparejamiento.

**Si ya usabas otro AlfredConnector:** la nueva versión no lee ni reemplaza el antiguo `access.dpapi`, que no incluía el dominio. Vuelve a introducir las credenciales o crea un token nuevo si no conservas el secreto. Puedes hacer la prueba anterior mientras el conector antiguo sigue activo. Tras el éxito, guarda la ruta de la acción anterior, detén su tarea y actualiza esa misma tarea para usar el nuevo `$exe`. No ejecutes los dos conectores en el mismo puerto. Si mantienes la URL local, **no edites el perfil ni vuelvas a emparejar**.

**Para una instalación nueva:** crea una tarea en el Programador de tareas al iniciar sesión, solo para el usuario actual, sin elevación. Usa la ruta absoluta de `$exe` sin argumentos, con su carpeta `app` como directorio de inicio. Permite batería, sin límite de duración, sin instancias simultáneas y con tres reintentos a intervalos de un minuto.

1. Inicia la tarea y comprueba `Get-NetTCPConnection -LocalPort 18943 -State Listen`. Debe escuchar solo en `127.0.0.1` y el PID debe corresponder al nuevo ejecutable. Sustituye `18943` en todos los pasos si elegiste otro puerto.
2. Si necesitas cambiar la URL, cierra Companion por completo y guarda una copia privada del perfil sin sobrescribir otra anterior. En el Gateway activo cambia **solo** `url` a `ws://127.0.0.1:18943`. Conserva `id`, `activeId`, `identityDirName` y los demás campos.
   - Directa: `%APPDATA%\OpenClawTray\gateways.json`
   - Store: `%LOCALAPPDATA%\Packages\OpenClawFoundation.OpenClaw_rfcbke2p71se2\LocalCache\Roaming\OpenClawTray\gateways.json`
3. Abre Companion y ejecuta `openclaw nodes status --json` en el servidor. Comprueba la identidad del nodo, `paired: true` y `connected: true`, también después de volver a iniciar sesión. Si el nodo es nuevo, completa primero el emparejamiento normal de OpenClaw.

## Mantenimiento

- **Rotar el token o cambiar parámetros:** repite `--configure` con los dos campos del token y después `--probe`. La tarea lee la configuración al arrancar: reiníciala tras la prueba. Revoca el token anterior cuando confirmes la conexión.
- **Actualizar:** detén la tarea, renombra únicamente `v2\app` para conservar una copia y ejecuta `Install.ps1` desde el nuevo ZIP. El instalador no sobrescribe una carpeta `app` existente. La configuración se conserva. Vuelve a probar y arranca la tarea. Al incluir .NET en el paquete, recompila o actualiza también cuando se publiquen parches del runtime.
- **Volver atrás:** detén la tarea nueva. Recupera la acción anterior si usabas otro conector o deshabilita la tarea si vuelves a una conexión directa. Restaura solo la URL anterior con Companion cerrado si la cambiaste. Comprueba el nodo antes de retirar los archivos o revocar credenciales que aún necesites.

| Código de salida | Significado |
| --- | --- |
| `0` | Operación correcta. |
| `1`, `2` | Formulario cancelado o argumentos no admitidos. |
| `3` | Configuración ausente, ilegible o inválida. Ejecuta `--configure` con la cuenta de Companion. |
| `4`, `5`, `6` | Desafío inesperado, fallo de WebSocket o tiempo agotado, respectivamente. |
| `7` | Error de E/S al iniciar el servidor local. Comprueba el puerto y otras instancias. |
| `300`–`599` | Respuesta HTTP del destino. Para `302`, `401` o `403`, revisa el dominio, el token y la política de Access. |

## Compilar

En Windows, con el SDK de .NET 10 y acceso a NuGet, desde la raíz del proyecto:

```powershell
dotnet run --project .\tests\AlfredConnector.Tests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas' }
.\Publish.ps1
```

Las pruebas usan datos ficticios, DPAPI temporal y una conexión local sin acceder a perfiles instalados. `Publish.ps1` genera `artifacts\AlfredConnector-Windows.zip` con ambas arquitecturas, el instalador y este documento. Distribuye el ZIP como archivo de versión, no como parte del código fuente. No incluyas datos de instalación en el repositorio.

## Licencia

AlfredConnector se distribuye bajo la [licencia MIT](LICENSE). Los componentes de .NET conservan sus propias licencias y avisos de terceros, incluidos en la carpeta `licenses` de cada arquitectura del ZIP.
