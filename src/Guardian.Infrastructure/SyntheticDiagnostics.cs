using System.Net;
using System.Net.Sockets;
using Guardian.Core;
using Guardian.FileMonitor;
using Guardian.Storage;

namespace Guardian.Infrastructure;

public sealed record SyntheticResult(string Test, bool Passed, string Result)
{
    public string Label => Passed ? "Comprobado" : "Sin confirmar";
}

public sealed class SyntheticDiagnostics(IProcessSensor processes, INetworkSensor network)
{
    public async Task<IReadOnlyList<SyntheticResult>> RunAsync(CancellationToken token)
    {
        var parent = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        LocalPathGuard.ValidateExisting(parent);
        var directory = Directory.CreateTempSubdirectory("GuardianPCPro-test-");
        string sample = Path.Combine(directory.FullName, "prueba.txt");
        string db = Path.Combine(directory.FullName, "prueba.db");
        try
        {
            return
            [
                await Probe("Proceso actual", current => Task.FromResult(processes.Read(current).Data
                    .Any(item => item.Pid == Environment.ProcessId && item.StartedUtc.HasValue)), token),
                await Probe("Cambio de archivo sintético", current => TestFolder(directory.FullName, sample, current), token),
                await Probe("TCP de bucle local", TestLoopback, token),
                await Probe("Base SQLite sintética", current =>
                {
                    var store = new LocalStore(db);
                    store.Initialize();
                    return Task.FromResult(store.Inspect(current).Health.State == DiagnosticState.Available);
                }, token)
            ];
        }
        finally
        {
            foreach (string item in new[] { sample, db, db + "-wal", db + "-shm", db + "-journal" }) File.Delete(item);
            directory.Delete();
        }
    }

    private static async Task<SyntheticResult> Probe(string test, Func<CancellationToken, Task<bool>> verify, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            bool passed = await verify(limit.Token);
            return new(test, passed, passed ? "Se observó la señal esperada." : "La fuente no devolvió la señal esperada.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new(test, false, "Tiempo de espera agotado.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception)
        {
            return new(test, false, "El entorno local impidió completar la prueba.");
        }
    }

    private static async Task<bool> TestFolder(string directory, string sample, CancellationToken token)
    {
        using var watcher = new FolderMonitor();
        watcher.Configure([directory]);
        if (watcher.Health.State != DiagnosticState.Active) return false;
        await File.WriteAllTextAsync(sample, "Guardian PC Pro · archivo sintético inocuo", token);
        while (!watcher.Drain().Any(item =>
            Path.GetFileName(item.Evidence).Equals("prueba.txt", StringComparison.OrdinalIgnoreCase)))
        {
            await Task.Delay(30, token);
        }
        return true;
    }

    private async Task<bool> TestLoopback(CancellationToken token)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var local = (IPEndPoint)listener.LocalEndpoint;
        using var client = new TcpClient(AddressFamily.InterNetwork);
        await client.ConnectAsync(IPAddress.Loopback, local.Port, token);
        using var server = await listener.AcceptTcpClientAsync(token);
        using var sending = client.GetStream();
        using var receiving = server.GetStream();
        byte[] expected = "Guardian · bucle local"u8.ToArray();
        var received = new byte[expected.Length];
        await sending.WriteAsync(expected, token);
        await receiving.ReadExactlyAsync(received, token);
        return received.AsSpan().SequenceEqual(expected) && network.Read(token).Data
            .Any(item => item.Pid == Environment.ProcessId && item.LocalEndpoint == local.ToString());
    }
}
