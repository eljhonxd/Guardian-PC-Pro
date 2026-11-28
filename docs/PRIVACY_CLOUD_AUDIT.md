# Privacidad y seguridad en la ejecución de nube

## Código de producción

- La red de procesos se consulta mediante IP Helper. Las gráficas del equipo consultan contadores de las interfaces. La captura ETW propia contabiliza metadatos de procesos seleccionados y bytes. Estas fuentes no leen cargas TCP ni el contenido de comunicaciones.
- Los sensores de archivos observan metadatos, rutas, derechos auditados y cambios. SHA-256 lee solo ejecutables seleccionados. YARA ejecuta el motor local elegido tras comprobar su hash y pedir confirmación. El motor recibe el archivo seleccionado deliberadamente, y las reglas se limitan a la revisión local.
- SQLite reside en el perfil actual. DPAPI protege evidencias y las nuevas preferencias sensibles. Las fechas, títulos y algunas rutas siguen siendo metadatos legibles. Las exportaciones explícitas son archivos locales legibles y deben mantenerse con los permisos apropiados.
- El diagnóstico exportado usa un esquema cerrado. El código de producción carece de SDK de telemetría y de un cliente de envío de archivos. El cliente TCP del diagnóstico sintético solo se conecta al bucle local.
- Authenticode consulta la caché local, sin revocación en línea. Los enlaces a Configuración o Seguridad de Windows entregan un URI fijo a Windows. Las notificaciones usan texto fijo con duplicación desactivada y dos rutas de navegación.
- No hay ganchos de teclado, recogida de contraseñas ni cambios automáticos de antivirus. La regla opcional del firewall exige confirmación del usuario y solo administra su propio bloqueo para un ejecutable autorizado.

## Alcance de las comprobaciones observables

La prueba de aislamiento crea una regla saliente de bloqueo para la ruta exacta del ejecutable de la máquina virtual. Comprueba la regla en ActiveStore y la retira al terminar. El programa se abre y conserva la configuración local. Una segunda prueba fuerza el cierre del proceso de prueba, reabre el mismo ejecutable, muestrea TCP por PID y consulta SQLite con quick_check.

El muestreo TCP excluye el bucle local y observa conexiones establecidas en instantes discretos. No cubre datagramas, intentos fallidos, otros procesos ni conexiones breves entre intervalos. La regla actúa sobre el EXE auditado, no sobre el tráfico que Windows o un programa externo pueda generar por separado. El resultado de una ejecución se publica por separado del análisis de código.

El perfil temporal del runner contiene datos sintéticos. Los artefactos incluyen informes, pantallas del runner y métricas sin bases privadas. La validación de permisos de una cuenta de escritorio estándar, Sysmon disponible, coexistencia con otros antivirus y Windows 11 desconectado físicamente permanece en la matriz de aceptación.
