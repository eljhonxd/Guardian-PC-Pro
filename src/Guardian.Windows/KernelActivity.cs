using System.ComponentModel;
using System.Security;
using Guardian.Core;

using Microsoft.Diagnostics.Tracing.Session;

namespace Guardian.Windows;

public sealed class KernelActivity
{
    private readonly ProcessActivityWindow window = new();
    private readonly SemaphoreSlim lifecycle = new(1);
    private CancellationTokenSource? cancellation;
    private Task? worker;
    private TraceEventSession? active;
    private volatile string status = "ETW desactivado.";

    public string Status => status;

    public async Task SetEnabledAsync(bool enabled)
    {
        await lifecycle.WaitAsync();
        try
        {
            if (enabled) Start();
            else await StopAsync();
        }
        finally { lifecycle.Release(); }
    }

    private void Start()
    {
        if (worker is { IsCompleted: false }) return;
        cancellation?.Dispose();
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        status = "Iniciando la sesión ETW…";
        worker = Task.Factory.StartNew(() => Run(token), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private async Task StopAsync()
    {
        var current = cancellation;
        if (current is null) return;
        await Task.Run(current.Cancel);
        if (worker is { } running) await running;
        current.Dispose();
        cancellation = null;
        worker = null;
        window.Clear();
        status = "ETW desactivado.";
    }

    public IReadOnlyDictionary<ProcessIdentity, ProcessActivityWindow.Pending> Take() => window.Take();

    public IReadOnlyDictionary<ProcessIdentity, ActivityBytes> Advance(
        IReadOnlyDictionary<ProcessIdentity, ProcessActivityWindow.Pending> captured,
        IReadOnlyList<ProcessIdentity> selected, DateTimeOffset sampleStart)
    {
        var current = Volatile.Read(ref active);
        try
        {
            if (current is not null && current.EventsLost != 0)
                status = "ETW activo · Windows informa pérdida de eventos. Los recuentos son parciales.";
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or IOException) { }
        return window.Advance(captured, selected, sampleStart);
    }

    private void Run(CancellationToken token)
    {
        try
        {
            if (token.IsCancellationRequested) return;
            string name = $"GuardianPCPro-{Guid.NewGuid():N}";
            using var owned = new OwnedKernelSession(name);
            using var session = new TraceEventSession(name, TraceEventSessionOptions.Attach) { StopOnDispose = false };
            var source = session.Source;
            var kernel = source.Kernel;
            kernel.DiskIORead += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.DiskRead, e.TransferSize);
            kernel.DiskIOWrite += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.DiskWrite, e.TransferSize);
            kernel.TcpIpSend += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkSend, e.size);
            kernel.TcpIpRecv += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkReceive, e.size);
            kernel.TcpIpSendIPV6 += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkSend, e.size);
            kernel.TcpIpRecvIPV6 += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkReceive, e.size);
            kernel.UdpIpSend += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkSend, e.size);
            kernel.UdpIpRecv += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkReceive, e.size);
            kernel.UdpIpSendIPV6 += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkSend, e.size);
            kernel.UdpIpRecvIPV6 += e => window.Observe(e.ProcessID, e.TimeStamp.ToUniversalTime(), ActivityKind.NetworkReceive, e.size);
            using var stop = token.Register(() =>
            {
                try { owned.Dispose(); }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
                {
                    source.StopProcessing();
                }
            });
            if (token.IsCancellationRequested) return;
            Volatile.Write(ref active, session);
            status = "ETW activo · disco físico y TCP/UDP durante el intervalo; cobertura dependiente de Windows.";
            source.Process();
            status = "La sesión ETW se cerró.";
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.ExternalException or UnauthorizedAccessException or
            InvalidOperationException or IOException or SecurityException or NotSupportedException)
        {
            string cause = error is Win32Exception win32 ? $"código Windows {win32.NativeErrorCode}" : error.GetType().Name;
            status = $"ETW no disponible ({cause}). Comprueba los permisos y la disponibilidad del proveedor.";
        }
        finally { Volatile.Write(ref active, null); }
    }
}
