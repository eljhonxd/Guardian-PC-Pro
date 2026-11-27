using Guardian.Core;

namespace Guardian.Core.Tests;

public sealed class PresentationAndExportTests
{
    [Theory]
    [InlineData(SensorState.Available, true, "Activo")]
    [InlineData(SensorState.Available, false, "Disponible")]
    [InlineData(SensorState.Partial, true, "Cobertura parcial")]
    [InlineData(SensorState.PermissionDenied, true, "Permisos insuficientes")]
    [InlineData(SensorState.Unavailable, true, "No disponible")]
    [InlineData(SensorState.Error, false, "Error de funcionamiento")]
    public void DiagnosticLabelsFollowTheActualProbe(SensorState state, bool running, string label)
    {
        var probe = new SensorResult<IReadOnlyList<string>>([], state, "Sintético", "Detalle sintético.");
        var diagnostic = new SensorDiagnostic("Fuente", SensorHealth.FromResult(probe, running), "Prueba");
        Assert.Equal(label, diagnostic.Status);
        Assert.Equal(probe.Detail, diagnostic.Health.Detail);
    }

    [Fact]
    public void AppReportPreservesUnmeasuredValuesAndOmitsRawHistoryEvidence()
    {
        var time = DateTimeOffset.UnixEpoch;
        var status = new SensorHealth(DiagnosticState.Disabled, "Fuente desactivada.");
        var alert = new SecurityEvent(time, "Sintético", "sample", "Cambio de integridad · revisar",
            Severity.Review, @"C:\private\customer.txt");
        var report = ApplicationActivityReport.Format("sample.exe", time, [new(time, null, 100, null, null, 0, 3)], [alert],
            "Por nombre", status, status, status, 1, 0);
        Assert.Contains("1970-01-01 00:00:00 Z | — | 100 | — | — | 0 | 3 | —", report);
        Assert.Contains("Actividad por revisar", report);
        Assert.DoesNotContain(@"C:\private", report);
        Assert.Contains("actualizaste", alert.SafeAction);
        Assert.Equal("Detección confirmada por la fuente", AlertExplanation.Classification(Severity.Confirmed));
    }

    [Fact]
    public async Task CancelledExportPreservesPreviousFileAndRemovesTemporaryCopy()
    {
        var root = Directory.CreateTempSubdirectory("guardian-export-");
        try
        {
            string path = Path.Combine(root.FullName, "guardian.txt");
            await File.WriteAllTextAsync(path, "anterior");
            using var cancellation = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AtomicExport.WriteAsync(path, async (stream, token) =>
            {
                await stream.WriteAsync("incompleto"u8.ToArray(), token);
                cancellation.Cancel();
            }, cancellation.Token));

            Assert.Equal("anterior", await File.ReadAllTextAsync(path));
            Assert.Single(root.EnumerateFiles());
            await AtomicExport.WriteAsync(path, (output, token) => output.WriteAsync("completo"u8.ToArray(), token).AsTask(),
                CancellationToken.None);
            Assert.Equal("completo", await File.ReadAllTextAsync(path));
            Assert.Single(root.EnumerateFiles());
        }
        finally { root.Delete(recursive: true); }
    }
}
