namespace Guardian.Core;

public sealed record OptimizerSample(DateTimeOffset Time, double? Cpu, ulong? RamTotal, ulong? RamAvailable,
    ulong? Committed, ulong? CommitLimit, ulong? SystemCache, ulong? PageFileUsed, ulong? PageFileCapacity,
    double? PageReads, double? PageWrites, double? DiskRead, double? DiskWrite, double? DiskLatencyMs,
    double? DiskActive, double? Network, double? Gpu, ulong? DedicatedGpuMemory, TimeSpan Uptime)
{
    public double? RamPercent => RamTotal is > 0 && RamAvailable <= RamTotal
        ? 100d * (RamTotal.Value - RamAvailable!.Value) / RamTotal.Value : null;
}

public sealed record OptimizerDrive(string Name, string Kind, long Total, long Free);
public sealed record OptimizationFinding(string Evidence, string Action);

public static class OptimizationDiagnosis
{
    public static IReadOnlyList<OptimizationFinding> Analyze(IReadOnlyList<OptimizerSample> readings,
        IReadOnlyList<OptimizerDrive> drives)
    {
        List<OptimizationFinding> findings = [];
        var samples = readings.TakeLast(3).ToArray();
        bool Sustained(Func<OptimizerSample, bool> test) => samples.Length == 3 &&
            samples.Zip(samples.Skip(1)).All(pair =>
                (pair.Second.Time - pair.First.Time).TotalSeconds is >= 1 and <= 12) && samples.All(test);

        if (Sustained(s => s.Cpu >= 90))
            findings.Add(new("CPU ≥ 90 % en tres muestras consecutivas.", "Consulta los procesos con mayor CPU antes de cerrar aplicaciones."));
        if (Sustained(s => s.RamPercent >= 90 && s.CommitLimit > 0 && (double?)s.Committed / s.CommitLimit >= 0.85))
            findings.Add(new("La RAM disponible y el margen de memoria comprometida son bajos de forma sostenida.",
                "Guarda tu trabajo. Revisa la memoria privada de las aplicaciones que puedas cerrar."));
        if (Sustained(s => s.PageReads >= 50))
            findings.Add(new("Se completaron al menos 50 lecturas de paginación por segundo en tres muestras.",
                "Revisa la RAM disponible. Las lecturas pueden incluir archivos asignados en memoria."));
        if (Sustained(s => s.DiskActive >= 90 && s.DiskLatencyMs >= 20))
            findings.Add(new("Los discos registraron actividad ≥ 90 % y latencia media ≥ 20 ms en tres muestras.",
                "Revisa qué aplicaciones trabajan con disco y vuelve a medir al terminar sus tareas."));
        foreach (var drive in drives.Where(d => d.Total > 0 && d.Free >= 0 && (double)d.Free / d.Total < 0.1))
            findings.Add(new($"La unidad {drive.Name} tiene menos del 10 % de espacio disponible.",
                "Analiza una carpeta propia o revisa las categorías de limpieza en Configuración de Windows."));
        return findings;
    }
}
