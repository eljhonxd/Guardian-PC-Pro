# Guardian PC Pro · Validación integral

Base de revisión: `b52c0db`. Los ensayos en la nube usan Windows Server 2025 y datos sintéticos. La aceptación para Windows 11 físico sigue en curso. Este documento recoge una revisión de ingeniería y los resultados observados.

## Exportación y recuperación

La exportación verifica previamente todos los archivos de la selección hasta el EOF de age y compara sus SHA-256 con el índice. Antes de escribir contenido descifrado, Guardian deja una referencia local con DPAPI y crea la carpeta de preparación con permisos restringidos al usuario actual. Se publica por renombrado a una carpeta nueva tras la segunda verificación y el vaciado de los archivos. El destino requiere un sistema de archivos que permita comprobar una ACL privada. La carpeta publicada conserva la ACL restringida.

Al interrumpirse o cancelarse una exportación después de crear la carpeta de preparación, la opción **Vault → Recuperación → Revisar ubicaciones** muestra su ruta. Guardian conserva esa carpeta para revisión. Los registros pueden señalar un destino desconectado. No se supervisan destinos sin una referencia previa, incluidas exportaciones interrumpidas de versiones anteriores. Los archivos descifrados se mantienen en disco en esta fase y sus ACL no protegen frente a procesos que controlen la misma cuenta, administradores autorizados o acceso directo al volumen sin cifrado. El registro local protege las rutas con DPAPI de usuario. Los nombres de entrada temporales y las bóvedas quedan excluidos de Optimizer. Las herramientas de limpieza de Windows conservan su propio ámbito.

## Revisión criptográfica

- Se mantiene age v1, cada bóveda con una identidad X25519 y una identidad envuelta con scrypt con log N = 18. La clave aleatoria de recuperación opcional envuelve por separado la misma identidad. El motor recibe los datos mediante conductos anónimos. Los procesos hijo terminan al finalizar cada operación. Los búferes de metadatos se leen con límite explícito, se evitan los realojamientos del búfer y se limpia la memoria administrada que controla Guardian. Persisten posibles copias en el proceso hijo, en texto recuperado, en archivos de paginación, volcados de Windows y copias que haga el usuario.
- El motor consume cada flujo hasta el final y el índice conserva hashes SHA-256. Se verifican catálogos incompletos, datos truncados y sustituciones incompatibles. La criptografía de destinatario autentica la integridad del flujo. La posesión de la clave pública permite producir objetos age para ese destinatario. La autenticación de autor y la protección contra la sustitución integral por una versión anterior quedan fuera del formato actual.
- El cambio de contraseña reemplaza un envoltorio y preserva la identidad y la segunda clave. Los respaldos anteriores conservan su propia contraseña y se restauran como bóveda separada. Se requieren revisión criptográfica independiente, revisión de riesgo de procesos con permisos locales y pruebas de corte eléctrico antes de un uso estable.

## Windows Hello y pruebas de escritorio

`UserConsentVerifier` permite solicitar consentimiento de Windows Hello y verificar el resultado. Para una ventana WPF la interop oficial recibe su HWND. Esa verificación no devuelve una clave para abrir age. `KeyCredentialManager` crea o abre una credencial de Windows y expone principalmente firma y clave pública. Integrar Hello de forma que la clave material quede ligada a esa autenticación exige comprobar soporte en Win32, protección local respaldada por hardware, ciclo de vida de credenciales y recuperación multiplataforma. Queda como opción a prototipar y revisar de manera independiente. [Windows Hello](https://learn.microsoft.com/windows/apps/develop/security/windows-hello) · [Interop para consentimiento](https://learn.microsoft.com/windows/win32/api/userconsentverifierinterop/)

El código responde a minimización, bloqueo y cierre de sesión. Un runner sin mecanismo autorizado para desbloquear la sesión puede comprobar la minimización y el bloqueo interno por inactividad. El bloqueo y cierre de sesión de Windows deben verificarse de forma real en un escritorio de prueba provisionado para ello. La comprobación de arrastre requiere una sesión interactiva y un archivo sintético del Explorador.

## Dependencias y distribución

La compilación publica un inventario CycloneDX 1.6 del objetivo win-x64 con dependencias NuGet resueltas, datos del binario Go, versiones del SDK y runtime, licencias de terceros que declaran los proveedores y huellas SHA-256. La consulta de NuGet se ejecuta con dependencias transitivas. Go usa la base oficial y verifica el binario distribuido. Los registros conservan cualquier error de acceso. Una consulta fallida carece de valor para concluir ausencia de vulnerabilidades. [Base de Go](https://go.dev/doc/security/vuln/database) · [Auditoría de NuGet](https://learn.microsoft.com/nuget/concepts/auditing-packages)
