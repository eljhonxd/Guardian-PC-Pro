# Privacidad

La monitorización funciona localmente, sin cuenta, telemetría ni carga automática. El sensor de red consulta tablas y contadores de Windows. Authenticode solicita recuperación desde la caché local.

La base se guarda en `%LOCALAPPDATA%\GuardianPCPro\guardian.db` bajo los permisos del perfil. Puede incluir rutas seleccionadas, nombres de archivos observados, preferencias, picos de memoria y evidencia de alertas. El historial de cambios omite la ruta completa y, por defecto, el nombre de archivo. Puedes guardar solo el nombre desde Configuración. La inspección manual lee el ejecutable seleccionado para calcular su hash. Las consultas de registros de Windows permanecen en la vista.

La retención inicial es de 14 días y 10 000 registros. El historial se puede exportar manualmente y eliminar. Las exportaciones y las copias del equipo tienen su propio ciclo de vida. SQLite puede reutilizar espacio asignado después de podar entradas.

«Pausar» o «Salir completamente» detienen la captura. La selección de carpetas y aplicaciones se conserva al volver a abrir.

La evidencia escrita desde 0.2.0 está protegida con DPAPI del usuario actual. El historial antiguo, la configuración, las rutas seleccionadas y otros metadatos de SQLite conservan su formato. Un proceso del mismo usuario puede acceder a sus claves DPAPI. Los CSV y JSON exportados son texto legible.

Los resultados de Security 4663 y WTS se mantienen en memoria. El análisis YARA requiere elegir un motor y un archivo local. Guardian verifica el hash aportado y pasa al motor externo solo el archivo y las reglas seleccionados. La conducta del motor y sus dependencias depende de su procedencia.

Desde 0.3.0, el historial puede omitir nombres de aplicaciones nuevos y mantiene una cuota lógica, además de caducidad y purga por fecha. Los cambios FSW se agrupan por tipo cuando no se conservan nombres. Los contadores ETW, las conexiones Sysmon y los resultados de auditoría en directo se mantienen en memoria acotada. Guardar una referencia de integridad conserva el SHA-256 del ejecutable seleccionado. La revocación de una carpeta borra la vista de la sesión y desactiva la lectura en Guardian. Windows conserva sus propios registros y reglas hasta que el propietario decida cambiarlos.
