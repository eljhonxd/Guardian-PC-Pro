# Guardian Vault

Guardian Vault cifra **copias de elementos propios que elijas**. Opera en el equipo, sin cuenta, red ni telemetría. La aplicación conserva los archivos originales durante la importación.

## Crear, importar y exportar

1. En **Guardian Vault → Crear bóveda**, elige un nombre y escribe dos veces una frase exclusiva de al menos 12 caracteres. El indicador informa la longitud. Una frase larga y poco predecible protege mejor frente a intentos de adivinación.
2. Si activas la clave de recuperación, guárdala de inmediato en un lugar separado de la bóveda y sus respaldos. Se muestra una vez. Perder la contraseña y esa clave significa perder acceso al contenido.
3. Desbloquea en **Mis bóvedas**. En **Importar archivos**, elige archivos, una carpeta propia o arrástralos a la zona de importación. Revisa la selección y pulsa **Importar copias cifradas**.
4. Busca, ordena y selecciona un archivo o una carpeta. **Exportar selección…** pide confirmar que la copia quedará descifrada. Guardian publica una carpeta nueva con un identificador aleatorio después de verificar el SHA-256. Las copias fuera de Vault tienen los permisos de la carpeta de destino.
5. Bloquea la bóveda cuando termines. De forma predeterminada, Guardian la bloquea al abandonar la vista, minimizar o tras cinco minutos de inactividad dentro de Vault. También gestiona los avisos de bloqueo y cierre de Windows. El tiempo y la opción de bloquear al salir se aplican a la sesión actual.

## Respaldos y recuperación

- En **Copias de seguridad**, elige un destino local propio. Guardian verifica el respaldo con la contraseña vigente y verifica los archivos recuperándolos internamente y comparando sus SHA-256. Conserva la carpeta `.guardianvault` completa.
- Para restaurar, elige la carpeta del respaldo e indica su contraseña o clave de recuperación. Guardian verifica el contenido y lo publica como una bóveda adicional. No sustituye ninguna existente.
- Si olvidaste la contraseña de una bóveda existente, selecciónala en **Mis bóvedas**, entra en **Recuperación** y escribe la clave de 64 caracteres que guardaste. Después puedes cambiar la contraseña en **Configuración**.
- Cambiar la contraseña vuelve a proteger la misma identidad de cifrado. Los respaldos anteriores conservan sus credenciales originales. Ante una clave comprometida, crea una bóveda con identidad nueva y decide cómo trasladar las copias.
- La desinstalación conserva las bóvedas locales bajo `%LOCALAPPDATA%\GuardianPCPro\Vaults`. Guarda un respaldo verificado antes de mover el perfil o el equipo.

## Formato y revisión criptográfica

Los contenedores de datos son archivos **age v1** estándar, escritos por `filippo.io/age` v1.3.2. Cada bóveda genera una identidad X25519 única. La contraseña protege esa identidad con el destinatario scrypt de age, con **log N = 18**. La clave opcional de recuperación contiene 256 bits aleatorios. Protege una segunda copia de la identidad mediante el mismo formato. Cada objeto de contenido, nombre o índice emplea el cifrado autenticado ChaCha20-Poly1305 de age y una clave de archivo generada por la biblioteca. Se consideró AES-256-GCM. Se eligió age por su formato interoperable, cifrado autenticado por bloques y biblioteca mantenida. El motor no implementa primitivas criptográficas. [Especificación de age v1](https://age-encryption.org/v1) · [Biblioteca age](https://pkg.go.dev/filippo.io/age@v1.3.2)

La carpeta usa identificadores aleatorios. `name.age` guarda el nombre UTF-8, `password.age` guarda la identidad protegida por la contraseña y `recovery.age` es opcional. `catalog.age` autentica los identificadores de los lotes publicados y detecta si falta uno. Cada lote confirmado contiene un `index.age` con nombres relativos, tamaños y SHA-256 junto a los archivos `<id>.age`. Puedes examinar una copia con una implementación de age compatible y la credencial correspondiente. Los objetos age son interoperables. La organización de archivos y el índice JSON son específicos de Guardian.

Las credenciales se entregan al motor hijo por un conducto anónimo, sin argumentos con secretos ni archivos temporales de contraseñas. La aplicación borra los búferes de credenciales que controla. Las bibliotecas, el sistema operativo y las copias intermedias de cadenas pueden retener datos. Las listas desbloqueadas, los volcados, el archivo de paginación y software con acceso a la sesión siguen siendo superficies de riesgo. Windows Hello queda pendiente. Integrarlo requeriría demostrar cómo se vincula una clave persistente al usuario, al dispositivo y a la recuperación. Esta implementación requiere una revisión independiente antes de tratarla como almacenamiento único para datos irremplazables.

## Protección de archivos y límites

- La importación valida rutas locales y rechaza redirecciones, enlaces, archivos del sistema, archivos fuera de línea y nombres especiales. Para operaciones con archivos mantiene manejadores sobre sus directorios en Windows y lee los datos por bloques. Los respaldos y exportaciones verifican autenticidad y contenido antes de publicarse en un nombre nuevo. Los errores y la cancelación conservan el original.
- La unidad de importación se publica completa. Un cierre inesperado puede dejar una carpeta cifrada `.stage-…guardianvault` o un lote sin publicar visible en disco pero fuera del catálogo. Un cierre durante una exportación puede dejar una carpeta `.guardian-decrypted-…` con copias descifradas parciales. Revisa manualmente el destino que seleccionaste. La aplicación no garantiza borrado seguro ni que Windows o aplicaciones externas eliminen sus rastros.
- Las carpetas de bóveda y de respaldo, los archivos `.age` y las carpetas temporales de exportación quedan fuera del analizador de duplicados de Optimizer. El módulo de seguridad de Guardian no registra contenido descifrado. Las herramientas de Windows y otros programas se rigen por sus propios permisos.
- La aplicación comprueba espacio libre de forma conservadora. Windows aún puede denegar una escritura por cuotas, errores del medio o uso simultáneo. Los límites de esta versión son 5 000 entradas y 128 lotes por bóveda, y 32 segmentos por ruta. El número y tamaño aproximado de los archivos cifrados quedan visibles. Reinstalar una copia antigua válida de toda la bóveda puede provocar una reversión de su contenido sin que el cifrado pueda detectarla.
- No se probaron en un equipo físico la suspensión forzada, distintos sistemas de archivos, almacenamiento extraíble, recuperación tras pérdida de alimentación, Windows Hello ni el comportamiento en una sesión de usuario comprometida. Las pruebas de daños y cancelación usan archivos sintéticos.

## Compilación y pruebas

Usa el SDK .NET de `global.json` y Go 1.27.4. `scripts/Test-Windows.ps1` compila y prueba el motor, verifica los módulos Go y ejecuta la solución. `scripts/Publish-Windows.ps1 -Installer` incluye el motor y las licencias recopiladas en la distribución. El instalador y el portable incluyen el motor. La aplicación no descarga componentes en tiempo de ejecución.
