using Guardian.Core;
using System.Text.Json;

namespace Guardian.Core.Tests;

public sealed class DiagnosticReportTests
{
    [Fact]
    public void ExportOnlyContainsAllowlistedChecksMetricsAndFaultCounts()
    {
        var faults = new RecentFaults();
        for (int index = 0; index < 35; index++)
            faults.Record(FaultArea.Operation, new UnauthorizedAccessException(@"C:\Privado\cliente.pdf"));
        Assert.Equal(32, faults.Snapshot().Count);

        var report = DiagnosticReport.Format(new Version(0, 5, 0),
            [new("Procesos", new(DiagnosticState.Active, "192.0.2.12"), @"C:\Cuenta"),
                new("Usuario privado", new(DiagnosticState.Available, "contenido"), "No exportar")],
            new(null, 900, 1000, 10, 2, 5, 10000, 200), faults.Snapshot());
        using var json = JsonDocument.Parse(report);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("Mediciones").GetProperty("CpuPercent").ValueKind);
        var error = Assert.Single(json.RootElement.GetProperty("ErroresRecientes").EnumerateArray());
        Assert.Equal(32, error.GetProperty("Cantidad").GetInt32());
        Assert.DoesNotContain("cliente", report);
        Assert.DoesNotContain("192.0.2", report);
        Assert.DoesNotContain("Usuario privado", report);
        Assert.DoesNotContain("contenido", report);
    }
}
