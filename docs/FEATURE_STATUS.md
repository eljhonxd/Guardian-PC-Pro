# Estado de funcionalidades · 0.2.0

La tabla indica el código disponible y la validación que queda pendiente. La auditoría inferior recoge el punto de partida 0.1.0 y cubre las 34 secciones del encargo original.

| Área | Alcance en fase 2 | Validación o trabajo pendiente |
| --- | --- | --- |
| Interfaz | Conserva el diseño, temas, controles y animaciones. Añade Mica/Acrylic por DWM y opción sólida. | Apariencia, contraste, alto DPI y resoluciones en Windows 11. |
| Panel y rendimiento | Contadores y gráficas de CPU, RAM y red. Las tablas dejan de reconstruirse con la ventana oculta. | Medir CPU, RAM y estabilidad en el equipo objetivo. |
| Procesos y red | Compara PID e inicio al enlazar instantáneas. Si falta la identidad, se muestra el PID sin nombre asociado. | Medir coste de comprobar la identidad. Faltan duración, dominios, dirección y bytes por PID. |
| Carpetas | FSW para cambios y consulta manual de Security 4663 en carpetas seleccionadas. Usa la imagen y el PID informados por Windows. | Validar SACL real y eventos ReadData/ListDirectory con permisos limitados. |
| Correlación y apps vigiladas | Instancias, hijos observados, extremos en una muestra cercana y lecturas 4663 por ejecutable. | La asociación es temporal. Faltan conexiones a lo largo del tiempo, disco y cambios de integridad. |
| Accesos remotos | WTS enumera sesiones activas RDP. Se conserva el historial de inicio remoto de Windows. | Sesión RDP real y cuentas con cobertura restringida. |
| Detección | Conserva heurísticas y Defender. YARA opcional con motor local, verificación SHA-256, plazo y reglas sin inclusiones ni módulos. | Ejecutar motor oficial con regla y archivo sintéticos en escritorio. ETW y Sysmon siguen pendientes. |
| Firewall | Consulta perfiles y permite crear o revertir una regla propia de bloqueo saliente con confirmación. | Validar con una aplicación de prueba y en política administrada. Falta inventario general. |
| Privacidad | Muestra políticas administrativas predeterminadas de cámara y micrófono, con enlaces a Configuración para el detalle. | Windows no expone aquí un inventario por aplicación. |
| Inicio | Conserva Run/RunOnce y carpetas de inicio. | Servicios, tareas y verificación de cada entrada. |
| Historial | Protección DPAPI de evidencia nueva. FSW omite rutas completas y por defecto también nombres. Consulta 4663 en memoria. | Registros anteriores y metadatos quedan legibles para el mismo perfil. Falta cifrado integral, cuota por bytes y fecha final en UI. |
| Alertas | Mantiene umbrales, revisión, historial y bandeja. | Acciones nativas de toast y reglas de notificaciones avanzadas. |
| Distribución | Workflow con instalación de Inno Setup oficial y SHA-256 fijado, más ZIP, EXE y archivos TRX. | Comprobar resultado de cada ejecución de CI. Firma digital y desinstalación real pendientes. |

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
