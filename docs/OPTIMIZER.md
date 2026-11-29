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
