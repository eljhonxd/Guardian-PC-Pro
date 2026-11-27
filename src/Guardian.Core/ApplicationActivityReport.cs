using System.Globalization;
using System.Text;

namespace Guardian.Core;

public sealed record ApplicationPerformance(DateTimeOffset Time, double? Cpu, double? MemoryMiB, long? Read,
    long? Written, long? Sent, long? Received, int? FileEvents = null);

public static class ApplicationActivityReport
{
    public static string Format(string name, DateTimeOffset generatedAt, IReadOnlyList<ApplicationPerformance> samples,
        IReadOnlyList<SecurityEvent> history, string historyScope, SensorHealth etw, SensorHealth audit, SensorHealth sysmon,
        int auditEntries, int sysmonEntries)
    {
        var text = new StringBuilder();
        text.AppendLine("GUARDIAN PC PRO · INFORME LOCAL DE ACTIVIDAD");
        text.AppendLine($"Aplicación seleccionada: {SingleLine(name)}");
        text.AppendLine($"Generado (UTC): {Utc(generatedAt)}");
        text.AppendLine($"Intervalo de las muestras: {(samples.Count == 0 ? "sin muestras de esta sesión" :
            $"{Utc(samples.Min(item => item.Time))} a {Utc(samples.Max(item => item.Time))}")}");
        text.AppendLine();
        text.AppendLine("Fuentes y cobertura al generar el informe");
        text.AppendLine("- CPU/RAM: muestras de procesos visibles de Windows.");
        text.AppendLine($"- Disco y TCP/UDP: ETW. {etw.Detail}");
        text.AppendLine($"- Archivos: Windows Security 4663. {audit.Detail}");
        text.AppendLine($"- Conexiones registradas: Sysmon evento 3. {sysmon.Detail}");
        text.AppendLine($"- Registro 4663 visible para esta imagen: {auditEntries} coincidencias en la sesión o consulta.");
        text.AppendLine($"- Registro Sysmon visible para esta imagen: {sysmonEntries} coincidencias en el búfer de la sesión.");
        text.AppendLine();
        text.AppendLine("Fecha UTC | CPU % | RAM MiB | Disco leído B | Disco escrito B | Enviados B | Recibidos B | Eventos de archivo");
        foreach (var sample in samples.OrderBy(item => item.Time))
            text.AppendLine($"{Utc(sample.Time)} | {Value(sample.Cpu)} | {Value(sample.MemoryMiB)} | {Value(sample.Read)} | " +
                $"{Value(sample.Written)} | {Value(sample.Sent)} | {Value(sample.Received)} | {Value(sample.FileEvents)}");
        if (samples.Count == 0) text.AppendLine("Sin muestras para esta aplicación.");
        text.AppendLine();
        text.AppendLine($"Historial local: {SingleLine(historyScope)}");
        foreach (var entry in history)
            text.AppendLine($"{Utc(entry.ObservedUtc)} | {SingleLine(entry.Source)} | {AlertExplanation.Classification(entry.Severity)} | {SingleLine(entry.Title)}");
        if (history.Count == 0) text.AppendLine("Sin registros disponibles para este resumen.");
        text.AppendLine();
        text.AppendLine("Límites: el guion indica un dato sin medir. Las muestras son parciales y el búfer de sesión es limitado.");
        text.AppendLine("El informe omite rutas, extremos de red y contenido. Una lectura y una conexión cercanas en el tiempo no demuestran transferencia de archivos.");
        return text.ToString();
    }

    private static string Utc(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'Z'", CultureInfo.InvariantCulture);

    private static string Value<T>(T? value) where T : struct, IFormattable =>
        value?.ToString(typeof(T) == typeof(double) ? "0.##" : null, CultureInfo.InvariantCulture) ?? "—";

    private static string SingleLine(string value) => new(value.Where(character => !char.IsControl(character)).ToArray());
}
