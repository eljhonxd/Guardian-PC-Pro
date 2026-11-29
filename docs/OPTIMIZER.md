# Guardian Optimizer

En **Optimización** de Guardian PC Pro, el resumen muestra contadores vivos, sus fuentes y observaciones de lentitud. Abre **Memoria RAM**, **Limpieza** o **Inicio automático** para añadir acciones. En **Resumen** puedes revisar y vaciar la selección. **Analizar y optimizar** mide el estado del equipo, muestra la selección y pide confirmación antes de actuar. Consulta el resultado de cada acción y las mediciones antes y después en **Historial**. La RAM disponible varía con la carga y los dos instantes medidos no prueban causalidad.

## Acciones y restauración

| Sección | Acción y efecto | Restauración |
| --- | --- | --- |
| Memoria RAM | Envía la solicitud normal de cierre a una ventana de la sesión del usuario, tras comprobar identidad, ruta y PID. Guarda tu trabajo primero. Windows o la aplicación pueden rechazar el cierre o solicitar más intervención. | Abre la aplicación de nuevo. El contenido sin guardar depende de esa aplicación. |
| Limpieza | Aparta únicamente temporales de Guardian identificados por nombre, con más de 24 horas. Verifica identidad, fecha, tamaño, uso compartido y enlaces de cada archivo. Apartar conserva el espacio ocupado. | Restaura desde el historial, si el nombre original sigue libre. La purga posterior distingue tamaño lógico retirado y cambio de espacio libre de la unidad. Exige otra confirmación y es irreversible. |
| Inicio automático | Permite retirar individualmente un valor `HKCU Run` cuyo ejecutable elegible esté bajo `LocalAppData\Programs`. Consulta otras ubicaciones y mecanismos desde Windows. La comprobación previa de Windows puede competir con cambios simultáneos de otro programa. | Restablece nombre, comando y tipo de valor sin reemplazar una entrada existente. |
| Aplicaciones instaladas | Lee las entradas de desinstalación de Windows. Usa **Abrir aplicaciones de Windows** para desinstalar con la interfaz oficial. | Cada instalador define sus opciones. |

Para revisar la papelera, temporales de otros programas y categorías del sistema, usa **Sensor de almacenamiento**. La limpieza propia mantiene el archivo apartado en la misma carpeta antes de cualquier purga. En **Almacenamiento** puedes buscar archivos por nombre o ruta. La verificación de duplicados es optativa, compara tamaños y calcula SHA-256 con un presupuesto de 2 GiB por exploración. Se visitan como máximo 50 000 entradas por análisis. Se omiten redirecciones, archivos fuera de línea y rutas protegidas. Las cifras son tamaños lógicos y los candidatos se conservan.

**Gaming** e **IA y productividad** funcionan durante la sesión. Permiten elegir un ejecutable para observarlo. El segundo perfil también muestra procesos Python. Los perfiles espacian las actualizaciones del panel y reducen las transiciones de Guardian. Puede solicitarse el cierre de aplicaciones elegidas desde **Memoria RAM**. Guardian deja el Modo Juego bajo control de Windows. Las variaciones de FPS necesitan mediciones independientes sobre juegos reales.

## Fuentes y cobertura

- PDH expone CPU por procesador lógico, frecuencia, paginación, rendimiento y latencia agregada de discos, motores GPU y memoria dedicada utilizada si el controlador los publica. GPU indica el motor de mayor actividad calculado con los contadores disponibles. DXGI aporta la capacidad de VRAM dedicada de los adaptadores locales. El detalle por fabricante queda pendiente.
- GetPerformanceInfo informa RAM, caché residente y compromiso. EnumPageFiles aporta el tamaño y uso del archivo de paginación cuando es accesible. La caché y el compromiso son mediciones diferentes.
- Windows Storage y CIM pueden exponer estado de salud, desgaste y temperaturas de almacenamiento y zonas ACPI. Cada controlador decide la cobertura. Una zona ACPI carece de atribución automática a la CPU o GPU. El estado informado no reemplaza un diagnóstico SMART completo.
- Las tarjetas y recomendaciones distinguen datos ausentes. Los umbrales de diagnóstico requieren tres muestras próximas en el tiempo donde aplica. El aumento de memoria privada es un motivo de revisión, sin diagnóstico de fuga. Inactividad, latencia por dispositivo, limitación térmica y carga del juego requieren fuentes adicionales.
- En Inicio se muestra el editor declarado y se puede consultar Authenticode con confianza local. El impacto registrado y el estado de cada aplicación se consultan en Windows. El inventario de aplicaciones depende del registro Win32 y puede omitir paquetes de Microsoft Store. La validación física de referencia para Intel Core i5-12400F, RTX 5070 Ti y Samsung 990 Pro requiere Windows 11 en ese hardware.

## Privacidad, permisos y pruebas

No se añade una API externa, una descarga en tiempo de ejecución ni una dependencia. El módulo no eleva privilegios. Las consultas de hardware usan comandos locales fijos de Windows con un límite de tiempo y sin perfiles de PowerShell. El cierre normal se limita a ventanas elegibles y no usa terminación de aplicaciones vigiladas. Los permisos efectivos y las fuentes pueden variar según la cuenta. Los análisis de almacenamiento y hashes se ejecutan a petición y se pueden cancelar. El muestreo de Optimizer se detiene al cambiar de sección principal, minimizar o salir.

El historial local usa DPAPI por usuario. Registra acciones y sus datos indispensables antes de aplicar cambios reversibles. Si Windows no confirma una acción o la app se cierra inesperadamente, la entrada preparada permite revisar su estado. Un archivo o valor reemplazado se conserva. Las rutas y comandos aparecen solo dentro de la app y de su historial protegido. DPAPI no protege frente a otros procesos que ya controlen la misma cuenta.

El flujo de Windows publica capturas, resultados de UI Automation y un perfil de 15 minutos del proceso. Los casos usan archivos y aplicaciones sintéticos y nunca ejecutan la entrada de inicio de prueba. Comprueba los resultados de la rama en [GitHub Actions](https://github.com/eljhonxd/Guardian-PC-Pro/actions?query=branch%3Aguardian-optimizer).

## Pruebas de aceptación en Windows 11

1. Desde la ejecución de compilación de la rama, descarga el artefacto `GuardianPCPro-win-x64`. Comprueba el EXE y el ZIP con la [guía de instalación](INSTALLATION.md). Ejecuta el instalador o extrae el ZIP completo y abre `GuardianPCPro.exe`.
2. En **Optimización**, espera dos muestras. Abre **Salud del hardware** y comprueba que las mediciones disponibles y sus fuentes coincidan con el equipo. Contrasta RAM, CPU y memoria dedicada con el Administrador de tareas mientras una aplicación habitual está inactiva y mientras usa recursos.
3. Cambia el tema, la escala y el tamaño de la ventana. Comprueba que las diez secciones, sus controles y el historial se puedan recorrer con teclado. Comprueba si Narrador identifica las etiquetas. Repite con diferentes opciones de material.
4. Trabaja con una carpeta propia vacía. Crea dos copias de un archivo inocuo y otro del mismo tamaño con contenido diferente. Marca la comprobación SHA-256, prueba el filtro y repite cancelando el análisis. Verifica que todos los archivos de la carpeta sigan presentes.
5. En una VM de pruebas, usa una aplicación propia que muestre una ventana y permita guardar antes de cerrar. Comprueba el rechazo de la confirmación, el cierre normal, las dos mediciones y la reapertura manual. Usa solo una entrada sintética de inicio y comprueba que su restauración conserve cualquier reemplazo existente.
6. En el equipo de referencia, verifica por separado el nombre y los contadores publicados por el SSD NVMe y la GPU. Para interpretar diferencias de rendimiento, registra la carga, la versión del controlador y la duración. Repite con el panel visible y minimizado y compara muestras equivalentes.

Las mediciones de estabilidad de GitHub Actions usan una máquina efímera. En su CSV, `visible-pausada` se refiere a la monitorización defensiva de Guardian. Optimizer sigue consultando sus contadores mientras su panel está visible. Ninguna captura del runner acredita FPS, temperaturas de un equipo físico ni compatibilidad con un juego concreto.

## Resultados publicados

Las pruebas de `ce8fdfd` ejecutaron el portable autocontenido en un escritorio interactivo de Windows Server 2025 a 1024 × 768. Pasaron 47 comprobaciones de escritorio, 10 de Optimizer, y se publicaron 12 PNG del módulo. Se comprobó una negativa antes de apartar un archivo, su restauración, la conservación del archivo excluido, la cancelación del selector, dos duplicados reales, el cierre normal y la restauración de un valor sintético de inicio. Se observaron el ejecutable elegido en ambos perfiles, el inventario instalado, la respuesta de los sensores y ambos temas. [Capturas, casos y errores](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46206252890/artifacts/15287523988)

Windows aprobó 92 pruebas, incluidas la protección de archivos en uso, el rechazo de una restauración sobre un archivo existente y la eliminación permanente de un temporal sintético. Linux aprobó las 68 pruebas portables. La compilación verificó el EXE y el ZIP publicados leyendo sus SHA-256. [Instalador, portable y hashes](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46206252897/artifacts/15287717709) · [Resultados TRX](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46206252897/artifacts/15288220692)

El perfil de 15 minutos de `ce8fdfd` duró 900,004 segundos. Guardian respondió en las 91 muestras y cerró con código 0. Windows mostró la ventana en 2,084 segundos y cerró el proceso en 119 ms. La consulta del registro de aplicaciones no devolvió excepciones ni bloqueos de Guardian. SQLite mantuvo 69 632 bytes y se observaron entre 13 y 29 hilos y entre 780 y 834 identificadores. Los contadores de E/S del proceso aumentaron en 3 185 649 bytes de lectura y 341 de escritura. Windows puede atender estas operaciones en caché.

| Escenario | RAM media / pico (MiB) | Memoria privada media / pico (MiB) | CPU media / pico por intervalo |
| --- | ---: | ---: | ---: |
| Visible, monitorización activa | 152,43 / 202,74 | 82,32 / 92,51 | 0,588 % / 7,548 % |
| Minimizado, monitorización activa | 70,63 / 102,41 | 84,02 / 87,87 | 0,155 % / 0,882 % |
| Visible, monitorización defensiva pausada | 58,32 / 95,52 | 85,00 / 89,90 | 0,021 % / 0,463 % |

Los porcentajes de CPU se calculan sobre los cuatro procesadores lógicos del runner. Las mediciones corresponden al proceso completo de Guardian y al escenario ensayado. Los ensayos de equipo físico, sesiones más largas y escalas adicionales siguen pendientes. [CSV, gráfica y registro de errores](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46206252890/artifacts/15288133479)

## Fase 2 · Limpieza, diagnóstico y perfiles

En **Limpieza**, usa **Obtener vista previa**. Al seleccionar una categoría, Guardian indica los bytes visibles, la ubicación, el motivo y el riesgo. **Revisar selección en Windows…** solicita permiso para abrir las recomendaciones de almacenamiento. Windows presenta sus propios tamaños. Allí puedes revisar y confirmar la selección. Guardian abre Configuración sin seleccionar categorías. Para los temporales propios de Guardian se conserva el flujo independiente de selección, confirmación, restauración y purga.

| Categoría de consulta | Qué mide Guardian | Qué puede faltar |
| --- | --- | --- |
| Temporales antiguos del usuario | Archivos `.tmp` y `.temp` de más de 30 días en el primer nivel de la carpeta Temp del perfil local | Subcarpetas, archivos que Windows mantiene abiertos y otras extensiones |
| Informes de errores archivados | Archivos `Report.wer` de más de 30 días en las carpetas archivadas de WER del usuario | Informes globales, volcados y adjuntos |
| Caché de sombreadores DirectX | Entradas `.idx`, `.val` o `.bin` de más de siete días en el primer nivel de D3DSCache | Subcarpetas y otras cachés de aplicaciones o controladores |

La estimación tiene un límite de 4 000 entradas por categoría. Omite enlaces, puntos de reanálisis, archivos en la nube, ocultos, de solo lectura o protegidos. La vista previa abre manejadores locales para consultar metadatos. La aplicación conserva el contenido de estos archivos. [Recomendaciones y opciones de Windows](https://learn.microsoft.com/windows/apps/develop/launch/launch-settings)

### Interpretar la lentitud

- **CPU y aplicaciones.** La CPU total se evalúa con tres muestras próximas. En Memoria, la CPU sostenida usa al menos cuatro observaciones que abarcan 20 segundos o más. Las métricas de cada proceso se agrupan por PID y hora de inicio. La ausencia de ventana y la actividad en segundo plano se describen como observaciones. Una tarea en segundo plano puede ser necesaria.
- **RAM y paginación.** La presión requiere tanto poca RAM disponible como poco margen de compromiso. Las lecturas de paginación también pueden corresponder a archivos mapeados. El crecimiento de memoria privada tolera pequeñas liberaciones entre muestras. Las recomendaciones muestran procesos observados con crecimiento o carga y, bajo presión, destacan a los de mayor memoria privada.
- **Almacenamiento.** Las instancias de disco físico de PDH distinguen una unidad ocupada de una con latencia alta. El estado SSD/NVMe y el nombre comercial se consultan aparte en Windows Storage. Los resultados de la VM usan discos virtuales.
- **GPU y VRAM.** El diagnóstico distingue saturación persistente de un motor y uso ≥ 95 % de la capacidad dedicada del mismo adaptador, cuando el identificador de PDH coincide con DXGI. El total agregado de VRAM se muestra aparte. El diagnóstico emplea el margen observado como indicio.
- **Temperaturas.** Usa **Consultar salud del hardware**. Las lecturas recientes de temperatura de almacenamiento provienen de Windows Storage. En equipos con el controlador NVIDIA DCH, la aplicación puede consultar temperatura, carga y reloj mediante NVML de System32. El umbral de revisión usa el valor reportado por el controlador cuando está disponible, o una referencia conservadora de 90 °C para NVIDIA y de 70 °C para almacenamiento. No se atribuyen las zonas ACPI a la CPU ni se deduce limitación térmica de la frecuencia. Las consultas CIM muestran identificación, núcleos y frecuencia declarada de CPU y capacidad, tipo y velocidad declarada de los módulos de memoria. [API NVML de NVIDIA](https://docs.nvidia.com/deploy/nvml-api/latest/nvml-api-reference.html)

### Preparar una sesión de Gaming o IA

1. Elige el juego o aplicación de trabajo en su perfil.
2. En **Memoria RAM**, selecciona una aplicación prescindible con ventana. Regresa a **Modo Gaming** o **Modo IA** y pulsa **Añadir aplicación seleccionada**. Se conservan dos listas distintas durante la sesión de Guardian.
3. Pulsa **Preparar cierres** para incorporar al plan solo instancias que coinciden, tienen una muestra reciente de actividad baja y son elegibles. Comprueba la lista y pulsa **Analizar y optimizar**. Lee los cambios y confirma después de guardar tu trabajo.
4. Lee el informe antes y después. Incluye RAM disponible, memoria comprometida, CPU y lecturas de paginación.

El cierre se solicita a la ventana de la instancia identificada. El juego y la aplicación elegidos, los ejecutables reconocidos de seguridad, antitrampas y cargas comunes de IA o compilación quedan fuera de la lista. La comprobación de actividad previa al cierre añade una muestra breve de CPU. Guardian carece de una fuente general para saber si un programa está procesando datos en GPU o espera una tarea, así que la selección y confirmación humanas siguen siendo necesarias. La aplicación conserva sus sensores defensivos y evita manipular servicios o protecciones.

### Estabilidad y límites de la nube

Al abandonar Optimizer o minimizar, se pausa su temporizador. Si no se reabre en ocho segundos, libera la consulta PDH cuando terminan las operaciones activas. Las tablas detalladas de procesadores y los gráficos se actualizan al mostrarse. Las consultas de hardware se ejecutan a petición. El analizador de archivos mantiene sus límites de alcance, cancelación y volumen de lectura.

El flujo de la rama ejecuta las comprobaciones de escritorio previas y tres casos nuevos. La comparación usa dos sesiones de 20 minutos, con el commit base y la fase 2. Ambas recorren Optimizer abierto, otra sección visible, aplicación minimizada y análisis repetidos de los mismos archivos sintéticos. La base abrió el selector de carpetas. La fase 2 usa el campo de ruta de la interfaz y comprueba que se complete cada nuevo análisis. Las series se toman en máquinas virtuales distintas y muestran las diferencias observadas. La variación del runner y la diferencia en los controles de inicio del análisis impiden atribuir los cambios al código.

La temperatura por núcleo del Intel Core i5-12400F, la compatibilidad con juegos y antitrampas, las cifras de FPS y la cobertura real de la RTX 5070 Ti, DDR5 y el Samsung 990 Pro necesitan pruebas en Windows 11 físico. Guardian emplea servicios y métricas documentados y deja la configuración de hardware en manos de Windows y del fabricante.

### Resultados verificados de la fase 2

En `be5a842`, Windows aprobó 96 pruebas automatizadas y 50 comprobaciones en un escritorio Windows Server 2025. Linux aprobó 70 pruebas portables. La sesión gráfica se ejecutó a 1024 × 768 y dejó 16 capturas de Optimizer. Se comprobaron los tamaños de archivos sintéticos, la negativa a la revisión de Windows, los límites de las rutas para el análisis, la separación de las listas Gaming e IA y el cierre normal de una aplicación opcional después de confirmar. [Capturas y registro gráfico](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46226531644/artifacts/15295889651) · [Resultados TRX](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46226531649/artifacts/15295379186)

GitHub Actions publicó y verificó `GuardianPCPro-Setup-x64.exe`, `GuardianPCPro-Portable-x64.zip` y `SHA256SUMS.txt`. Los paquetes de prueba siguen el proceso de instalación y actualización local del proyecto. [Descargar distribución y hashes](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46226531649/artifacts/15295558762)

La sesión de estabilidad del candidato completó 1 200,004 segundos y respondió en las 121 muestras. Ejecutó cinco análisis de 64 archivos sintéticos de 2 MiB. Abrió la ventana en 1 866 ms, cerró en 79 ms con código 0 y la consulta de errores de aplicación quedó vacía. SQLite se mantuvo en 69 632 bytes durante la sesión. [Capturas, métricas y registro de la sesión](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46226531644/artifacts/15296846709)

| Escenario | RAM media base → fase 2 (MiB) | CPU media base → fase 2 (% del equipo) |
| --- | ---: | ---: |
| Optimizer abierto | 230,28 → 167,51 | 1,395 → 1,007 |
| Otra sección visible | 154,88 → 97,34 | 0,199 → 0,149 |
| Ventana minimizada | 73,38 → 60,55 | 0,104 → 0,097 |
| Análisis repetidos | 213,23 → 119,03 | 0,692 → 0,401 |

Estos valores corresponden a todo el proceso de Guardian. Cada versión tiene una sola sesión válida en una máquina virtual distinta. En la fase de análisis, la base utilizó el selector nativo y el candidato utilizó la entrada de ruta. Las diferencias observadas no establecen un efecto causal. La descarga incluye ambos CSV originales, las gráficas temporales y la comparación por escenario. [Gráficas comparativas de las dos sesiones](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46226531644/artifacts/15297245850)
