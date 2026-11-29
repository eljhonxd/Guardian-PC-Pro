# Guardian PC Pro · Validación integral

Base de revisión: `b52c0db`. Los ensayos en la nube usan Windows Server 2025 y datos sintéticos. La aceptación para Windows 11 físico sigue en curso. Este documento recoge una revisión de ingeniería y los resultados observados.

## Exportación y recuperación

La exportación verifica previamente todos los archivos de la selección hasta el EOF de age y compara sus SHA-256 con el índice. Antes de escribir contenido descifrado, Guardian deja una referencia local con DPAPI y crea la carpeta de preparación con permisos restringidos al usuario actual. Se publica por renombrado a una carpeta nueva tras la segunda verificación y el vaciado de los archivos. El destino requiere un sistema de archivos que permita comprobar una ACL privada. La carpeta publicada conserva la ACL restringida.

Al interrumpirse o cancelarse una exportación después de crear la carpeta de preparación, la opción **Vault → Recuperación → Revisar ubicaciones** muestra su ruta. Guardian conserva esa carpeta para revisión. Guardian retira la referencia únicamente cuando Windows confirma el renombrado final. Si el destino se desconecta, conserva la referencia para su revisión. La consulta inspecciona hasta 200 referencias. Los destinos anteriores a esta función requieren revisión manual. Los archivos descifrados se mantienen en disco en esta fase y sus ACL no protegen frente a procesos que controlen la misma cuenta, administradores autorizados o acceso directo al volumen sin cifrado. El registro local protege las rutas con DPAPI de usuario. Los nombres de entrada temporales y las bóvedas quedan excluidos de Optimizer. Las herramientas de limpieza de Windows conservan su propio ámbito.

## Revisión criptográfica

- Se mantiene age v1, cada bóveda con una identidad X25519 y una identidad envuelta con scrypt con log N = 18. La clave aleatoria de recuperación opcional envuelve por separado la misma identidad. El motor recibe los datos mediante conductos anónimos. Los procesos hijo terminan al finalizar cada operación. Los búferes de metadatos se leen con límite explícito, se evitan los realojamientos del búfer y se limpia la memoria administrada que controla Guardian. Persisten posibles copias en el proceso hijo, en texto recuperado, en archivos de paginación, volcados de Windows y copias que haga el usuario.
- El motor consume cada flujo hasta el final y el índice conserva hashes SHA-256. Se verifican catálogos incompletos, datos truncados y sustituciones incompatibles. La criptografía de destinatario autentica la integridad del flujo. La posesión de la clave pública permite producir objetos age para ese destinatario. La autenticación de autor y la protección contra la sustitución integral por una versión anterior quedan fuera del formato actual.
- En Linux, se verificó la interoperabilidad entre el motor actualizado de Guardian y la CLI oficial age 1.3.2 en ambas direcciones, con X25519 y con scrypt. Las cuatro salidas de 3 600 000 bytes sintéticos coincidieron con el SHA-256 de la entrada `a57b471242c4d44612c00f1275ca9ee4079babcaada30a7be3cb718bbafc736e`. [Herramienta oficial age](https://github.com/FiloSottile/age/tree/v1.3.2)
- El cambio de contraseña reemplaza un envoltorio y preserva la identidad y la segunda clave. Un bloqueo exclusivo por bóveda evita que dos importaciones o rotaciones publiquen al mismo tiempo. Al terminar el proceso, Windows libera el manejador del bloqueo. Los respaldos anteriores conservan su propia contraseña y se restauran como bóveda separada. Las copias de prototipos anteriores al catálogo autenticado requieren su versión original para exportar sus datos. Se requieren revisión criptográfica independiente, revisión de riesgo de procesos con permisos locales y pruebas de corte eléctrico antes de un uso estable.

## Windows Hello y pruebas de escritorio

`UserConsentVerifier` permite solicitar consentimiento de Windows Hello y verificar el resultado. Para una ventana WPF la interop oficial recibe su HWND. Esa verificación no devuelve una clave para abrir age. `KeyCredentialManager` crea o abre una credencial de Windows y expone principalmente firma y clave pública. Integrar Hello de forma que la clave material quede ligada a esa autenticación exige comprobar soporte en Win32, protección local respaldada por hardware, ciclo de vida de credenciales y recuperación multiplataforma. Queda como opción a prototipar y revisar de manera independiente. [Windows Hello](https://learn.microsoft.com/windows/apps/develop/security/windows-hello) · [Interop para consentimiento](https://learn.microsoft.com/windows/win32/api/userconsentverifierinterop/)

El código responde a minimización, bloqueo y cierre de sesión. La VM confirmó que los nombres desaparecían después de minimizar y restaurar la ventana, y que la bóveda se bloqueaba tras un minuto de inactividad con ese umbral. El bloqueo y cierre de sesión de Windows requieren un escritorio de prueba provisionado con desbloqueo autorizado.

## Dependencias y distribución

La compilación publica un inventario CycloneDX 1.6 del objetivo win-x64 con dependencias NuGet resueltas, datos del binario Go, versiones del SDK y runtime, licencias de terceros que declaran los proveedores y huellas SHA-256. La consulta de NuGet se ejecuta con dependencias transitivas. Go usa la base oficial y verifica el binario distribuido. Los registros conservan cualquier error de acceso. Una consulta fallida carece de valor para concluir ausencia de vulnerabilidades. [Base de Go](https://go.dev/doc/security/vuln/database) · [Auditoría de NuGet](https://learn.microsoft.com/nuget/concepts/auditing-packages)

El primer análisis del binario informó tres avisos por versión de `golang.org/x/crypto` 0.55.0: `GO-2026-5932`, `GO-2026-6354` y `GO-2026-6355`. Los avisos se referían a OpenPGP y SSH. Esos paquetes quedaron fuera de las dependencias compiladas del motor. Se actualizó `x/crypto` a 0.59.0 y `x/sys` a 0.50.0. La repetición de `govulncheck` v1.10.0 en GitHub Actions consultó correctamente `https://vuln.go.dev`, registró una base fechada el 24 de noviembre de 2026 y no emitió hallazgos para el código fuente ni el binario. NuGet no informó avisos para los 14 proyectos consultados. El binario incluía Go 1.27.4, age 1.3.2 y hpke 0.4.0. El SBOM identificó a Guardian y 27 componentes declarados, y registró SDK .NET 10.0.404, runtime .NET Core 10.0.15 y runtime Windows Desktop 10.0.15. Microsoft identifica 10.0.15 como revisión de seguridad de la serie .NET 10 al momento de la consulta. [Informe inicial](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46270871484/artifacts/15314306634) · [.NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

El runner comprobó los SHA-512 contra los registros de NuGet y ejecutó la verificación de firmas de los 16 paquetes del objetivo publicado, incluidos los dos paquetes de runtime. El verificador devolvió código 0 y el registro quedó sin advertencias. El informe conserva hashes y licencias declaradas, junto con los resultados de Go y NuGet. [SBOM, firmas y análisis de dependencias](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206611/artifacts/15316443378)

## Pruebas automatizadas de la aplicación

En GitHub Actions pasaron 113 pruebas .NET para Windows (66 de núcleo, 16 de integración y 31 nativas), 82 en Linux y las pruebas Go del motor. Las regresiones de Vault incluyeron la cancelación de una exportación, el rechazo de una segunda escritura, la restauración de un respaldo con su contraseña original tras una rotación y la detección de manipulación del catálogo. El análisis de archivos excluyó las carpetas protegidas. Cleaner rechazó las operaciones de preparación, traslado, restauración y eliminación con rutas a una bóveda y un respaldo, y el SHA-256 de sus envoltorios no cambió. El proceso de compilación descargó los artefactos publicados por ID, verificó los dos SHA-256 y ejecutó la actualización, instalación y desinstalación en la VM. [TRX de Windows](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206611/artifacts/15316238793) · [Compilación y pruebas](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206611) · [Instalador, portable y hashes](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206611/artifacts/15317046195)

El paquete de entrega corresponde al commit `de18212`. El manifiesto contiene las siguientes huellas SHA-256. El instalador y la aplicación se distribuyen sin firma Authenticode de Guardian. [Descarga verificada](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206611/artifacts/15317046195)

| Archivo | SHA-256 |
| --- | --- |
| `GuardianPCPro-Setup-x64.exe` | `2dd14f9df76131078b5a3af04bd50aa56d6c0fa5e11fb03aa5fdeb9dc49458b7` |
| `GuardianPCPro-Portable-x64.zip` | `62023fd620e58e1357cf5bb8d2d7991292d908cc7ccff39fdf51d8fb57537424` |

## Comprobaciones por módulo en el escritorio de prueba

En la ejecución del commit `de18212` pasaron 55 de 56 comprobaciones gráficas, incluidas las 53 anteriores. Vault se bloqueó al minimizar y aceptó el arrastre OLE desde una ventana de prueba WinForms. Guardian cifró el archivo y conservó el SHA-256 del original. Al arrastrar desde Explorer en esa misma VM, Guardian no recibió el archivo. Ambos procesos tenían el mismo nivel de integridad. La importación mediante ruta completa también pasó. [Capturas reales y resultados gráficos](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206602/artifacts/15316187918)

| Módulo | Casos que pasaron en Windows Server 2025 |
| --- | --- |
| Security | Carga WPF, navegación, filtros, conexiones de bucle local, ETW, YARA con un patrón inofensivo, firewall reversible, consentimiento de carpetas, historial, SQLite y conmutación de temas. |
| Optimizer | Análisis, comparación de duplicados, cancelación del selector, inventario, cierre normal de una app sintética y ajustes de inicio reversibles. |
| Cleaner | Vista previa de temporales, cancelación del consentimiento y retiro y restauración del archivo temporal sintético elegido. Windows conserva el control de la limpieza administrada por el sistema. |
| Gaming e IA | Activación de los dos perfiles, selección de aplicaciones prescindibles y confirmación del cierre de una app de prueba con el perfil Gaming. Quedan pendientes los ensayos con videojuegos, sistemas antitrampas y ComfyUI reales. |
| Hardware | Lectura de los sensores que expone la VM e indicación de su disponibilidad. Queda pendiente verificar los sensores de los componentes físicos de destino. |
| Vault | Copiado cifrado, conservación del SHA-256 original, bloqueo al minimizar, vistas de respaldo y recuperación y reapertura tras terminar el proceso durante una importación. |

La inspección de la pantalla de recuperación detectó que la tabla recortaba rutas largas. Se habilitó el ajuste de texto y de altura de fila. La primera corrección (`05c1064`) produjo una excepción XAML al arrancar porque `DataGrid.RowHeight` esperaba un número. Tras usar su valor numérico para altura automática, se verificaron el arranque, la carga de la página y el cierre normal. En la prueba gráfica de la distribución la ventana principal apareció en 2,17 segundos y el registro de errores de la aplicación quedó vacío. [Registro del fallo](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46276845460) · [Repetición en el escritorio](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206602/artifacts/15316187918)

## Recuperación y rendimiento medidos

La distribución `de18212` pasó las ocho comprobaciones del perfil de estabilidad en Windows Server 2025, con cuatro procesadores lógicos y pantalla de 1024 × 768. Respondió en las 91 muestras de 15 minutos y cerró con código 0. Durante una exportación de 384 MiB se observaron 3 080 192 bytes descifrados antes de terminar el proceso. Guardian reabrió, conservó la carpeta privada sin publicar la exportación y mostró su ruta completa en dos líneas. La captura y el registro de errores vacío se verificaron en el artefacto. [Recuperación, captura y mediciones del paquete](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206602/artifacts/15317520227)

| Archivo sintético | Importación | Exportación | SHA-256 del original y de la copia |
| --- | ---: | ---: | --- |
| 4 MiB | 0,728 s | 1,025 s | Coincide |
| 128 MiB | 2,035 s | 1,819 s | Coincide |
| 384 MiB | 4,594 s | 4,392 s | Coincide |

Durante estas transferencias se muestrearon Guardian y los procesos del motor criptográfico con parentesco comprobado. Los máximos simultáneos fueron de 277,06 MiB de RAM, 193,70 MiB de memoria privada y 36 hilos. Se observaron 13,31 segundos de CPU de Guardian y 1,97 del motor entre las muestras. Los contadores de E/S por proceso incluyen canales, caché y otras operaciones. El CSV conserva sus valores brutos. Las mediciones de transferencia incluyen el tiempo de interacción de la prueba. [Datos por proceso y por transferencia](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206602/artifacts/15317520227)

### Sesión de una hora

La revisión anterior `1d5b76b` respondió en las 361 muestras de 3 600 segundos, incluidas las fases visible, minimizada y en pausa. Pasaron las ocho comprobaciones del perfil de estabilidad, el cierre normal y la recuperación. El registro de errores quedó vacío. Esta ejecución precede a la corrección de la referencia a destinos desconectados y al ajuste visual de filas presente en el paquete de entrega. [Gráfico, CSV, capturas y resultados de la hora](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46275892250/artifacts/15318332035)

| Estado | RAM media / pico (MiB) | Memoria privada media / pico (MiB) | CPU media del equipo |
| --- | ---: | ---: | ---: |
| Visible y activo | 78,37 / 201,90 | 83,32 / 92,07 | 0,279 % |
| Minimizado y activo | 38,93 / 68,16 | 82,89 / 84,69 | 0,120 % |
| Visible en pausa | 26,62 / 92,85 | 84,83 / 87,60 | 0,010 % |

El tamaño de SQLite permaneció en 69 632 bytes. La mediana de memoria privada al principio y al final de la pausa fue de 85,21 y 85,12 MiB, respectivamente. En los mismos bloques de seis muestras, la mediana de identificadores abiertos de Windows subió de 659 a 880. El ensayo final de 15 minutos también mostró un aumento durante la pausa (de 674 a 713,5). El muestreo del total de identificadores no identifica su tipo ni propietario dentro del proceso. Queda pendiente aislar la causa, medir la liberación al reanudar y comprobar si el crecimiento continúa en sesiones más largas. [Sesión de una hora](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46275892250/artifacts/15318332035) · [Repetición de 15 minutos](https://github.com/eljhonxd/Guardian-PC-Pro/actions/runs/46277206602/artifacts/15317520227)

## Riesgos residuales y aceptación

| Prioridad | Riesgo o comprobación pendiente | Alcance actual |
| --- | --- | --- |
| Alta | Copias descifradas después de una interrupción o compartidas después de exportar | Guardian restringe la ACL y registra la ubicación. Una cuenta comprometida y el acceso al volumen quedan fuera de esa protección. |
| Alta | Pérdida de ambas credenciales o sustitución completa por una copia antigua válida | Se conserva el respaldo con sus credenciales originales. No existe prueba de frescura externa. |
| Alta | Auditoría criptográfica independiente y recuperación ante corte eléctrico | La revisión interna y la interrupción controlada cubren un proceso concreto. No acreditan todas las condiciones de seguridad. |
| Media | Crecimiento de identificadores durante la pausa | Se reprodujo en dos sesiones. Quedan pendientes la identificación del tipo de recurso y una medición prolongada después de reanudar. |
| Media | Windows Hello, bloqueo de la sesión y cierre de sesión de Windows | Los eventos están conectados. Requieren Windows 11 y una sesión de prueba con desbloqueo autorizado. |
| Media | Arrastre desde el Explorador | El arrastre automatizado en la VM no entregó el archivo. La importación por ruta y selector está disponible. |
| Media | Limpieza de unidades distintas y versiones preliminares del formato | Las pruebas cubren el comportamiento de Guardian y volúmenes Windows con ACL. La herramienta de Windows y las copias de prototipos requieren comprobaciones aparte. |
