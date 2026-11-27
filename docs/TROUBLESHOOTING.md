# Solución de problemas

| Síntoma | Comprobación |
| --- | --- |
| Falta `dotnet` o es incompatible | Ejecuta `dotnet --list-sdks` y revisa `global.json`. |
| Error de restauración | Verifica conectividad con NuGet y confianza TLS del entorno. |
| `NuGet-Migrations` falla en Linux aislado | Usa un `XDG_RUNTIME_DIR` escribible y un `DOTNET_CLI_HOME` local. |
| WPF no abre en Linux | Ejecuta la distribución en Windows 11 x64. |
| CPU o red muestran — | Espera dos muestras. Comprueba si un cambio de adaptadores invalidó el intervalo. |
| Faltan procesos o sesiones | Revisa la cobertura. Windows puede proteger rutas y registros. |
| Faltan lecturas de archivos | El sensor de cambios registra creación, modificación, renombrado y eliminación. |
| Falta el instalador | Comprueba `ISCC.exe` y ejecuta `./scripts/Publish-Windows.ps1 -Installer`. |
