# Diagnóstico local y pruebas sintéticas

Abre **Diagnóstico de sensores**. La primera entrada comprueba el equipo de forma automática. Las entradas siguientes reutilizan la comprobación durante 30 segundos. Usa **Comprobar este equipo** para actualizarla a demanda.

| Fuente | Qué comprueba | Qué necesita |
| --- | --- | --- |
| Procesos, IP Helper y recursos | Estado de la última muestra real | Permisos de la cuenta. Algunos procesos protegidos ofrecen datos parciales. |
| ETW | Estado de la suscripción y recuperación del ámbito propio | Activación explícita y permiso de trazado de Windows. Las pérdidas se señalan. |
| Security | Apertura del canal local sin recuperar entradas | Acceso al canal. Observar archivos además requiere SACL, autorización en Guardian y política de auditoría vigente. |
| Sysmon | Apertura de su canal. El estado de la suscripción se muestra por separado. | Sysmon instalado y acceso autorizado. El evento 3 depende de su configuración. |
| Antivirus | Estado comunicado por el Centro de seguridad de Windows | Servicio de seguridad disponible. Los avisos de Defender se consultan en su propia vista. |
| SQLite | `quick_check(1)` de solo lectura, esquema, tamaño físico de BD/WAL/SHM y páginas reutilizables | Acceso a la base. Una inconsistencia requiere preservar una copia antes de intervenir. |
| Guardian | RAM, memoria privada, hilos e identificadores. CPU de la última muestra cuando monitoriza. | La CPU requiere dos muestras. El guion indica que no se midió. |
| Errores recientes | Hasta 32 categorías de fallos observados en la sesión | El búfer está en memoria y se reinicia con Guardian. |

**Exportar diagnóstico** guarda JSON local. Incluye versión, estados de una lista cerrada, métricas numéricas y recuentos por categoría. Omite rutas, identificadores de procesos o sesiones, direcciones, entradas de Windows, nombres y texto de excepciones. La copia `.guardian-backup` tiene otro propósito e incluye configuración e historial. Guárdala en una ubicación privada.

## Pruebas sintéticas

Pulsa **Pruebas sintéticas → Iniciar pruebas**. Guardian pide confirmación, pausa el muestreo normal y comprueba el proceso actual, un cambio de archivo inocuo, TCP IPv4 de bucle local y una base SQLite temporal. Libera el puerto y retira los archivos propios al finalizar. Puedes cancelar. Guardian restaura el estado anterior de la monitorización y presenta los resultados únicamente en la vista sintética. La prueba no toca políticas, antivirus ni el firewall. Windows puede registrar la actividad del equipo si su auditoría ya estaba configurada.

Las pruebas de ETW, IPv6, YARA y recuperación también se ejecutan de forma separada en el runner Windows. Para SACL, una instancia real de Sysmon y validación visual consulta [Windows 11](WINDOWS_TESTING.md).
