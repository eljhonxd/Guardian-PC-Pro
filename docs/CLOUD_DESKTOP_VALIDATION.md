# Validación gráfica en la nube

El runner hospedado `windows-2025` de GitHub Actions ejecuta el portable en su propia sesión de escritorio. Se comprueban la sesión de entrada, las ventanas de Guardian y su respuesta mediante Microsoft UI Automation. Las capturas PNG son recortes de los píxeles que Windows dibujó en pantalla. Se usan una carpeta temporal, el propio proceso de Guardian y conexiones de bucle local.

## Problemas encontrados durante la ejecución

- El ZIP publicado para el commit `4589c2a` pasó la comprobación SHA-256, pero terminó con una excepción XAML. La altura automática de filas de Diagnóstico estaba escrita como `Auto` para una propiedad de tipo `Double`. Se cambió a `NaN`, que mantiene el comportamiento automático de WPF. La regresión ahora construye las dos ventanas compiladas. [Registro del arranque original](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46098387852/artifacts/15244271551)
- Windows Server 2025 carece de la API de estado agregado del Centro de seguridad. Si la biblioteca o la función faltan, Guardian indica que el sensor no está disponible y continúa el arranque. La prueba respeta el estado del antivirus y las políticas de la máquina. [API de Microsoft y sistemas compatibles](https://learn.microsoft.com/windows/win32/api/wscapi/nf-wscapi-wscgetsecurityproviderhealth)
- Los controles de la pestaña seleccionada quedaban fuera del árbol de accesibilidad. Las dos plantillas de pestañas ahora nombran el presentador como `PART_SelectedContentHost`, el nombre que WPF usa para exponer el contenido a UI Automation. Se conserva la plantilla visual y se comprueba el nombre en la prueba de ventana.

- La captura de Aplicaciones vigiladas mostró texto oscuro sobre filas y encabezados expandibles del tema oscuro. Las celdas y los paneles expandibles adoptan el color de texto del tema activo, conservando tamaños, fondos y comportamiento.

Los artefactos de cada ejecución identifican el commit y el SHA-256 de la distribución que se abrió. Los perfiles de interacción y estabilidad se ejecutan en máquinas independientes. El perfil de estabilidad mantiene el panel abierto y la monitorización activa durante al menos 900 segundos. Usa el tiempo de CPU del proceso entre muestras, normalizado por el número de procesadores lógicos. La evidencia de Windows Server deja pendiente la aceptación visual y de sensores específicos de Windows 11.
