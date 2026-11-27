# Instalación

Para compilar, usa Windows 11 x64 y el SDK de `global.json`. Desde PowerShell:

```powershell
./scripts/Test-Windows.ps1
dotnet run --project src/Guardian.UI/Guardian.UI.csproj -c Release --no-build
```

## Distribución autocontenida

```powershell
./scripts/Publish-Windows.ps1
```

El script genera `artifacts/GuardianPCPro-Portable-x64.zip` y `artifacts/SHA256SUMS.txt`. Extrae el ZIP completo y abre `GuardianPCPro.exe`.

## Instalador

Instala Inno Setup 6.4 o posterior desde el proveedor y ejecuta:

```powershell
./scripts/Publish-Windows.ps1 -Installer
```

El resultado esperado es `artifacts/GuardianPCPro-Setup-x64.exe`. En GitHub Actions el workflow «Compilar Guardian PC Pro» publica el artefacto `GuardianPCPro-win-x64` con el ZIP, el instalador y sus hashes. CI instala Inno Setup 6.7.0 desde la versión oficial y verifica el SHA-256 antes de ejecutarlo.

El asistente permite elegir directorio, acceso directo e inicio automático. El desinstalador interactivo pide confirmación para eliminar la base y las preferencias. Para firmar futuras versiones se requiere un certificado Authenticode válido, acceso protegido a la clave y un servicio de sellado de tiempo. [Inno Setup](https://jrsoftware.org/isinfo.php)

## Actualización manual y local

1. En **Diagnóstico de sensores** crea un respaldo `.guardian-backup` en una carpeta privada. Incluye historial y configuración. La evidencia DPAPI requiere el mismo perfil de Windows. Verifica **SQLite · integridad** antes de actualizar.
2. Descarga el instalador y el manifiesto de una misma ejecución confiable. Cierra Guardian desde la bandeja. Conserva el respaldo fuera de la carpeta de instalación.
3. Verifica el instalador local con el SHA-256 del manifiesto. Añade `-Install` para abrirlo de forma interactiva.

```powershell
./scripts/Update-Guardian.ps1 -InstallerPath .\GuardianPCPro-Setup-x64.exe -ExpectedSha256 $hash
./scripts/Update-Guardian.ps1 -InstallerPath .\GuardianPCPro-Setup-x64.exe -ExpectedSha256 $hash -Install
```

El instalador reutiliza la identidad de la instalación por usuario. La base permanece en `%LOCALAPPDATA%\GuardianPCPro`, y la aplicación conserva los datos al migrar el esquema. Para la distribución portable comprueba el ZIP, extráelo completo a una carpeta nueva y arranca desde ella con la versión anterior cerrada. La configuración comparte ese mismo perfil local. Si necesitas recuperar una copia, cierra Guardian, conserva el directorio de datos existente y restaura una copia del respaldo con el nombre `guardian.db` en un directorio de datos vacío y privado del mismo perfil.

## Firma Authenticode

El instalador y el ejecutable del artefacto se distribuyen sin firma de Guardian. SHA-256 verifica los bytes contra el manifiesto de una fuente confiable. Para una distribución firmada se requiere un certificado auténtico de firma de código o un servicio de firma confiable, protección de claves y un servidor de sellado de tiempo autorizado. Firma primero el ejecutable de la aplicación y después el instalador con SHA-256. Comprueba la cadena con `signtool verify /pa /v`, vuelve a generar las sumas y conserva SmartScreen y el antivirus activos.
