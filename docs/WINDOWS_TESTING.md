# Pruebas en Windows 11

## Aceptación de Guardian PC Pro 0.6.0

Usa la [guía visual sin conexión](WINDOWS_DESKTOP_GUIDE.html). La validación de escritorio de este candidato sigue pendiente y es independiente del runner Windows Server.

- Compara el inventario visible con Firewall de Windows. Prueba con cuenta estándar y registra diferencias de política.
- Configura una referencia y verifica que las conexiones reconocidas queden fuera de la alerta. Usa solo destinos propios y autorizados. Comprueba cómo se presenta la evidencia y marca como revisado un cambio legítimo. Las observaciones incompletas y la reutilización de PID se ejercitan con datos sintéticos en CI.
- Prueba el cambio de extensiones dentro y fuera de las exclusiones, la fecha final del historial y los dos botones de notificación con Guardian visible, en bandeja y cerrado. Comprueba el caso de notificaciones desactivadas en Windows y la eliminación del protocolo al desinstalar.
- Usa Alt+H y Alt+D. Comprueba el foco, Narrador, alto contraste, temas, Mica, Acrylic y escala del 200 %. Ejecuta también los casos previos de sensores, instalación, coexistencia antivirus y mediciones prolongadas.

## Estado histórico de Codex Cloud · 0.1.0

Debian GNU/Linux 13.7 x86_64, SDK .NET 10.0.404, MSBuild 18.9.15 y runtime objetivo 10.0.15. La integración nativa, la interfaz y el instalador esperan Windows 11.

| Verificación | Resultado |
| --- | --- |
| Restauración NuGet | 14 proyectos restaurados |
| Compilación Release | 0 errores, 0 advertencias |
| Pruebas portables de dominio y sensores | 14 aprobadas |
| Pruebas portables de integración SQLite | 4 aprobadas |
| Auditoría NuGet directa y transitiva | Sin avisos de vulnerabilidad en las fuentes consultadas |
| Distribución autocontenida win-x64 | ZIP de 502 archivos e integridad SHA-256 verificados |
| Pruebas nativas, WPF e instalador | Pendientes en Windows |

## Ejecución

```powershell
./scripts/Test-Windows.ps1
```

La batería nativa valida el proceso actual, memoria, escucha TCP de bucle local IPv4 e IPv6, cancelación, procesos de vida breve y consulta de registros con permisos variables.

1. En Windows 11 x64, inicia con una cuenta estándar. Comprueba teclado, contraste, temas y escalas de 100 %, 150 % y 200 %.
2. Compara procesos y recursos con el Administrador de tareas. Espera dos muestras para CPU y tasa de red.
3. Contrasta los extremos TCP y UDP con `Get-NetTCPConnection` y `Get-NetUDPEndpoint`.
4. Selecciona un ejecutable conocido. Contrasta SHA-256 con `Get-FileHash` y Authenticode con las propiedades de Windows.
5. Crea, edita y renombra archivos sintéticos en una carpeta temporal seleccionada. Verifica evidencias, umbral de ráfaga, retención y pausa.
6. Consulta Defender, eventos remotos y firewall con permisos estándar. Verifica la indicación correspondiente si falta un sensor.
7. Prueba búsquedas, revisión, exportación, eliminación, persistencia y salida por bandeja.
8. Mide CPU y RAM en reposo, panel abierto y segundo plano. Registra duración, perfil y tamaño del historial.
9. Prueba instalación y desinstalación con ambas elecciones de datos y tareas opcionales. Contrasta los hashes.

## Casos de aceptación de la fase 2

1. Prepara un directorio temporal propio con archivos sintéticos. Configura **Auditar sistema de archivos** en las directivas avanzadas de auditoría y una entrada de auditoría de éxito de **Leer datos/Listar carpeta** en la pestaña Auditoría del directorio. Limita la SACL a la cuenta y el directorio de prueba. Las políticas y la lectura del registro Security pueden requerir una cuenta autorizada.
2. Añade el directorio en Guardian, lee un archivo sintético con una aplicación conocida y pulsa **Consultar auditoría**. Comprueba el evento 4663 de Windows, la ruta relativa y la imagen. Comprueba que una lectura fuera del directorio no aparece. Los eventos antiguos o sin identidad conservan solo lo que informa Windows.
3. Abre una sesión RDP de prueba, pulsa **Actualizar sesiones activas** y compara su ID con la herramienta de sesiones de Windows. Desconecta la sesión y repite.
4. Usa un motor YARA oficial cuya suma conozcas. Prueba una regla de coincidencia textual con un archivo temporal inocuo. Comprueba también una regla sin coincidencia, un hash incorrecto y la salida limpia tras cancelar o cerrar.
5. En un equipo de prueba con permisos autorizados, elige una aplicación prescindible. Confirma el bloqueo y verifica una sola regla creada por Guardian. Revierte la regla y comprueba que las demás siguen presentes. Repite sin permisos para validar la degradación.
6. Comprueba las políticas de cámara y micrófono con y sin GPO. Usa los enlaces del sistema para consultar las excepciones por aplicación.
7. Desconecta la red del equipo de prueba y verifica procesos, archivos, historial y arranque del ZIP autocontenido. Comprueba después la coexistencia con Defender y Kaspersky en equipos de prueba que los tengan.
8. Prueba Mica, Acrylic y sólido en los dos temas. Usa alto contraste, escala de 200 %, animaciones reducidas y restauración desde la bandeja. Mide memoria y CPU con la ventana visible y oculta.

[Informe de la fase 2](PHASE_2_VALIDATION.md)

## Casos de aceptación de 0.3.0

1. Activa ETW de forma explícita y selecciona un ejecutable sintético. Contrasta los contadores de TCP/UDP en bucle local y la E/S física con una herramienta de Windows. Registra casos con caché, sin permisos, con carga y con procesos que terminan entre muestras. Verifica pausa, reanudación y cierre.
2. Instala y configura Sysmon en un equipo de pruebas autorizado si quieres comprobar la integración. Habilita el evento 3 solo para la imagen de prueba y contrasta su ProcessGuid y destino con el registro de Sysmon. Repite sin Sysmon para comprobar el estado de cobertura.
3. Usa el asistente con una carpeta temporal propia. En la pestaña Auditoría selecciona **Éxito**, tu cuenta y solo los derechos de lectura, escritura, atributos o eliminación que vas a probar. Limita la herencia a la carpeta de prueba. Autoriza la lectura en Guardian y genera los eventos con texto sintético. Revoca la autorización en Guardian y elimina exactamente la entrada de auditoría de prueba en Propiedades.
4. Registra como referencia un ejecutable sintético en una carpeta temporal. Cámbialo sin ejecutarlo y espera dos comprobaciones. Verifica una alerta de revisión, reinicia Guardian y comprueba que el mismo SHA-256 no genera una alerta duplicada. Sustituye o quita la referencia según corresponda.
5. Revisa la ficha de la aplicación en temas claro y oscuro, con 100 %, 150 % y 200 % de escala, alto contraste y animaciones reducidas. Mide consumo con [el procedimiento reproducible](PERFORMANCE.md).
6. Confirma la purga por fecha en una base sintética y comprueba que la cuota afecta a los registros retenidos. Prueba instalación, salida hacia la bandeja, cierre y desinstalación sobre Windows 11 con Defender y Kaspersky en sus respectivos equipos.

El job de Windows Server ejecuta pruebas sintéticas de bucle local para ETW y de coincidencia/sin coincidencia para YARA. Estos casos de escritorio amplían la cobertura y quedan pendientes hasta ejecutarse allí.

## Casos de aceptación de 0.4.0

1. Prueba con un perfil limpio y con un perfil que tenga configuración 0.3.0. Recorre el asistente, guarda, omite y vuelve a abrirlo. Verifica restauración de preferencias, selección previa, tema y reducción de movimiento.
2. Comprueba los estados de diagnóstico con una cuenta estándar, con los sensores opcionales desactivados y con permisos autorizados. Revisa acceso a Security, Sysmon presente o ausente y aviso de cobertura parcial.
3. Genera eventos sintéticos en una carpeta autorizada y tráfico de bucle local. Revisa escalas, huecos de datos, pestañas, exportación de informe y diferencias entre aviso observado, por revisar y confirmado.
4. Repite diez ciclos de pausa y reanudación y cinco ciclos de minimización y restauración. Durante la pausa confirma que cesan las lecturas. Al minimizar, comprueba que el muestreo continúa en bandeja y que al restaurar se actualiza la vista.
5. Mide CPU, RAM, hilos y recursos antes y después de los ciclos. Pulsa Salir completamente y confirma que Guardian no figure como proceso o sesión ETW del producto. Cierra durante un informe o análisis inocuo y comprueba que el archivo anterior permanece.
6. Instala y desinstala en un perfil de prueba. Comprueba con archivos sintéticos las opciones de conservar/eliminar datos y el rechazo de un directorio redirigido. Repite con Windows sin Internet y con Defender y Kaspersky en sus respectivos entornos.

[Informe de auditoría 0.4.0](PHASE_4_AUDIT.md)

## Aceptación preestable 0.5.0

| Escenario de escritorio | Criterio |
| --- | --- |
| Diagnóstico con cuenta normal | Las fuentes ausentes, sin permisos o sin medir muestran estados distintos. El JSON carece de rutas, IP, nombres y errores libres. |
| Pruebas sintéticas | Verifica señales de proceso, archivo, TCP local y SQLite. Cancela y comprueba que el historial real no añade eventos del asistente. |
| ETW y cierre abrupto en una máquina de prueba | Recupera solo la sesión de Guardian con su identidad protegida. La monitorización y las protecciones de otras aplicaciones siguen disponibles. |
| Alta accesibilidad | Temas claro, oscuro y contraste del sistema. Teclado, lector de pantalla, 100/150/200 %, redimensionado, animaciones y bandeja. |
| Instalación y actualización local | Actualiza desde 0.3 y 0.4 con perfiles sintéticos. Conserva configuraciones, historial y listas. Comprueba ambos hashes, copia previa y restauración con Guardian cerrado. |
| Sesiones prolongadas | Ejecuta el [procedimiento](PERFORMANCE.md) a 15 minutos, 1 hora y 8 horas con escenarios visible, en bandeja y pausa. Conserva cifras reales. |
| Coexistencia y offline | Ejecuta sin red en pruebas separadas con Defender y Kaspersky activos. Comprueba YARA, Sysmon y SACL de prueba con permisos correspondientes. |
| Desinstalación | Verifica conservar y purgar solo datos propios, caso de ruta redirigida y reglas del firewall voluntarias. |

Estos escenarios de escritorio no se declaran aprobados por el runner Windows Server. [Auditoría y requisitos](PHASE_5_AUDIT.md)
