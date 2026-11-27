# Medición reproducible

En Rendimiento, Guardian presenta consumo propio desde el proceso actual. La CPU necesita dos muestras. Se muestran memoria residente, memoria privada, identificadores y número de hilos. La aplicación mantiene el muestreo al ir a la bandeja y evita refrescar las tablas ocultas. Las listas de aplicaciones tienen un tamaño limitado, la ficha se publica cuando está desplegada y los eventos en directo se descartan al exceder su búfer.

En un Windows 11 de prueba, inicia la misma compilación con el perfil Equilibrado y deja que se estabilice un minuto. Usa el PID visible en el Administrador de tareas. Repite con la ventana visible y en bandeja, con las mismas fuentes y frecuencia:

```powershell
./scripts/Measure-Guardian.ps1 -ProcessId 1234 -Seconds 180 -Interval 2 -Scenario visible-equilibrado |
    Export-Csv .\visible.csv -NoTypeInformation
./scripts/Measure-Guardian.ps1 -ProcessId 1234 -Seconds 180 -Interval 2 -Scenario bandeja-equilibrado |
    Export-Csv .\bandeja.csv -NoTypeInformation
```

Repite con ETW habilitado y luego con archivos sintéticos en un directorio autorizado. Guarda versión de Windows, CPU, RAM, perfil, número de procesos vigilados, volumen de eventos y estado de los sensores. Compara medianas y percentiles 95. Para investigar retención de memoria compara memoria privada, hilos e identificadores antes y después de diez ciclos de pausa/reanudación y cinco cambios de carpeta. Usa el mismo tiempo de espera en cada ciclo. Los valores del runner o de otros equipos no sustituyen estas mediciones.

## Carga SQLite portable de 0.4.0

```sh
dotnet test tests/Guardian.Integration.Tests -c Release --filter FullyQualifiedName~RetentionWorkloadTests --logger 'console;verbosity=detailed'
```

La prueba usa una base temporal, 10 000 registros iniciales y 20 lotes de 25. Registra mediana y percentil 95 medidos y comprueba el número de filas y el aviso más reciente. Los resultados dependen del equipo y del disco. Usa el script anterior para comparar pausas, bandeja y restauración en un escritorio real.

## Sesiones de 15 minutos, 1 hora y 8 horas

Usa Windows 11 x64, un perfil de prueba y una compilación concreta. Registra el perfil de Guardian y si ETW, Sysmon y la auditoría están activos. Deja estabilizar la aplicación. Identifica su PID y repite cada duración en cada escenario autorizado.

```powershell
./scripts/Measure-Guardian.ps1 -ProcessId 1234 -Duration 15m -Interval 5 -Scenario visible |
    Export-Csv .\guardian-visible-15m.csv -NoTypeInformation
./scripts/Measure-Guardian.ps1 -ProcessId 1234 -Duration 1h -Interval 15 -Scenario bandeja |
    Export-Csv .\guardian-bandeja-1h.csv -NoTypeInformation
./scripts/Measure-Guardian.ps1 -ProcessId 1234 -Duration 8h -Interval 30 -Scenario bandeja |
    Export-Csv .\guardian-bandeja-8h.csv -NoTypeInformation
```

Los CSV incluyen CPU, conjunto de trabajo, memoria privada, identificadores, hilos y tamaño físico de SQLite, WAL y SHM. Anota pausas, reanudaciones y restauraciones de bandeja. Para comparar, repite con el mismo intervalo, actividad sintética y sensores. Estas duraciones siguen pendientes de ejecución en un escritorio Windows 11.
