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
