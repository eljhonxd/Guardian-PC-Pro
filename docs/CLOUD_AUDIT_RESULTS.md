# Resultados de auditoría en la nube · Guardian PC Pro 0.6.0

La rama `guardian-0.6-auditoria-nube` parte de `c467fa8`. El paquete de referencia se descargó desde la ejecución de ese commit y se comprobaron tanto el resumen del artefacto de Actions como el SHA-256 de su ZIP. La auditoría se ejecutó en máquinas efímeras Windows Server 2025 de GitHub Actions.

## Evidencia y distribución

- La ejecución de `95fe6bd` aprobó 33 casos gráficos. Contiene 24 capturas del escritorio, cuatro pares de capturas antes y después, el gráfico de consumo, alcance de pruebas y registro de errores. [Capturas y resultados](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46176955260/artifacts/15276605447)
- Windows aprobó 86 pruebas de conjunto, 49 de dominio, 16 de SQLite y 21 de la suite nativa. Linux aprobó las 65 portables. La comprobación de paquetes directos y transitivos consultó NuGet y no encontró avisos. [TRX de Windows](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46176955279/artifacts/15276011707)
- La compilación publicó el instalador, el portable autocontenido y SHA256SUMS.txt. Actions descargó el artefacto por ID y comprobó sus dos hashes. Los paquetes de prueba carecen de firma propia de Guardian. [EXE, ZIP y hashes](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46176955279/artifacts/15275742303)
- Se comprobó la instalación de 0.5.0, la actualización real, la migración SQLite de 5 a 6, el arranque desde el protocolo, la retirada de accesos directos y la desinstalación con conservación o eliminación expresamente confirmada. [Ciclo del instalador](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46175949791/artifacts/15274789955)
- El portable de referencia arrancó con una regla saliente de bloqueo exclusiva para su ruta. La instancia volvió a abrir tras el cierre forzado, con `quick_check = ok` y cero conexiones TCP externas establecidas en seis muestras. El muestreo no cubre sesiones muy breves ni UDP. [Aislamiento y recuperación](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173930633/artifacts/15274249818)

## Correcciones del binario

| Hallazgo | Cambio | Evidencia posterior |
| --- | --- | --- |
| Windows añade una barra final al normalizar el URI. La ruta recibida no abría Diagnóstico. | Se acepta la barra final solo para las dos rutas fijas, con regresiones para formas válidas e inválidas. | La versión instalada abrió Diagnóstico mediante el registro de Windows. |
| Las tablas estrechas cortaban rutas, direcciones y evidencias sin acceso aparente al texto completo. | El texto largo muestra puntos suspensivos y tiene una ayuda emergente con el valor completo. | Capturas reales de Procesos, panel oscuro y panel claro. |
| La columna de evidencia de Historial quedaba reducida al ancho del encabezado. | Tiene un mínimo desplazable horizontalmente y se muestran rótulos del intervalo. | Capturas reales de Historial con el mismo filtro antes y después. |
| En el escritorio de nube aparecía un fondo negro continuo al pedir el material. | Se extendió el marco DWM y se mantuvo la ruta de reserva con fondo del tema. | El cambio de composición se ve en el runner. La aceptación de Mica y Acrylic en Windows 11 queda pendiente. |

## Rendimiento

La repetición de 15 minutos del binario con las correcciones visuales obtuvo 91 muestras y cierre normal en 104 ms. Las medias de CPU usan el incremento acumulado de tiempo del proceso ponderado por el tiempo real y los cuatro procesadores lógicos del runner. RAM indica conjunto de trabajo. Los contadores de E/S del proceso incluyen operaciones que Windows pueda atender en caché y no equivalen a E/S física de disco.

| Estado | RAM media y pico (MiB) | Memoria privada media y pico (MiB) | CPU media y pico por intervalo |
| --- | ---: | ---: | ---: |
| Visible, activa | 146,60 / 191,77 | 74,23 / 84,55 | 0,549 % / 6,612 % |
| Minimizada, activa | 65,74 / 98,52 | 73,56 / 78,71 | 0,147 % / 0,919 % |
| Visible, pausada | 54,58 / 91,45 | 72,47 / 78,21 | 0,016 % / 0,386 % |

Se observaron 12–27 hilos y 667–723 identificadores. La base permaneció en 69 632 bytes. Entre la primera y última muestra el contador de lectura aumentó 3 185 632 bytes y el de escritura 341 bytes, con WAL y SHM ausentes en los instantes de muestreo. El gráfico, el CSV por estado y los datos brutos están publicados. [Prueba de 15 minutos](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46175982753/artifacts/15276272438)

Las pruebas de 1 h y 5 h 45 min se ejecutan sobre el ZIP publicado de `c467fa8`, así que sus cifras describen la referencia. Las ejecuciones hospedadas admiten hasta seis horas de job; las ocho horas continuas requieren otro runner. [Resultados prolongados cuando finalice cada job](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173444445) · [Límites de Actions](https://docs.github.com/en/actions/reference/limits)

## Alcance pendiente

- El adaptador ofreció 1024 × 768 a 96 DPI. Las resoluciones y escalas adicionales, Narrador, fluidez visual y los materiales de Windows 11 quedan pendientes.
- La interfaz verificó una alerta de integridad y coincidencias YARA inocuas. ETW de tráfico local se comprueba en la suite nativa. Se consultó la visibilidad de sesiones, el visor de Defender y registros de Windows. Aceptación pendiente con sesión RDP real, SACL y eventos Security 4663, Sysmon instalado, clic en la notificación nativa y coexistencia con Kaspersky.
- Las pruebas de ráfaga, PID reutilizado y destinos no reconocidos comprueban la categoría de revisión. Aún falta calibración con cargas legítimas variadas y permisos de cuenta estándar.
- El alcance de cada caso gráfico está en su CSV. Controles sin caso propio, incluidas variantes adicionales de filtros, cancelaciones y opciones de la bandeja, quedan pendientes de comprobación individual.
- Las series de rendimiento no determina ausencia de fugas. Se necesita aceptación prolongada también en Windows 11 con actividad real y el mismo paquete candidato. [Matriz de 34 requisitos](REQUIREMENTS_1_0.md) · [Alcance de privacidad](PRIVACY_CLOUD_AUDIT.md) · [Informe de seguridad](SECURITY.md)
