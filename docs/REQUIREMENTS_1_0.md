# Requisitos para Guardian PC Pro 1.0

Contraste con las 34 secciones del encargo maestro. El estado corresponde a la rama 0.5.0 y diferencia implementación, cobertura técnica y aceptación pendiente.

| Sección | Evidencia o implementación actual | Pendiente antes de 1.0 |
| --- | --- | --- |
| 1. Rol del agente | Solución en GitHub, código modular, informes y pruebas. | Aceptación integral en escritorio. |
| 2. Objetivo principal | Observación local, alertas explicadas, fuentes y límites. | Validar con tareas legítimas de distinta intensidad para estimar falsos avisos. |
| 3. Entorno objetivo | Windows 11 x64, manifiesto DPI, requisitos del instalador. | Resoluciones, DPI, escalas y hardware de referencia. |
| 4. Tecnologías obligatorias | .NET 10, WPF, MVVM, DI, SQLite, Event Log, ETW, xUnit, Inno, YARA y Sysmon opcionales. | Cobertura Sysmon real y revisión periódica de dependencias. |
| 5. Privacidad por diseño | Sin servidor de producto. Diagnóstico exporta estados, cifras y categorías cerradas. | Prueba del binario sin Internet y revisión de metadatos no cifrados. |
| 6. Arquitectura | Módulos y adaptadores separados. Compartición de pruebas sintéticas y modelo de diagnóstico. | Reducir acoplamiento restante del modelo de vista sin perder funciones. |
| 7. Diseño premium | Liquid Glass, Mica/Acrylic, temas, animaciones reducibles y paleta de alto contraste. | Inspección física del contraste, foco, escalado y rendimiento gráfico. |
| 8. Navegación | Secciones principales, asistente y diagnóstico. | Teclado, Narrador, ventanas pequeñas y bandeja. |
| 9. Panel principal | CPU, RAM, red, cobertura, historial y alertas. | Fecha de último análisis antivirus si una fuente disponible la acredita. |
| 10. Monitor de procesos | PID, inicio, imagen, recursos y verificación manual SHA-256 y firma. | Firma por catálogo, identidad de cuenta y análisis desde un antivirus compatible. |
| 11. Conexiones | IP Helper IPv4/IPv6, TCP/UDP, continuidad observada y bytes por PID cuando ETW los atribuye. | Duración exacta TCP, dirección, dominio verificado y cobertura ETW en carga real. |
| 12. Archivos | FSW, autorización por carpeta, Security 4663 y asistente de SACL. | SACL real y permisos estándar. Los sensores tienen alcances distintos. |
| 13. Aplicaciones vigiladas | Umbrales, métricas, árbol parcial, pestañas y resumen local. | Salud histórica por instancia y avisos de conexiones según una referencia configurable. |
| 14. Amenazas | Defender 1116, integridad y YARA inocuo, con clasificación prudente. | Integración de más proveedores y evaluación de reglas. |
| 15. Accesos remotos | Sesiones WTS y eventos de inicio remoto. | RDP real, permisos y otras fuentes autorizadas. |
| 16. Privacidad | Políticas administrativas de cámara/micrófono y enlaces a Configuración. | Detalle por aplicación cuando Windows exponga una fuente fiable. |
| 17. Inicio automático | Run/RunOnce, carpetas, servicios y tareas. | Editor y verificación por entrada, cobertura con cuentas limitadas. |
| 18. Ráfagas compatibles con ransomware | Heurística por cambios en carpeta y confirmación por evidencia para integridad. | Exclusiones, calibración y detección adicional por extensión, siempre con datos inocuos. |
| 19. Firewall | Consulta y bloqueo saliente propio reversible con confirmación. | Validación nativa, cobertura de lectura de reglas y documentación de políticas administradas. |
| 20. Alertas | Bandeja, deduplicación, detalle, revisión y acciones explicadas. | Toasts nativos interactivos y preferencias por categoría. |
| 21. Historial | SQLite/WAL, migración, exportaciones, purgas, cuota lógica, DB de respaldo, tamaño y compactación. | Exportación con fecha final en UI y evaluación de cifrado adicional de metadatos. |
| 22. Optimización | Cola y cachés acotadas, UI diferida, cuotas, apagado coordinado y guion de duraciones. | Medir CPU, RAM, hilos, identificadores, disco, bandeja y fugas en 15 min, 1 h y 8 h. |
| 23. Seguridad de la aplicación | Permisos existentes, integridad en lectura, ETW con reclamación DPAPI y recuperación por identidad. | Recuperación tras cierre forzado interactivo y Authenticode del producto. |
| 24. Antivirus | Estado de seguridad y detecciones Defender. Sin cambios sobre antivirus. | Coexistencia real con Kaspersky y Defender. |
| 25. Bandeja | Menú, pausa/reanudación y salida. | Sesiones largas, cierre inesperado y restauración con Windows 11. |
| 26. Instalador | Inno x64 por usuario, actualización local con verificación SHA-256. Conservación de datos predeterminada. | Actualizar y desinstalar sobre versiones previas en un escritorio. Firma. |
| 27. Codex Cloud | Compilación cruzada y verificación CI Windows Server. | Cubrir los casos que exigen escritorio. |
| 28. CI | Publicación de paquetes, informe y TRX. Descarga de verificación y hashes. | Política de distribución y firma de versiones finales. |
| 29. Pruebas obligatorias | Portables, integraciones SQLite, ETW, YARA, pruebas sintéticas y carga WPF. | Matriz de escritorio, rendimiento y casos documentados de compatibilidad. |
| 30. Fases | Evolución de 0.1 a 0.5, criterios base documentados. | Cerrar evidencias de aceptación estable. |
| 31. Reglas de desarrollo | Solo datos inocuos. Las pruebas en la app tienen vista aislada. | Revisar límites y amenazas si cambian permisos o dependencias. |
| 32. Aceptación | CI prueba funcionalidad seleccionada y publica sin sustituir la prueba interactiva. | Aprobar la [lista de Windows 11](WINDOWS_TESTING.md), incluyendo recuperación y antivirus. |
| 33. Documentación final | README, instrucciones, auditoría, requisitos, diagnóstico, instalación y pruebas. | Registrar resultados nativos de los escenarios pendientes y la firma real. |
| 34. Entrega | EXE, ZIP, hashes, TRX e informes en Actions por commit. | Versión estable sujeta a las pruebas y al canal de distribución. |
