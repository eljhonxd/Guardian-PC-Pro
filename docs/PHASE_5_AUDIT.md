# Auditoría de seguridad y preestabilidad · 0.5.0

Base examinada: `guardian-0.4-estabilidad` en `7644898`. Se revisaron sensores, dependencias, modelo de vista, almacenamiento, exportaciones, instalador y CI. [Contraste de las 34 secciones](REQUIREMENTS_1_0.md)

| Hallazgo | Corrección o límite |
| --- | --- |
| Consultas de salud repartidas y mensajes libres con posible contexto personal. | Centro automático bajo demanda, métricas acotadas y errores categorizados en memoria. El JSON se construye mediante lista cerrada. |
| Un cierre abrupto podía dejar viva la sesión de trazado. | Registro autenticado con DPAPI por sesión de Windows. La recuperación comprueba propietario y GUID nativo; ante discrepancia conserva la reclamación. Sesiones de versiones anteriores carecen de reclamación. |
| Tamaño lógico no explica los bytes reales de SQLite. | Diagnóstico de BD/WAL/SHM, páginas libres, compactación con observación pausada y copia local consistente. |
| Inicialización sin marca de versión. | DDL transaccional y `user_version`. Lee bases anteriores y rechaza esquemas futuros antes de migrar. |
| La inspección SHA-256 manual podía reutilizar el resultado si se conservaban tamaño y fecha. | La inspección vuelve a leer el ejecutable en cada solicitud y verifica la firma con la misma apertura en lectura. |
| La validación de señales podía mezclarse con actividad habitual. | Los casos sintéticos se ejecutan en un ámbito temporal con monitorización normal pausada y sin escribir en su historial. |
| El instalador anterior dependía de una comprobación manual del hash descargado. | Script local de verificación y apertura explícita. CI vuelve a descargar los paquetes y comprueba ambos hashes después de la subida. |
| La purga al desinstalar podía avanzar con una base en uso. | Comprueba acceso exclusivo a BD, WAL y SHM antes de iniciar la purga opcional. |
| Alto contraste podía seguir usando una paleta de producto. | Respeta los colores del sistema cuando Windows activa alto contraste. Conserva dos temas y opciones DWM para el uso normal. |

## Privacidad, permisos y riesgos residuales

El código de producto utiliza canales, contadores y APIs locales. Las pruebas activas abren solo TCP IPv4 en bucle local y escriben archivos inocuos propios. Guardian no modifica SmartScreen, Defender, Kaspersky ni políticas de auditoría al comprobar el equipo. El motor YARA opcional sigue siendo un binario externo elegido por su propietario y vinculado por hash.

La evidencia nueva se protege con DPAPI. Configuración, selecciones, nombres opcionales y copias deben permanecer en un perfil privado. En una terminación abrupta pueden quedar un archivo temporal de exportación o un registro de recuperación. Guardian recupera solo el ETW verificable y mantiene los archivos desconocidos para inspección. La firma Authenticode del producto sigue pendiente.

## Verificación

La evidencia por commit se obtiene en GitHub Actions. Las pruebas de escritorio, sesiones prolongadas, coexistencia con antivirus y configuración real de Sysmon y SACL quedan pendientes. [Diagnóstico](DIAGNOSTICS.md) · [Lista de aceptación](WINDOWS_TESTING.md)
