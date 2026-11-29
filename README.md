# Guardian PC Pro

Guardian PC Pro es una aplicación de escritorio de seguridad defensiva para Windows 11 x64, desarrollada en C# con .NET 10 y WPF. Ayuda a revisar procesos, conexiones, recursos y cambios en carpetas propias. Complementa al antivirus instalado. La cobertura depende de los sensores y los permisos disponibles.

- Panel de actividad real con sensores explícitos y temas claro y oscuro.
- Aplicaciones vigiladas por ruta, consulta de ejecutables y alertas de uso sostenido de CPU.
- Monitorización voluntaria de carpetas y auditoría 4663. Alertas por cambios masivos y destinos TCP fuera de una referencia elegida.
- SQLite local con filtros, exportación manual, revisión y retención configurable.
- Consultas de Defender, sesiones RDP activas y políticas de privacidad. YARA opcional, inventario de reglas del firewall y bloqueo saliente reversible por aplicación.

El asistente de primer inicio ayuda a decidir qué observar. Diagnóstico de sensores muestra la cobertura y las fichas de aplicaciones ofrecen gráficos e informes locales. El trabajo principal se ejecuta localmente, sin cuenta ni telemetría. Consulta el [estado de funcionalidades](docs/FEATURE_STATUS.md) para conocer la cobertura y las validaciones pendientes.

## Compilar en Windows 11

Instala el SDK .NET 10 x64 indicado en `global.json` desde Microsoft. Ejecuta en PowerShell, desde la raíz del repositorio:

```powershell
./scripts/Test-Windows.ps1
dotnet run --project src/Guardian.UI/Guardian.UI.csproj -c Release --no-build
```

## Pruebas portables

```sh
dotnet test tests/Guardian.Core.Tests -c Release
dotnet test tests/Guardian.Integration.Tests -c Release
```

Linux admite compilación cruzada mediante `EnableWindowsTargeting`. La ejecución de WPF y la aceptación de sensores requieren Windows 11.

- [Guía de instalación](docs/INSTALLATION.md) y [pruebas en Windows](docs/WINDOWS_TESTING.md)
- [Arquitectura](docs/ARCHITECTURE.md) y [plan de implementación](docs/IMPLEMENTATION_PLAN.md)
- [Privacidad](docs/PRIVACY.md), [seguridad](docs/SECURITY.md) y [modelo de amenazas](docs/THREAT_MODEL.md)
- [Solución de problemas](docs/TROUBLESHOOTING.md) y [registro de cambios](CHANGELOG.md)

- [Resultados de la fase 2](docs/PHASE_2_VALIDATION.md)

- [Validación 0.3.0](docs/PHASE_3_VALIDATION.md) y [medición de rendimiento](docs/PERFORMANCE.md)

- [Auditoría, regresiones y seguridad de 0.4.0](docs/PHASE_4_AUDIT.md)

- [Diagnóstico local](docs/DIAGNOSTICS.md), [auditoría 0.5.0](docs/PHASE_5_AUDIT.md) y [requisitos para 1.0](docs/REQUIREMENTS_1_0.md)

- [Auditoría 0.6.0](docs/PHASE_6_AUDIT.md) y [guía visual de pruebas de escritorio](docs/WINDOWS_DESKTOP_GUIDE.html)
- [Validación integral de seguridad, recuperación y rendimiento](docs/VALIDACION_INTEGRAL.md)

## Guardian Optimizer

Abre **Optimización** para consultar recursos, analizar carpetas propias y revisar cambios antes de confirmarlos. [Uso, fuentes y límites](docs/OPTIMIZER.md)

## Guardian Vault

Protege copias de archivos propios mediante cifrado local. [Guía de uso y recuperación](docs/VAULT.md)
