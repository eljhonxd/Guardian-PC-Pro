# Auditoría y validación de Guardian PC Pro 0.4.0

Base revisada: `guardian-0.3-monitorizacion`, commit `dd4738a`. Se revisaron entrada y cierre WPF, monitorización y suscripciones, herramientas nativas, SQLite, dependencias, empaquetado e instalador.

| Hallazgo | Cambio | Evidencia disponible |
| --- | --- | --- |
| Pausa y cierre podían intentar liberar el mismo ciclo antes de que acabara. | Las solicitudes de parada concurrentes comparten una tarea. Se limpian observadores, estado de muestras y cancelación en bloques de cierre. | Pruebas de ciclos ETW y dos paradas concurrentes en Windows. La aplicación completa requiere ejercicio interactivo. |
| Una muestra iniciada antes de modificar aplicaciones podía volver a publicar un ámbito anterior. | Revisión de ámbito al obtener y publicar la muestra. Se evita alimentar ETW cuando está deshabilitado. | Revisión del flujo de muestreo y pruebas previas de identidad. |
| La cuota SQLite recorría el historial por cada lote. Los identificadores podían volver a usarse después de una purga. | Contabilidad persistente transaccional e identificadores crecientes. El cálculo por fila se ejecuta cuando la cuota se supera. | Regresiones SQLite y carga reproducible con 10 000 eventos sintéticos. |
| Las exportaciones escribían directamente al destino y una cancelación podía dejarlo incompleto. | Escritura temporal en la misma carpeta y reemplazo tras completar. Extensiones restringidas y validación de ámbito local. | Prueba que cancela después de escribir y comprueba que el archivo anterior se conserva. |
| Las rutas de carpetas existentes y la purga opcional del desinstalador podían atravesar una redirección. | Validación de componentes de ruta y detección de redirecciones antes de eliminar archivos de datos. | Construcción del instalador. Falta ejecutar la purga en escritorio con un directorio sintético. |
| La vista actualizaba tablas y gráficos aunque estuvieran en otra sección. | Actualización por sección activa y al volver desde bandeja. Las listas y la evidencia tienen límites de memoria. | Revisión del flujo. Falta comparar CPU, RAM y recursos nativos en Windows 11. |
| Los errores de sensores podían parecer cero eventos o falta de actividad. | Diagnóstico por fuente con estado comprobado, disponibilidad, permisos y pérdida de cobertura. El dato sin medir aparece como guion. | Pruebas de estados y regresiones de contadores. |
| Configurar la primera ejecución podía dejar selecciones separadas de las preferencias. | El asistente registra sus preferencias y selecciones nuevas en una sola transacción. Conserva lo existente y las políticas de Windows. | Regresión de rollback con demasiadas carpetas y preservación de umbral existente. |
| Un informe con evidencia textual podía incluir rutas o endpoints sensibles. | El informe por aplicación conserva fechas, muestras, recuentos y fuentes. El historial por nombre omite evidencia y advierte del límite de atribución. | Prueba que verifica que rutas y valores ausentes no se filtran ni se convierten en cero. |

## Seguridad y límites

La revisión del código de producto no encontró un cliente de telemetría, envío automático de datos, captura de credenciales ni cambios sobre antivirus o SmartScreen. ETW y las suscripciones usan APIs locales de Windows. YARA ejecuta solo el motor local seleccionado por el propietario y verifica su SHA-256. Las descargas de paquetes, Inno Setup y el motor de pruebas se hacen en la compilación. El ejecutable distribuido no contiene el motor YARA oficial de pruebas.

DPAPI sigue protegiendo evidencia nueva con el perfil actual. Los metadatos retenidos, archivos históricos anteriores y exportaciones conservan su alcance documentado. Comprobar un archivo o un nombre local no demuestra su origen remoto. Una terminación forzada puede dejar una sesión ETW del sistema hasta que se cierre por su nombre o se reinicie Windows. La firma Authenticode del producto, Windows sin conexión y la coexistencia con Defender y Kaspersky se validan por separado.

## Verificación reproducible

La compilación Linux comprueba los proyectos, el núcleo y SQLite. GitHub Actions usa Windows Server 2025 para los casos nativos, la auditoría de dependencias durante restauración y la construcción de los artefactos. El informe TRX incluye tiempos reales de la prueba SQLite. Estos tiempos corresponden al runner y a la carga sintética. Las pruebas ETW comprueban tráfico de bucle local y que tres ciclos de activación con paradas simultáneas no dejen sesiones nuevas.

Las pruebas de escritorio deben incluir asistente, transiciones y DWM, autoridad de Security y Sysmon real, bandeja, cierre, rendimiento, antivirus y desinstalación. [Pruebas reales en Windows 11](WINDOWS_TESTING.md) · [Procedimiento de rendimiento](PERFORMANCE.md)
