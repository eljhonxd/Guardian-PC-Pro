# Pruebas en Windows 11

## Estado en Codex Cloud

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
