namespace Guardian.Core;

public sealed record OptimizerSample(DateTimeOffset Time, double? Cpu, ulong? RamTotal, ulong? RamAvailable,
    ulong? Committed, ulong? CommitLimit, ulong? SystemCache, ulong? PageFileUsed, ulong? PageFileCapacity,
    double? PageReads, double? PageWrites, double? DiskRead, double? DiskWrite, double? DiskLatencyMs,
    double? DiskActive, double? Network, double? Gpu, ulong? DedicatedGpuMemory, TimeSpan Uptime)
{
    public ulong? VramCapacity { get; init; }
    public double? MaximumVramFraction { get; init; }
    public IReadOnlyList<OptimizerDisk> Disks { get; init; } = [];
    public double? RamPercent => RamTotal is > 0 && RamAvailable <= RamTotal
        ? 100d * (RamTotal.Value - RamAvailable!.Value) / RamTotal.Value : null;
}

public sealed record OptimizerDrive(string Name, string Kind, long Total, long Free);
public sealed record OptimizationFinding(string Evidence, string Action);
public sealed record OptimizerDisk(string Name, double? Active, double? LatencyMs);
public sealed record OptimizerTemperature(string Device, string Source, double Celsius, double ReviewThreshold);
public sealed record OptimizerProcessLoad(string Name, int Pid, double? SustainedCpu, long? PrivateBytes,
    double? GrowthMiB, bool HasWindow);

public static class OptimizationDiagnosis
{
    public static IReadOnlyList<OptimizationFinding> Analyze(IReadOnlyList<OptimizerSample> readings,
        IReadOnlyList<OptimizerDrive> drives, IReadOnlyList<OptimizerProcessLoad>? processes = null,
        IReadOnlyList<OptimizerTemperature>? temperatures = null)
    {
        List<OptimizationFinding> findings = [];
        var samples = readings.TakeLast(3).ToArray();
        bool Sustained(Func<OptimizerSample, bool> test) => samples.Length == 3 &&
            samples.Zip(samples.Skip(1)).All(pair =>
                (pair.Second.Time - pair.First.Time).TotalSeconds is >= 1 and <= 12) && samples.All(test);

        if (Sustained(s => s.Cpu >= 90))
            findings.Add(new("CPU ≥ 90 % en tres muestras consecutivas.", "Consulta los procesos con mayor CPU antes de cerrar aplicaciones."));
        bool pressure = Sustained(s => s.RamPercent >= 90 && s.CommitLimit > 0 &&
            (double?)s.Committed / s.CommitLimit >= 0.85);
        if (pressure)
            findings.Add(new("La RAM disponible y el margen de memoria comprometida son bajos de forma sostenida.",
                "Guarda tu trabajo. Revisa la memoria privada de las aplicaciones que puedas cerrar."));
        if (Sustained(s => s.PageReads >= 50))
            findings.Add(new("Se completaron al menos 50 lecturas de paginación por segundo en tres muestras.",
                pressure ? "La coincidencia con presión de RAM justifica revisar qué aplicaciones usan más memoria."
                : "Las lecturas pueden incluir archivos asignados en memoria. Revisa la RAM disponible antes de atribuirlas a falta de memoria."));

        var disks = samples.LastOrDefault()?.Disks ?? [];
        foreach (string name in disks.Select(d => d.Name).Take(12))
            DescribeDisk($"Disco físico {name}", s =>
                s.Disks.FirstOrDefault(d => d.Name == name));
        if (disks.Count == 0)
            DescribeDisk("Discos (total)", s => new("", s.DiskActive, s.DiskLatencyMs));

        if (Sustained(s => s.Gpu >= 95))
            findings.Add(new("El motor gráfico de mayor actividad alcanzó ≥ 95 % en tres muestras.",
                "Revisa la carga del juego o de la generación. Un motor saturado no identifica por sí solo la aplicación que lo usa."));
        if (Sustained(s => s.MaximumVramFraction >= 0.95))
            findings.Add(new("La VRAM dedicada informada se mantuvo cerca de su capacidad (≥ 95 %).",
                "Revisa texturas, resolución o tamaño del lote. La asignación alta es un indicio de margen reducido."));

        foreach (var t in (temperatures ?? []).Where(t => t.Celsius >= t.ReviewThreshold && t.Celsius < 150))
            findings.Add(new($"{t.Device} informó {t.Celsius:N0} °C ({t.Source}).",
                "Comprueba la ventilación y vuelve a medir. Esta muestra no acredita reducción de frecuencia."));

        foreach (var p in (processes ?? []).Where(p => p.SustainedCpu >= 15).OrderByDescending(p => p.SustainedCpu).Take(3))
            findings.Add(new($"{p.Name} (PID {p.Pid}) mantuvo {p.SustainedCpu:N1} % de la CPU del equipo." +
                (p.HasWindow ? "" : " Windows no mostró una ventana principal."),
                "Revisa si está realizando una tarea necesaria antes de cerrarla o cambiar su inicio."));
        foreach (var p in (processes ?? []).Where(p => p.GrowthMiB > 0).OrderByDescending(p => p.GrowthMiB).Take(3))
            findings.Add(new($"{p.Name} (PID {p.Pid}) aumentó {p.GrowthMiB:N0} MiB de memoria privada durante la observación.",
                "Mide de nuevo al terminar la tarea. El crecimiento también puede ser normal durante el trabajo."));
        if (pressure)
            foreach (var p in (processes ?? []).Where(p => p.PrivateBytes is >= 256 * 1024 * 1024)
                .OrderByDescending(p => p.PrivateBytes).Take(3))
                findings.Add(new($"{p.Name} (PID {p.Pid}) usa {p.PrivateBytes / (1024d * 1024):N0} MiB de memoria privada.",
                    "Si puedes prescindir de esta aplicación, guarda tu trabajo y solicita su cierre normal."));

        foreach (var drive in drives.Where(d => d.Total > 0 && d.Free >= 0 && (double)d.Free / d.Total < 0.1))
            findings.Add(new($"La unidad {drive.Name} tiene menos del 10 % de espacio disponible.",
                "Analiza una carpeta propia o revisa las categorías de limpieza en Configuración de Windows."));
        return findings;

        void DescribeDisk(string label, Func<OptimizerSample, OptimizerDisk?> select)
        {
            bool active = Sustained(s => select(s)?.Active >= 90);
            bool slow = Sustained(s => select(s)?.LatencyMs >= 20);
            if (active || slow)
                findings.Add(new($"{label}: " + (active && slow ? "actividad ≥ 90 % y latencia media ≥ 20 ms"
                    : active ? "actividad ≥ 90 %" : "latencia media ≥ 20 ms") + " en tres muestras.",
                    "Revisa qué aplicaciones usan el disco y consulta su salud si el valor persiste."));
        }
    }
}
