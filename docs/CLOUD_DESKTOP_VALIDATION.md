# Validación gráfica en la nube

El runner hospedado `windows-2025` de GitHub Actions ejecuta el portable en su propia sesión de escritorio. Se comprueban la sesión de entrada, las ventanas de Guardian y su respuesta mediante Microsoft UI Automation. Las capturas PNG son recortes de los píxeles que Windows dibujó en pantalla. Se usan una carpeta temporal, el propio proceso de Guardian y conexiones de bucle local.

## Problemas encontrados durante la ejecución

- El ZIP publicado para el commit `4589c2a` pasó la comprobación SHA-256, pero terminó con una excepción XAML. La altura automática de filas de Diagnóstico estaba escrita como `Auto` para una propiedad de tipo `Double`. Se cambió a `NaN`, que mantiene el comportamiento automático de WPF. La regresión ahora construye las dos ventanas compiladas. [Registro del arranque original](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46098387852/artifacts/15244271551)
- Windows Server 2025 carece de la API de estado agregado del Centro de seguridad. Si la biblioteca o la función faltan, Guardian indica que el sensor no está disponible y continúa el arranque. La prueba respeta el estado del antivirus y las políticas de la máquina. [API de Microsoft y sistemas compatibles](https://learn.microsoft.com/windows/win32/api/wscapi/nf-wscapi-wscgetsecurityproviderhealth)
- Los controles de la pestaña seleccionada quedaban fuera del árbol de accesibilidad. Las dos plantillas de pestañas ahora nombran el presentador como `PART_SelectedContentHost`, el nombre que WPF usa para exponer el contenido a UI Automation. Se conserva la plantilla visual y se comprueba el nombre en la prueba de ventana.

- La captura de Aplicaciones vigiladas mostró texto oscuro sobre filas y encabezados expandibles del tema oscuro. Las celdas y los paneles expandibles adoptan el color de texto del tema activo, conservando tamaños, fondos y comportamiento.

Los artefactos de cada ejecución identifican el commit y el SHA-256 de la distribución que se abrió. Los perfiles de interacción y estabilidad se ejecutan en máquinas independientes. El perfil de estabilidad mantiene el panel abierto y la monitorización activa durante al menos 900 segundos. Usa el tiempo de CPU del proceso entre muestras, normalizado por el número de procesadores lógicos. La evidencia de Windows Server deja pendiente la aceptación visual y de sensores específicos de Windows 11.


## Auditoría sobre c467fa8

- El escritorio Windows Server 2025 expuso 1024 × 768 a 96 DPI. La prueba consulta las resoluciones disponibles, cambia solo los modos aceptados durante la sesión y restaura el modo original. La fluidez manual, DPI superiores, Narrador y el comportamiento de los materiales en Windows 11 siguen en la lista de aceptación.
- La ruta de ejecutable aparecía cortada sin indicación en las tablas estrechas. El texto largo ahora muestra puntos suspensivos y su valor completo se puede consultar con la ayuda emergente. La ventana WPF extiende el marco DWM y conserva el fondo temático si falla la API. Se publican comparaciones con capturas del binario anterior.
- A 1024 × 768, la evidencia del historial ocupaba apenas el ancho de su encabezado. Se añadió un mínimo de 160 unidades que se puede recorrer horizontalmente y rótulos «Desde» y «Hasta» para el intervalo de fechas.
- El instalador registraba el URI, pero Windows añadía una barra final al pasarlo al ejecutable. La aplicación ahora admite esa forma para las dos rutas fijas y sigue rechazando rutas adicionales y consultas. Se añadió una regresión.
- Los informes distinguen activación del protocolo, bandeja y el clic en una notificación nativa del centro de Windows. La prueba de aislamiento, el informe de seguridad y la matriz de 34 requisitos acompañan a las pruebas de ejecución por commit.

La [ejecución de aislamiento](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173930633/artifacts/15274249818) documenta la regla activa limitada al ejecutable, dos reaperturas, cierre inesperado y recuperación con SQLite íntegro. La [medición prolongada](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46173444445) prueba el portable c467fa8 por 1 h y por 5 h 45 min. Los resultados de esas duraciones dependen del estado de ese run. GitHub limita el runner hospedado a seis horas por job, incluidas preparación y subida de artefactos. [Límites de GitHub Actions](https://docs.github.com/en/actions/reference/limits)
