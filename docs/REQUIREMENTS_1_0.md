# Requisitos para Guardian PC Pro 1.0

Contraste con las 34 secciones del encargo maestro. El estado describe la rama de auditoría de 0.6.0 y la cobertura comprobada en el runner. La aceptación para 1.0 requiere evidencias de Windows 11. [Resultados y artefactos](CLOUD_AUDIT_RESULTS.md) · [Método de validación](CLOUD_DESKTOP_VALIDATION.md)

| Sección | Estado | Evidencia o implementación actual | Pendiente antes de 1.0 |
| --- | --- | --- | --- |
| 1. Rol del agente | Implementado y probado | Solución en GitHub, código modular, informes y pruebas. | Aceptación integral en escritorio. |
| 2. Objetivo principal | Implementado parcialmente | Observación local, alertas explicadas, fuentes y límites. | Validar con tareas legítimas de distinta intensidad para estimar falsos avisos. |
| 3. Entorno objetivo | No compatible con el entorno actual | Windows 11 x64, manifiesto DPI, requisitos del instalador. | Resoluciones, DPI, escalas y hardware de referencia. |
| 4. Tecnologías obligatorias | Implementado y probado | .NET 10, WPF, MVVM, DI, SQLite, Event Log, ETW, xUnit, Inno, YARA y Sysmon opcionales. | Cobertura Sysmon real y revisión periódica de dependencias. |
| 5. Privacidad por diseño | Implementado parcialmente | Sin servidor de producto. Diagnóstico por lista cerrada y DPAPI por usuario para referencias y exclusiones. El portable de referencia arrancó y reabrió con su tráfico saliente bloqueado. | Verificar el paquete candidato en Windows 11 sin Internet. Evaluar la protección de los metadatos legibles. |
| 6. Arquitectura | Implementado parcialmente | Módulos y adaptadores separados. La sesión de monitorización compone y minimiza avisos de archivos. | Seguir dividiendo responsabilidades del modelo de vista y medir liberación de recursos. |
| 7. Diseño premium | Implementado parcialmente | Liquid Glass, Mica/Acrylic, temas, animaciones reducibles y paleta de alto contraste. | Inspección física del contraste, foco, escalado y rendimiento gráfico. |
| 8. Navegación | Implementado y probado | Secciones principales, asistente y diagnóstico. Alt+H y Alt+D seleccionan y enfocan sus secciones. | Teclado, Narrador, ventanas pequeñas y bandeja. |
| 9. Panel principal | Implementado parcialmente | CPU, RAM, red, cobertura, historial y alertas. | Fecha de último análisis antivirus si una fuente disponible la acredita. |
| 10. Monitor de procesos | Implementado parcialmente | PID, inicio, imagen, recursos y verificación manual SHA-256 y firma. | Firma por catálogo, identidad de cuenta y análisis desde un antivirus compatible. |
| 11. Conexiones | Implementado parcialmente | IP Helper IPv4/IPv6, TCP/UDP, continuidad observada y bytes por PID cuando ETW los atribuye. | Duración exacta TCP, dirección, dominio verificado y cobertura ETW en carga real. |
| 12. Archivos | Implementado parcialmente | FSW, autorización por carpeta, Security 4663 y asistente de SACL. | SACL real y permisos estándar. Los sensores tienen alcances distintos. |
| 13. Aplicaciones vigiladas | Implementado parcialmente | Umbrales, métricas, árbol parcial, pestañas, resumen y referencias TCP optativas por ejecutable. | Salud histórica por instancia y calibración de referencias con aplicaciones reales. |
| 14. Amenazas | Implementado parcialmente | Defender 1116, integridad y YARA inocuo, con clasificación prudente. | Integración de más proveedores y evaluación de reglas. |
| 15. Accesos remotos | Implementado parcialmente | Sesiones WTS y eventos de inicio remoto. | RDP real, permisos y otras fuentes autorizadas. |
| 16. Privacidad | Implementado parcialmente | Políticas administrativas de cámara/micrófono y enlaces a Configuración. | Detalle por aplicación cuando Windows exponga una fuente fiable. |
| 17. Inicio automático | Implementado parcialmente | Run/RunOnce, carpetas, servicios y tareas. | Editor y verificación por entrada, cobertura con cuentas limitadas. |
| 18. Ráfagas compatibles con ransomware | Implementado parcialmente | Heurística acotada por rutas y cambios de extensión. Exclusiones por subcarpeta o extensión. | Calibración independiente con archivos sintéticos y copias legítimas. |
| 19. Firewall | Implementado parcialmente | Consulta de perfiles y reglas visibles con INetFwPolicy2 y bloqueo saliente propio reversible con confirmación. | Validar lectura con cuenta estándar y políticas administradas en un escritorio. |
| 20. Alertas | Implementado parcialmente | Avisos genéricos, deduplicación, bandeja y dos acciones nativas tras instalación. | Interacción con el centro de notificaciones y preferencias por categoría. |
| 21. Historial | Implementado y probado | SQLite/WAL, migración a esquema 6, filtros por fechas, exportaciones, purgas, cuota, respaldo y compactación. | Evaluar protección de toda la base, WAL y copias. Los campos indexados mantienen su formato. |
| 22. Optimización | Implementado parcialmente | Cola y cachés acotadas, UI diferida y apagado coordinado. Mediciones de 15 minutos en el candidato y de 1 hora y 5 horas 45 minutos en el paquete de referencia. | Medir el candidato durante ocho horas en Windows 11 con actividad real y perfilar posibles fugas. |
| 23. Seguridad de la aplicación | Implementado parcialmente | Permisos existentes, integridad en lectura, ETW con reclamación DPAPI y recuperación por identidad. El portable de referencia reabrió tras un cierre forzado y SQLite pasó la comprobación de integridad. | Confirmar la recuperación con el candidato y completar la firma Authenticode. |
| 24. Antivirus | No compatible con el entorno actual | Estado de seguridad y detecciones Defender. Sin cambios sobre antivirus. | Coexistencia real con Kaspersky y Defender. |
| 25. Bandeja | Implementado parcialmente | Menú, pausa/reanudación y salida. | Sesiones largas, cierre inesperado y restauración con Windows 11. |
| 26. Instalador | Implementado parcialmente | Inno x64 por usuario, actualización local con verificación SHA-256, migración de 0.5 a 0.6 y desinstalación con conservación o eliminación confirmada verificadas en el runner. | Validar otros orígenes de actualización y firma en Windows 11. |
| 27. Codex Cloud | Implementado y probado | Compilación cruzada y verificación CI Windows Server. | Cubrir los casos que exigen escritorio. |
| 28. CI | Implementado y probado | Publicación de EXE, ZIP, informe y TRX. Descarga de comprobación y hashes por ejecución. | Política de distribución y firma de versiones finales. |
| 29. Pruebas obligatorias | Implementado parcialmente | 88 pruebas Windows, 66 portables en Linux y 37 casos de interfaz WPF. Se verificaron SQLite, firewall, ETW, YARA, la alerta de un lote sintético y la activación por protocolo. | Verificar el clic en avisos nativos y completar la matriz de escritorio, compatibilidad y rendimiento. |
| 30. Fases | Implementado y probado | Evolución de 0.1 a 0.6 y criterios de salida documentados. | Cerrar evidencias de aceptación estable. |
| 31. Reglas de desarrollo | Implementado y probado | Solo datos inocuos. Las pruebas en la app tienen vista aislada. | Revisar límites y amenazas si cambian permisos o dependencias. |
| 32. Aceptación | Implementado sin validación suficiente | CI prueba funcionalidad seleccionada y publica sin sustituir la prueba interactiva. | Aprobar la [lista de Windows 11](WINDOWS_TESTING.md), incluyendo recuperación y antivirus. |
| 33. Documentación final | Implementado y probado | README, auditoría, requisitos, diagnóstico, instalación, pruebas y guía visual sin conexión. | Registrar resultados nativos de los escenarios pendientes y la firma real. |
| 34. Entrega | Implementado y probado | EXE, ZIP, hashes, TRX e informes en Actions por commit. | Versión estable sujeta a las pruebas y al canal de distribución. |
