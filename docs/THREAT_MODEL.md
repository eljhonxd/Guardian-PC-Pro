# Modelo de amenazas

Los datos sensibles incluyen rutas, cuentas y orígenes de eventos mostrados, perfiles de uso y exportaciones. Las fronteras de confianza incluyen Windows, el perfil local, los archivos seleccionados, NuGet y el canal de distribución.

| Riesgo | Control | Límite |
| --- | --- | --- |
| PID reciclado o proceso protegido | Identidad PID/hora para CPU y cobertura por sensor | Se comprueba el inicio del proceso en ambas muestras. La asociación puntual sigue siendo temporal. |
| Manipulación privilegiada | Fuente visible y confianza local | Un administrador puede cambiar eventos, sensores y almacenamiento |
| Cambios legítimos en masa | Recuento de rutas distintas, umbral configurable y revisión manual | Sincronizaciones y copias pueden producir avisos |
| Saturación de carpetas | Cola acotada y señal de pérdida | La siguiente muestra puede tener cobertura parcial |
| Acceso al historial | Perfil del usuario, consultas parametrizadas y exportación manual | DPAPI protege evidencia nueva. Otros metadatos, historial anterior y archivos exportados pueden quedar legibles. |
| Fórmulas CSV | Campos entre comillas y prefijo para fórmulas y espacios iniciales | El comportamiento final depende del lector |
| Sustitución de binario o descarga | Hashes, auditoría NuGet y firma local de ejecutables inspeccionados | Pendiente firma del producto. La caché por ruta, tamaño y fecha carece de garantías forenses. |

Guardian observa fuentes autorizadas por Windows. Carece de aislamiento y bloqueo de procesos.

La auditoría 4663 consume la política del dispositivo y su SACL existente. La presencia de ReadData/ListDirectory indica un acceso registrado. La coincidencia con una conexión cercana no demuestra transmisión.
