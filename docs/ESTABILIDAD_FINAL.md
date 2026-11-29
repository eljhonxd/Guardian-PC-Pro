# Estabilidad de Guardian PC Pro

La investigación parte de `guardian-validacion-integral` en `1fc2418`. El código de esa referencia corresponde a `de18212`. En la auditoría anterior, la mediana de identificadores del proceso pasó de 659 a 880 entre los primeros y últimos seis registros de la fase de pausa. El total por proceso incluye varias clases de objetos de Windows. Para atribuir el aumento se necesitan muestras por tipo y pruebas durante la misma carga. [Medición original](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46275892250/artifacts/15318332035)

## Conductos de procesos secundarios

El adaptador de YARA obtenía los lectores de la salida estándar y de errores del proceso secundario y terminaba el análisis sin cerrarlos explícitamente. En un proceso Linux aislado con .NET 10 y un ejecutable sintético que se limita a salir con éxito, 32 consultas consecutivas elevaron los descriptores de conducto de 12 a 76. Se contó cada enlace de tipo `pipe` en `/proc/self/fd` después de una consulta de calentamiento. Al repetir el mismo ensayo con cierre explícito se midieron 10 antes y 10 después. La prueba de regresión identifica los dos conductos concretos de cada invocación y comprueba que ambos desaparecen al regresar al llamador. El inventario CIM de Optimizer utilizaba el mismo patrón para la salida de PowerShell y ahora también cierra su lector. La medición de 32 consultas corresponde a YARA.

El estudio de la pausa requiere evidencia propia. YARA funciona bajo demanda y el inventario de hardware se consulta al solicitarlo. Una fuga en esos dos caminos de ejecución no establece por sí sola el origen de los 221 identificadores observados.

## Recursos revisados

| Recurso | Propietario y ciclo de vida revisado |
| --- | --- |
| Objetos Process y lectores de salida | Los sensores liberan las listas de procesos y los identificadores de acceso limitado. Se corrigieron los lectores de YARA y del inventario CIM. El motor age dispone sus conductos y su objeto Process después de cada operación. |
| Archivos y SQLite | LocalStore desactiva la agrupación de conexiones, cierra cada conexión, comando y lector y libera una conexión que falla al abrir. El informe distingue la familia de archivos de SQLite, los conductos con nombre y otros archivos o dispositivos. |
| ETW, PDH y WMI/CIM | KernelActivity coordina el inicio y la parada y espera al trabajador de la sesión propia. Optimizer usa un identificador seguro para la consulta PDH y lo libera tras salir de su vista. Las consultas de hardware usan un proceso local con plazo. |
| Temporizadores, tareas, eventos y cancelación | La pausa cancela el bucle, espera su finalización y detiene los observadores de carpetas y registros. El bloqueo de Vault retira el evento del temporizador de inactividad. El cierre de la ventana desuscribe eventos estáticos y espera a los módulos. |
| Interfaz, GDI y USER | Al recibir dos avisos de visibilidad equivalentes, la vista ya evita aplicar por segunda vez la misma instantánea. Los cambios de sección y la restauración siguen actualizando los datos. Los ensayos miden GDI y USER de forma independiente. |
| Motor criptográfico y memoria | Las claves temporales se borran al terminar sus operaciones. La salida del motor se verifica antes de publicar una copia y se supervisa el proceso hijo durante las transferencias. La memoria administrada y el sistema operativo limitan las garantías ante acceso privilegiado. |

## Recuperación y privacidad

Vault importa copias y conserva los originales. Al exportar, registra con DPAPI del usuario la ubicación de preparación y aplica una ACL privada antes de escribir contenido descifrado. Ante una interrupción, la copia puede quedar parcial y recuperable. La pestaña **Recuperación** permite al propietario revisar esa ubicación. Cleaner excluye las bóvedas y sus respaldos. La restauración verifica el respaldo y crea una bóveda nueva. Las pruebas usan archivos sintéticos y contrastan SHA-256. La pérdida de ambas credenciales, una cuenta comprometida y la sustitución por un respaldo antiguo válido siguen siendo riesgos del modelo. [Procedimiento de recuperación](VAULT.md)

## Cómo interpretar las mediciones

La matriz Windows registra fecha UTC, segundos desde el inicio, RAM residente, memoria privada, CPU normalizada por los procesadores lógicos, hilos, identificadores, GDI, USER, E/S acumulada, tamaño SQLite y recuento puntual de procesos secundarios. Un hijo corto puede nacer y terminar entre muestras. El ensayo de transferencias añade muestreo rápido de Guardian y sus motores con el parentesco comprobado. La E/S del proceso puede incluir conductos y caché.

La distribución de referencia y el candidato se ejecutan en máquinas distintas con el mismo protocolo. La matriz cubre visibilidad, minimización, pausa, reanudación, Optimizer, Vault bloqueado, importaciones, navegación y ciclos de pausa. Otros dos trabajos repiten durante una hora el protocolo que incluía la exportación interrumpida. Para abrir los contadores por tipo se utiliza Handle de Sysinternals con firma Microsoft comprobada. Los CSV de tipos contienen recuentos y categorías, sin nombres de documentos ni rutas. Los contadores del sistema y las enumeraciones por tipo se toman en instantes distintos.

Una VM separada intenta obtener las pilas de apertura durante la pausa con el perfil Handle de Windows Performance Recorder. La traza temporal queda fuera de los artefactos. El lector filtra el PID y exporta únicamente cantidades y grupos de módulos. Los identificadores que ya estaban abiertos antes de empezar la traza, las pilas sin símbolos y los eventos perdidos limitan la atribución.

El trabajo más largo reserva tiempo para cerrar Guardian y subir los resultados dentro del límite de seis horas de GitHub Actions. El CSV muestra la duración efectiva. Los ensayos se realizan en Windows Server 2025 interactivo. La aceptación en Windows 11 físico, con sus controladores y programas de seguridad habituales, requiere una ejecución aparte.
