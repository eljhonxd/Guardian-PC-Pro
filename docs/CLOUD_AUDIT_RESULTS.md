# Resultados de auditoría en la nube · Guardian PC Pro 0.6.0

La rama `guardian-0.6-auditoria-nube` parte de `c467fa8`. El paquete de referencia se descargó desde la ejecución de ese commit y se comprobaron tanto el resumen del artefacto de Actions como el SHA-256 de su ZIP. La auditoría se ejecutó en máquinas efímeras Windows Server 2025 de GitHub Actions.

## Evidencia y distribución

- El binario de `18ba405` aprobó 37 casos gráficos. La repetición con los mismos cambios de producto en `f423107` contiene 26 capturas del escritorio, cinco pares de capturas antes y después, el gráfico de consumo, alcance de pruebas y registro de errores. [Capturas y resultados](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46201195489/artifacts/15284634983)
- La ejecución del binario auditado aprobó 88 pruebas en Windows, 50 de dominio, 16 de SQLite y 22 nativas. Linux aprobó las 66 portables en la misma ejecución. La comprobación de paquetes directos y transitivos consultó NuGet y no encontró avisos. [TRX de Windows](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46200792046/artifacts/15285299438)
- La compilación publicó el instalador, el portable autocontenido y SHA256SUMS.txt. Actions descargó el artefacto por ID y comprobó sus dos hashes. Los paquetes de prueba carecen de firma propia de Guardian. [EXE, ZIP y hashes](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46200792046/artifacts/15285429066)
- Se comprobó la instalación de 0.5.0, la actualización real, la migración SQLite de 5 a 6, el arranque desde el protocolo, la retirada de accesos directos y la desinstalación con conservación o eliminación expresamente confirmada. [Ciclo del instalador](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46200792002/artifacts/15285905249)
- El portable de referencia arrancó con una regla saliente de bloqueo exclusiva para su ruta. La instancia volvió a abrir tras el cierre forzado, con `quick_check = ok` y cero conexiones TCP externas establecidas en seis muestras. El muestreo no cubre sesiones muy breves ni UDP. [Aislamiento y recuperación](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173930633/artifacts/15274249818)
- La versión instalada detectó un lote real de renombrados de archivos inocuos y guardó una alerta de revisión. La acción del aviso nativo no estuvo disponible en el árbol de automatización del runner. El arranque por el protocolo instalado se verificó de forma independiente. [Prueba del aviso](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46201922731/artifacts/15286136377)

## Correcciones del binario

| Hallazgo | Cambio | Evidencia posterior |
| --- | --- | --- |
| Windows añade una barra final al normalizar el URI. La ruta recibida no abría Diagnóstico. | Se acepta la barra final solo para las dos rutas fijas, con regresiones para formas válidas e inválidas. | La versión instalada abrió Diagnóstico mediante el registro de Windows. |
| Las tablas estrechas cortaban rutas, direcciones y evidencias sin acceso aparente al texto completo. | El texto largo muestra puntos suspensivos y tiene una ayuda emergente con el valor completo. | Capturas reales de Procesos, panel oscuro y panel claro. |
| La columna de evidencia de Historial quedaba reducida al ancho del encabezado. | Tiene un mínimo desplazable horizontalmente y se muestran rótulos del intervalo. | Capturas reales de Historial con el mismo filtro antes y después. |
| La consulta de una regla inexistente producía un error de archivo. | Se reconoce el código de ausencia que Windows entrega por COM. Los demás errores conservan su tratamiento. | La regresión falló antes y pasó después. Se creó, comprobó y revirtió la regla de una copia de prueba. |
| La referencia TCP podía guardarse por automatización pero el cuadro quedaba recortado a 1024 × 768. | La ficha tiene desplazamiento vertical que deja accesibles el campo y el estado. La tabla de conexiones mantiene altura acotada. | Se guardó, releyó y desactivó una dirección de documentación. La captura mostró el editor completo desplazado. |
| En el escritorio de nube aparecía un fondo negro continuo al pedir el material. | Se extendió el marco DWM y se mantuvo la ruta de reserva con fondo del tema. | El cambio de composición se ve en el runner. La aceptación de Mica y Acrylic en Windows 11 queda pendiente. |

## Rendimiento

La repetición de 15 minutos de `18ba405` obtuvo 91 muestras, abrió la ventana en 1 985 ms y cerró normalmente en 67 ms. Las medias de CPU usan el incremento acumulado de tiempo del proceso ponderado por el tiempo real y los cuatro procesadores lógicos del runner. RAM indica conjunto de trabajo. Los contadores de E/S del proceso incluyen operaciones que Windows pueda atender en caché y no equivalen a E/S física de disco.

| Estado | RAM media y pico (MiB) | Memoria privada media y pico (MiB) | CPU media y pico por intervalo |
| --- | ---: | ---: | ---: |
| Visible, activa | 145,19 / 191,68 | 73,96 / 82,90 | 0,389 % / 4,712 % |
| Minimizada, activa | 65,26 / 98,38 | 73,39 / 78,00 | 0,116 % / 0,575 % |
| Visible, pausada | 53,26 / 91,70 | 71,92 / 77,33 | 0,010 % / 0,312 % |

Se observaron 12–25 hilos y 664–717 identificadores. La base permaneció en 69 632 bytes. Entre la primera y última muestra el contador de lectura aumentó 3 185 632 bytes y el de escritura 341 bytes, con WAL y SHM ausentes en los instantes de muestreo. El gráfico, el CSV por estado y los datos brutos están publicados. [Prueba de 15 minutos](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46200792009/artifacts/15285124677)

La prueba de 1 h sobre el ZIP publicado de `c467fa8` terminó con código 0, sin bloqueos ni eventos de excepción. La RAM llegó a 192,53 MiB visible y 70,37 MiB minimizada. La CPU media ponderada de esos dos estados fue 0,189 % y 0,061 %. El archivo SQLite mantuvo 69 632 bytes. [Prueba de 1 hora](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173444445/artifacts/15275774651)

La prueba sobre el mismo ZIP de referencia duró 5 h 45 min. El proceso respondió en las 2 071 muestras, abrió la ventana en 1 676 ms y cerró en 73 ms con código 0 y sin eventos de excepción. El pico de RAM fue 192,82 MiB visible y 72,63 MiB minimizada. La CPU media ponderada fue 0,137 % y 0,087 %, respectivamente. La memoria privada alcanzó 85,31 MiB y el archivo SQLite mantuvo 69 632 bytes. [Prueba de 5 h 45 min](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173444445/artifacts/15286667194)

La evidencia agrupada incluye ambos CSV originales, las series que agrupan intervalos inferiores a un segundo y las gráficas recalculadas a partir de los contadores acumulados del proceso. Las ejecuciones hospedadas admiten hasta seis horas por trabajo. La prueba de ocho horas continuas requiere otro runner. [Mediciones y gráficas](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46203161723/artifacts/15286133585) · [Límites de Actions](https://docs.github.com/en/actions/reference/limits)

## Alcance pendiente

- El adaptador ofreció 1024 × 768 a 96 DPI. Las resoluciones y escalas adicionales, Narrador, fluidez visual y los materiales de Windows 11 quedan pendientes.
- La interfaz verificó una alerta de integridad y coincidencias YARA inocuas. La activación y detención de ETW se comprobaron en la interfaz y el tráfico local en la suite nativa. Se consultó la visibilidad de sesiones, el visor de Defender y registros de Windows. Se comprobó el consentimiento y la revocación por carpeta. Aceptación pendiente con sesión RDP real, SACL y eventos Security 4663, Sysmon instalado, clic en la notificación nativa y coexistencia con Kaspersky. El runner expuso Security y Defender, carecía de Sysmon y tenía la auditoría de lectura de archivos desactivada. [Cobertura de canales](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46199886512/artifacts/15285131891)
- Las pruebas de ráfaga, PID reutilizado y destinos no reconocidos comprueban la categoría de revisión. Una regresión comprueba que una muestra de RAM elevada y un destino no local, sin referencia configurada, se muestran como actividad sin emitir alertas. Aún falta calibración con cargas legítimas variadas y permisos de cuenta estándar.
- El alcance de cada caso gráfico está en su CSV. Controles sin caso propio, incluidas variantes adicionales de filtros, cancelaciones y opciones de la bandeja, quedan pendientes de comprobación individual.
- Las series de rendimiento acotan el consumo en las condiciones probadas. Establecer la ausencia de fugas requiere perfiles adicionales. Se necesita aceptación prolongada también en Windows 11 con actividad real y el mismo paquete candidato. [Matriz de 34 requisitos](REQUIREMENTS_1_0.md) · [Alcance de privacidad](PRIVACY_CLOUD_AUDIT.md) · [Informe de seguridad](SECURITY.md)
