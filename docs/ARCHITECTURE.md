# Arquitectura

La interfaz usa WPF y MVVM. La inyección de dependencias compone sensores, almacenamiento y presentación al arrancar. Cada sensor devuelve observaciones con su estado de cobertura. El muestreo usa un único ciclo cancelable, realiza trabajo fuera del dispatcher y presenta la última muestra. Las tablas virtualizan sus filas y columnas.

| Proyecto | Responsabilidad |
| --- | --- |
| Guardian.Core | Modelos, preferencias, filtros e interfaces |
| Guardian.UI | Interfaz, comandos, temas y bandeja |
| Guardian.Processes | Procesos y verificación Authenticode opcional |
| Guardian.Network | Tablas IPv4 e IPv6 de IP Helper |
| Guardian.Windows | Contadores del equipo, estado de antivirus, inicio y firewall |
| Guardian.FileMonitor | Observación de carpetas y cola acotada |
| Guardian.RemoteAccess | Consultas de Windows Event Log |
| Guardian.Privacy | Páginas de privacidad de Windows |
| Guardian.ThreatDetection | Reglas de consumo sostenido y ráfagas |
| Guardian.Storage | Persistencia, filtros y retención SQLite |
| Guardian.Infrastructure | Coordinación de la toma de muestras y aplicaciones vigiladas |

Core, Storage, Infrastructure, ThreatDetection y FileMonitor usan `net10.0`. Los otros módulos usan `net10.0-windows`. SQLite usa WAL, consultas parametrizadas y escrituras agrupadas en transacciones. El publicador genera una distribución autocontenida para `win-x64`.

## Dependencias verificadas en NuGet

| Dependencia directa | Versión | Licencia |
| --- | --- | --- |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Microsoft.Extensions.DependencyInjection | 10.0.15 | MIT |
| Microsoft.Data.Sqlite | 10.0.15 | MIT |
| System.Security.Cryptography.ProtectedData | 10.0.15 | MIT |
| Microsoft.Diagnostics.Tracing.TraceEvent | 4.0.2 | MIT |
| System.ServiceProcess.ServiceController | 10.0.15 | MIT |
| System.Diagnostics.EventLog | 10.0.15 | MIT |
| Microsoft.NET.Test.Sdk | 18.12.0 | MIT |
| xUnit | 2.9.3 | Apache-2.0 |
| xunit.runner.visualstudio | 3.1.5 | Apache-2.0 |

SQLitePCLRaw 2.1.13 es transitivo y declara Apache-2.0. SQLite es de dominio público. Los paquetes de ejecución .NET y WPF 10.0.15 declaran MIT. Inno Setup se usa como compilador externo en Windows. [Avisos de terceros](THIRD_PARTY_LICENSES.txt)

La fase 2 emplea WTS para sesiones activas, DPAPI para evidencia del historial, DWM para material de ventana e INetFwPolicy2 e INetFwRule para el firewall. El motor YARA se inicia solo tras selección, verificación de hash y confirmación. Los tipos portables permiten probar la asociación de auditoría y la forma de persistencia sin simular las APIs de Windows.
