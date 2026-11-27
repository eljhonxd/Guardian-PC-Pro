# Validación de Guardian PC Pro 0.3.0

La rama de revisión parte de 559f4eb. Los trabajos de CI ejecutan restauración, compilación Release y pruebas en Linux y en windows-2025. El job Windows valida el motor oficial YARA 4.6.0 con texto sintético y usa una conexión TCP de bucle local para comprobar ETW. YARA se descarga solo al ejecutar la prueba, con SHA-256 fijado. El instalador y la distribución portable se publican con sus sumas SHA-256 tras pasar las pruebas.

| Verificación local en Debian | Resultado |
| --- | --- |
| Compilación cruzada de 14 proyectos | 0 advertencias y 0 errores |
| Núcleo y modelos de sensores | 31 pruebas aprobadas |
| Integración SQLite | 8 pruebas aprobadas |
| Auditoría directa y transitiva de paquetes | Sin avisos en las fuentes consultadas |

Las pruebas portables verifican la sustitución de PID, pérdida de continuidad, máscaras 4663, integridad con dos observaciones, retención por bytes y revocación de ámbito. Los resultados de Windows se consultan por commit en GitHub Actions. Se conservan las pruebas anteriores.

## Medición y escritorio pendiente

Desde un Windows 11 autorizado usa la [lista de aceptación](WINDOWS_TESTING.md) y el [procedimiento de medición](PERFORMANCE.md). El runner usa Windows Server y no cubre la experiencia gráfica, la SACL real del usuario, el efecto de la caché de disco, la configuración de Sysmon, la coexistencia con antivirus ni el proceso interactivo de instalación y desinstalación.
