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
