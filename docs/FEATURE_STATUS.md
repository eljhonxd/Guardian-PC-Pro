# Estado de funcionalidades · 0.6.0

La auditoría de ejecución usa Windows Server 2025 en GitHub Actions. La [matriz de requisitos](REQUIREMENTS_1_0.md) clasifica los 34 apartados. El [informe de ejecución y correcciones](CLOUD_AUDIT_RESULTS.md) enlaza los resultados verificados y describe su alcance.


El centro local de diagnóstico, las pruebas sintéticas, el respaldo SQLite y la actualización manual se detallan en la [auditoría 0.5.0](PHASE_5_AUDIT.md) y en los [requisitos pendientes para 1.0](REQUIREMENTS_1_0.md).

El asistente visual ofrece permisos y estado comprobado de los sensores y guarda sus selecciones en una transacción. La vista Diagnóstico separa disponibilidad, actividad, desactivación, permisos insuficientes, cobertura parcial, error y fuentes sin comprobar. Las fichas conservan sus pestañas y añaden gráficos de CPU, RAM, tráfico ETW y eventos 4663. El informe local resume muestras de sesión y avisos por nombre visible.

La 0.6.0 añade referencias TCP voluntarias, exclusiones de cambios masivos, inventario de reglas y acciones en las notificaciones instaladas. La [auditoría de este candidato](PHASE_6_AUDIT.md) explica los límites de cada cambio. Los resultados de compilación y pruebas corresponden al commit de la ejecución de GitHub Actions. La auditoría histórica de 0.1.0 se conserva más abajo.

| Área | Alcance del sensor o función | Límites y verificación pendiente |
| --- | --- | --- |
| Interfaz | Conserva el diseño y las animaciones. Añade pestañas temáticas de procesos, conexiones, archivos, rendimiento e historial por aplicación. | Revisar alto contraste, teclado, DPI y espacios de pantalla en escritorio. |
| ETW | Sesión propia de Windows, optativa, en memoria. Observa transferencia de disco físico y tráfico TCP/UDP en intervalos de procesos vigilados. | Puede requerir permisos, omitir E/S en caché o atribuida al sistema y perder eventos. Faltan mediciones con cargas variadas. |
| IP Helper | Muestra extremos y continuidad observada de TCP por PID más hora de inicio. | Una conexión que termina y se recrea entre muestras puede compartir su tupla. UDP y TCP incompleto carecen de duración. |
| Auditoría de carpetas | Asistente para abrir propiedades, consentimiento por carpeta y revocación en Guardian. 4663 en directo distingue lectura/listado, escritura, atributos y derecho de eliminación. | El usuario autorizado administra SACL y política de Windows. La máscara de eliminación indica acceso. FileSystemWatcher registra cambios de nombre y eliminaciones observadas. |
| Sysmon | Suscripción optativa al evento 3 para imágenes vigiladas, con ProcessGuid y destino según el proveedor. | Sysmon debe estar instalado y configurado para el evento 3. Falta comprobarlo con una instalación real. |
| Correlación | Une secuencias de ventana breve a identidades vigentes por PID, inicio y, para 4663, ruta de imagen. Nunca usa tráfico para inferir transferencia de documentos. | Los eventos sin identidad corroborada conservan los campos de Windows. |
| Integridad | Referencias SHA-256 de ejecutables seleccionados. Dos lecturas coincidentes y registro atómico por cambio. | Solo archivos locales admisibles de hasta 64 MiB; archivos bloqueados se omiten. Cambios legítimos exigen revisión. |
| Inventario | Run/RunOnce, Inicio, servicios y tareas por APIs locales de Windows. | Vista de lectura con cobertura de permisos y límites de enumeración. |
| YARA | Análisis local bajo demanda con hash, plazo y cancelación, sin módulos ni inclusiones. CI usa motor oficial y archivo inocuo. | Motor separado de la aplicación. La procedencia del binario y sus dependencias depende del propietario. |
| Historial | Evidencia DPAPI, cuota lógica de 1–256 MiB, caducidad, purga por fecha y opción de omitir nombres de apps en nuevos registros. | La cuota no fija tamaño físico de SQLite ni de sus copias. Antecedentes y configuración conservan formato. |
| Rendimiento | Panel de CPU, RAM, memoria privada, identificadores e hilos. Script de medición por escenarios. | Comparaciones de rendimiento y fugas prolongadas pendientes en escritorio. |
| Funciones conservadas | WTS, Defender, privacidad de cámara/micrófono, firewall reversible, exportación, bandeja y temas. | Validación nativa interactiva y coexistencia con Kaspersky y Defender pendientes. |
| Nuevas alertas | Referencia por aplicación con dos muestras TCP completas. Exclusiones y cambios de extensión para ráfagas de archivos. | Calibración pendiente en escritorio. Los avisos heurísticos se clasifican para revisión. |
| Firewall y notificaciones | Inventario en consulta y aviso genérico con acciones tras instalar. | Verificar permisos limitados, presentación de Windows y activación fría y en caliente. |
| Distribución | CI genera EXE, ZIP y SHA-256 tras las pruebas. | Firma digital y validación interactiva de instalación/desinstalación. |

[Auditoría de la fase 4](PHASE_4_AUDIT.md) · [Pruebas de la fase 3](PHASE_3_VALIDATION.md)

## Auditoría de la versión 0.1.0 frente a los requisitos originales

| Sección | Resultado de la revisión |
| --- | --- |
| 1. Rol y entrega | Código funcional en el repositorio; aceptación nativa pendiente. |
| 2. Objetivo | Observación local y heurísticas acotadas. El alcance de detección depende de Defender y de fuentes disponibles. |
| 3. Entorno objetivo | Binario x64 y manifiesto DPI. Sin mediciones aún en las resoluciones y el hardware de referencia. |
| 4. Tecnologías | .NET 10, C#, WPF, MVVM, DI, SQLite, Event Log, xUnit y definición Inno. ETW, Sysmon y YARA pendientes en 0.1.0. |
| 5. Privacidad | Sin cliente HTTP de producto. Las rutas FSW completas y extremos consultados requieren controlar exposición y retención. |
| 6. Arquitectura | 11 módulos y 3 proyectos de pruebas. El modelo de vista concentra demasiadas operaciones. |
| 7. Diseño | Temas y animación implementados. Mica/Acrylic, contraste y experiencia de pantalla pequeña pendientes. |
| 8. Navegación | Todas las vistas accesibles. Privacidad deriva a Configuración. |
| 9. Panel | Contadores reales; faltan gráfica de tráfico y fecha de análisis antivirus. |
| 10. Procesos | Metadatos limitados por permisos; caché de hashes por metadatos susceptible a sustitución con misma fecha y tamaño. |
| 11. Conexiones | IPv4/IPv6 TCP/UDP. El enlace mediante PID puede confundir un PID reciclado. |
| 12. Archivos | FSW observa cambios; carece de evidencia de lectura e identidad de proceso. |
| 13. Aplicaciones vigiladas | Selección por ruta y métricas. Picos generan escrituras separadas y falta correlación de archivos. |
| 14. Amenazas | CPU y ráfagas para revisión; Defender 1116 como detección de una fuente. Análisis local integrado pendiente. |
| 15. Acceso remoto | Historial tipo 10; no enumera sesiones activas. |
| 16. Privacidad | Enlaces de cámara y micrófono; falta inventario autorizado por aplicación. |
| 17. Inicio automático | Consulta de carpetas y Run/RunOnce. Faltan servicios y tareas. |
| 18. Ráfagas | Ventana de 60 s por rutas, con límite y espera. Sin exclusiones, auditoría de lecturas ni análisis por extensiones. |
| 19. Firewall | Lectura de perfiles. Falta gestión reversible e inventario de reglas. |
| 20. Alertas | Globos limitados y revisión local. Faltan acciones nativas de toast y reglas detalladas. |
| 21. Historial | SQLite, WAL, poda, exportación y filtros. Las rutas son visibles para cualquier proceso del mismo usuario. |
| 22. Optimización | Virtualización, colas, pausa y cancelación. Se reconstruyen tablas incluso con la ventana oculta y faltan mediciones. |
| 23. Seguridad | Mínimo privilegio y consultas parametrizadas. Proteger los datos de acceso de otros usuarios y validar cierres simultáneos. |
| 24. Antivirus | Salud agregada por Windows y eventos Defender. La compatibilidad efectiva con Kaspersky requiere una prueba nativa. |
| 25. Bandeja | Menú y pausa/reanudación implementados. Requiere validar cierre y recuperación en Windows. |
| 26. Instalador | Definición por usuario y datos opcionales al desinstalar. Pendientes compilación y prueba. |
| 27. Codex Cloud | Linux y compilación cruzada verificados. Falta escritorio Windows. |
| 28. CI | El workflow inicial tolera la ausencia de ISCC y no demuestra la entrega de ambos artefactos. |
| 29. Pruebas | Pruebas portables verificadas en 0.1.0; faltan casos nativos de auditoría, sesiones, UI y reglas. |
| 30. Fases | Alcances de varias fases implementados parcialmente; los criterios nativos siguen abiertos. |
| 31. Reglas | Sin datos de demostración en modo normal. Mantener límites y evidencias explícitos. |
| 32. Aceptación | Compilación y pruebas portables aprobadas. Arranque, uso real y comportamiento visual pendientes. |
| 33. Documentación | Archivos base en español y avisos de dependencias; deben reflejar cada cambio de alcance. |
| 34. Entrega | ZIP y SHA-256 disponibles para la fase inicial. Instalador y ejecución remota aún sin evidencia. |

## Guardian Optimizer

La rama `guardian-optimizer` integra monitorización local, analizador de almacenamiento, limpieza propia reversible, inventarios, perfiles y diagnóstico. La guía distingue los sensores y acciones disponibles de la aceptación pendiente en hardware físico. [Funciones y alcance](OPTIMIZER.md)

La fase 2 añade estimaciones de limpieza para categorías de Windows, señales diferenciadas de lentitud, inventario de hardware y listas de preparación separadas para Gaming e IA. La cobertura del controlador y los ensayos de referencia se detallan en la [guía de Optimizer](OPTIMIZER.md).

## Guardian Vault

Las pruebas confirmaron el cifrado local de copias, la importación y exportación verificadas, el cambio de contraseña, la recuperación opcional y la restauración de un respaldo anterior. Tras interrumpir una exportación con datos descifrados en disco, Guardian mostró la ubicación privada que se conserva para revisión. Pasaron los bloqueos al minimizar y por inactividad. La aceptación en Windows 11 incluye bloqueo y cierre de sesión reales. [Guía de recuperación](VAULT.md) · [Validación integral y riesgos pendientes](VALIDACION_INTEGRAL.md)

## Estabilidad de recursos y arrastre de Vault

Se corrigió el cierre de conductos del adaptador YARA y del inventario CIM. La regresión Linux identifica cada extremo de lectura después de finalizar la operación. El arrastre de Vault ahora negocia una copia de archivos físicos y respeta el estado de bloqueo. Los ensayos de Explorer y del origen WinForms tienen resultados independientes. [Investigación de recursos y recuperación](ESTABILIDAD_FINAL.md)

Las 56 comprobaciones del escritorio Windows Server 2025 pasaron con `df5f542`. Explorer y WinForms entregaron sendas selecciones múltiples con una carpeta y nombres Unicode. En Windows la corrección de YARA eliminó los dos conductos retenidos por análisis en el ensayo de 32 consultas. La investigación del crecimiento durante la pausa tiene mediciones propias. [Resultados y alcance](ESTABILIDAD_FINAL.md)
