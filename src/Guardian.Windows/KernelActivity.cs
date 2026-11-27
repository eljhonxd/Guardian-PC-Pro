using System.ComponentModel;
using Process = System.Diagnostics.Process;
using System.Security;
using Guardian.Core;
using Microsoft.Diagnostics.Tracing.Session;

namespace Guardian.Windows;

public sealed class KernelActivity(string? recoveryDirectory = null)
{
    private readonly EtwRecovery? recovery = recoveryDirectory is null ? null :
        new EtwRecovery(recoveryDirectory, CurrentSession());
    private volatile SensorHealth recoveryHealth = new(DiagnosticState.Unchecked, "Recuperación propia sin comprobar.");

    public SensorHealth RecoveryHealth => recoveryHealth;

    public async Task RecoverAsync()
    {
        await lifecycle.WaitAsync();
        try
        {
            if (recovery is not null && worker is not { IsCompleted: false })
                recoveryHealth = await Task.Run(recovery.Recover);
        }
        finally { lifecycle.Release(); }
    }

    private readonly ProcessActivityWindow window = new();
    private readonly SemaphoreSlim lifecycle = new(1);
    private CancellationTokenSource? cancellation;
    private Task? worker;
    private TraceEventSession? active;
    private volatile SensorHealth health = new(DiagnosticState.Disabled, "ETW desactivado.");

    public SensorHealth Health => health;
    public string Status => Health.Detail;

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
        health = new(DiagnosticState.Unchecked, "Iniciando la sesión ETW…");
        worker = Task.Factory.StartNew(() => Run(token), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private async Task StopAsync()
    {
        var current = cancellation;
        if (current is null) return;
        try
        {
            await Task.Run(current.Cancel);
            if (worker is { } running) await running;
            if (health.State != DiagnosticState.Error)
                health = new(DiagnosticState.Disabled, "ETW desactivado.");
        }
        finally
        {
            current.Dispose();
            cancellation = null;
            worker = null;
            window.Clear();
        }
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
                health = new(DiagnosticState.Partial,
                    "ETW activo · Windows informa pérdida de eventos. Los recuentos son parciales.");
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or IOException) { }
        return window.Advance(captured, selected, sampleStart);
    }

    private static int CurrentSession()
    {
        using var current = Process.GetCurrentProcess();
        return current.SessionId;
    }

    private void Run(CancellationToken token)
    {
        EtwRecovery.Claim? claim = null;
        try
        {
            if (token.IsCancellationRequested) return;
            Guid identity = Guid.NewGuid();
            string name = $"GuardianPCPro-{identity:N}";
            if (recovery is not null)
            {
                recoveryHealth = recovery.Recover();
                if (recoveryHealth.State != DiagnosticState.Available)
                {
                    health = recoveryHealth;
                    return;
                }
                using var current = Process.GetCurrentProcess();
                claim = new(name, identity, current.Id, current.StartTime.ToUniversalTime().Ticks);
                recovery.Write(claim);
            }
            using var owned = new OwnedKernelSession(name, identity);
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
            health = new(DiagnosticState.Active,
                "ETW activo · disco físico y TCP/UDP durante el intervalo; cobertura dependiente de Windows.");
            source.Process();
            health = token.IsCancellationRequested
                ? new(DiagnosticState.Disabled, "ETW desactivado.")
                : new(DiagnosticState.Error, "La sesión ETW se cerró antes de lo esperado.");
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.ExternalException or UnauthorizedAccessException or
            InvalidOperationException or IOException or InvalidDataException or SecurityException or NotSupportedException or
            System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            string cause = error is Win32Exception win32 ? $"código Windows {win32.NativeErrorCode}" : error.GetType().Name;
            var state = error is UnauthorizedAccessException or SecurityException or Win32Exception { NativeErrorCode: 5 or 1314 }
                ? DiagnosticState.PermissionDenied : DiagnosticState.Error;
            health = new(state, $"ETW no disponible ({cause}). Comprueba los permisos y la disponibilidad del proveedor.");
        }
        finally
        {
            Volatile.Write(ref active, null);
            if (claim is not null) recovery?.Complete(claim);
        }
    }
}
