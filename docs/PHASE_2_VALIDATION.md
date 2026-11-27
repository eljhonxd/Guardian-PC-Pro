# Validación de la fase 2

| Comprobación | Evidencia local |
| --- | --- |
| Entorno | Debian 13.7 x64, SDK .NET 10.0.404 y MSBuild 18.9.15 |
| Restauración y Release | 14 proyectos, 0 errores y 0 advertencias |
| Dominio y monitorización | 23 pruebas aprobadas |
| SQLite | 5 pruebas de integración aprobadas |
| NuGet | La auditoría de dependencias directas y transitivas no encontró avisos en las fuentes consultadas |
| Inno Setup | Se descargó el instalador oficial 6.7.0 y se verificó que coincide con el SHA-256 fijado en CI |
| Windows y empaquetado | Ver resultados de la ejecución asociada al commit en GitHub Actions. La definición del workflow por sí sola no acredita un artefacto entregado. |
| Escritorio Windows 11 | Pendientes auditoría 4663 con SACL real, visuales y DPI, YARA con motor real, firewall, antivirus y desinstalación |

Las pruebas portables cubren lectura 4663 sintética, exclusión de carpetas hermanas y máscaras ajenas a ReadData, reinicio de PID, correlación acotada, minimización y preservación de registros antiguos. Las pruebas de YARA bloquean hashes incorrectos e inclusiones antes de iniciar ningún proceso. El cifrado efectivo DPAPI se prueba en Windows y el contrato de almacenamiento de BLOB se prueba en Linux.

Para repetir la validación de escritorio consulta [Pruebas en Windows 11](WINDOWS_TESTING.md). Los informes TRX del runner se publican por separado de los binarios.
