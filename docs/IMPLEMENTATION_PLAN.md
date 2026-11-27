# Plan de implementación

| Fase | Alcance | Criterio de aceptación |
| --- | --- | --- |
| 1 | Solución .NET 10, proyectos, versiones y CI | Restauración y compilación reproducibles. Pruebas portables ejecutables en Linux. |
| 2 | Interfaz WPF, MVVM, temas y navegación | Arranque en Windows 11, temas claro y oscuro, navegación, escalado y cierre comprobados. |
| 3 | Procesos, recursos y conexiones | Datos de Windows comparados con fuentes del sistema. IPv4 e IPv6, cancelación y procesos que desaparecen. |
| 4 | Aplicaciones vigiladas, historial y alertas | Persistencia, retención, búsqueda, eliminación y alertas sustentadas en observaciones. |
| 5 | Carpetas y sesiones remotas | Eventos reales con fuente identificada y degradación controlada al faltar permisos. |
| 6 | Amenazas, privacidad, inicio y firewall | Fuentes documentadas, integraciones opcionales, pruebas de permisos y confirmación de cambios reversibles. |
| 7 | Optimización, cobertura e instalador | Mediciones bajo carga, ejecución de CI Windows y validación de instalación, desinstalación y artefactos. |

Las pruebas unitarias y de integración portable anticipan errores del dominio y almacenamiento. La aceptación de sensores e interfaz exige un equipo Windows 11 x64. Consulta [pruebas en Windows](WINDOWS_TESTING.md) para el procedimiento y [estado de funcionalidades](FEATURE_STATUS.md) para el alcance disponible.
