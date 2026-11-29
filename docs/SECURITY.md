# Seguridad

La aplicación usa los permisos del usuario actual y se instala por usuario. Windows puede restringir campos de procesos y registros. Guardian indica la cobertura parcial o la falta de acceso.

Una alerta heurística muestra «requiere revisión». La categoría confirmada se reserva para detecciones publicadas por fuentes reconocidas, como Microsoft Defender. La comprobación de un ejecutable usa SHA-256 y Authenticode con la confianza local. La revocación en línea queda fuera de esta comprobación.

Los artefactos iniciales carecen de firma propia. Compara su SHA-256 con un valor obtenido por un canal fiable.

Reporta problemas a los mantenedores por un canal privado. Incluye la versión y pasos con datos sintéticos. [Modelo de amenazas](THREAT_MODEL.md)

## Revisión de la fase 2

Los sensores utilizan IP Helper, procesos, WTS, Event Log, WSC, registro local y DWM. En la revisión del código de producción, la muestra de red consulta metadatos del sistema. Los clientes HTTP se limitan a la automatización de compilación. Guardian carece de telemetría, carga de archivos y recopilación de credenciales. La aplicación no solicita elevación ni cambia Defender o Kaspersky. El bloqueo del firewall exige confirmación y permisos ya disponibles. La comprobación de compatibilidad efectiva con ambos antivirus en Windows sigue pendiente.

Guardian agrega o revierte únicamente su regla saliente identificada y comprueba sus atributos antes de tocar una existente. La regla queda en Windows hasta que se revierta y también puede retirarse desde el Firewall de Windows. Una política administrada puede impedir el cambio o su efecto. El historial registra la acción confirmada cuando SQLite está disponible.

YARA ejecuta un binario local externo autorizado por el usuario. El hash vincula el ejecutable a una referencia confiable aportada; la carpeta y las bibliotecas dependen también de esa procedencia. La salida de YARA se presenta como evidencia para revisión. No se ejecuta el archivo analizado.

La retención elimina filas de historial. El desinstalador elimina la base local solo al confirmar la opción correspondiente. Los sensores no borran archivos personales. La compatibilidad sin conexión se deriva de la revisión y de las pruebas portables sin restauración. Falta la prueba con el escritorio Windows desconectado.

## Revisión de la fase 3

Guardian inicia ETW solo al habilitarlo y vigilar una aplicación. Usa StartTraceW, TraceSetInformation y una sesión nominada propia consumida con TraceEvent. Las clases habilitadas son hilos, disco físico y TCP/IP. No se habilitan trazas de contenido, pilas ni eventos de línea de comandos. El filtro final conserva contadores de instancias seleccionadas que coinciden al avanzar la muestra. Las trazas quedan en memoria. En un cierre normal se detiene la sesión por su propio identificador. Una terminación forzada puede requerir que una persona autorizada compruebe y cierre la sesión visible con nombre GuardianPCPro o reinicie el equipo.

La auditoría en directo se autoriza por carpeta y puede revocarse. Guardian no cambia la SACL, la política de Windows ni la configuración de Sysmon. El proceso registra metadatos de eventos solo en memoria para esas vistas. El historial durable puede omitir nombres de aplicaciones y mantiene DPAPI para evidencia nueva. La cuota cubre el tamaño lógico aproximado de los eventos retenidos. Los archivos SQLite pueden reutilizar espacio ya asignado.

La integridad registra SHA-256 con consentimiento para ejecutables locales de la lista. Se repite la observación antes de alertar. La base y los archivos del mismo perfil siguen a alcance de programas con ese usuario. No se desactivan productos de seguridad ni se requieren excepciones de antivirus.

## Revisión 0.4.0

Las exportaciones usan un archivo temporal local y lo reemplazan al finalizar. Los informes por aplicación omiten rutas, extremos de red y texto de evidencia. El asistente guarda preferencias y ámbitos en SQLite y usa los permisos de la cuenta. El desinstalador conserva la base de datos si detecta una redirección al purgar. [Auditoría 0.4.0](PHASE_4_AUDIT.md)

## Revisión 0.5.0

Consulta la recuperación ETW, privacidad de informes y riesgos residuales en la [auditoría preestable](PHASE_5_AUDIT.md).

## Revisión 0.6.0

La referencia usa metadatos de IP Helper. La nueva consulta de reglas es de solo lectura. Las alertas de red y archivos se clasifican para revisión. La notificación contiene texto fijo, desactiva la duplicación entre dispositivos y solo abre Historial o Diagnóstico mediante el protocolo local de la instalación. La tubería limita el acceso al usuario actual, tiene espera acotada y acepta únicamente los dos identificadores de navegación. El ejecutable portable no registra el protocolo.

Las nuevas preferencias sensibles usan DPAPI por usuario en el binario de Windows. Fechas, nombres de eventos, rutas de ámbito y de ejecutable, y otros campos de consulta mantienen su formato. Las copias y exportaciones quedan bajo control de quien las crea. Guardian opera localmente con los permisos vigentes. [Evaluación de metadatos y límites](PHASE_6_AUDIT.md)

## Guardian Optimizer

El módulo no pide elevación. Limita las acciones a la ventana elegible de la sesión actual, los temporales identificados del directorio propio y valores concretos de inicio del usuario. Verifica la identidad de archivos mediante manejadores y conserva la versión actual si la restauración encuentra un nombre en uso. El historial local protegido registra preparaciones y resultados. Las llamadas a Windows y el alcance de los sensores están en la [guía de Optimizer](OPTIMIZER.md).

### Límites de limpieza y cierre en la fase 2

Las categorías de limpieza administradas por Windows ofrecen una vista previa local de metadatos. El botón de revisión se limita a abrir un URI fijo de Configuración tras confirmar. La selección y cualquier borrado de esas categorías tienen lugar en Windows. Se mantienen la comprobación de identidad, el confinamiento al directorio propio y el historial protegido para los temporales de Guardian. Los perfiles guardan sus listas únicamente en memoria y solicitan un cierre normal a la ventana de la sesión actual. La carga de trabajo elegida queda fuera del plan. NVML solo se consulta cuando el controlador del fabricante expone la biblioteca en System32 y se emplean funciones de lectura. [Detalle de cobertura](OPTIMIZER.md)

## Guardian Vault

Cada bóveda tiene una identidad age X25519 independiente. La contraseña y la recuperación opcional usan envoltorios scrypt separados. La publicación de copias exige autenticidad y coincidencia de SHA-256. Los archivos originales se conservan. El informe de diseño cubre las rutas, el almacenamiento temporal, los permisos, las credenciales y el alcance de verificación. [Auditoría criptográfica y recuperación](VAULT.md)
