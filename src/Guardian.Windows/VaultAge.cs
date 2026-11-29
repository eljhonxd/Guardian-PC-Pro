using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;

namespace Guardian.Windows;

internal sealed class VaultAge(string executable)
{
    internal bool Available => File.Exists(executable);

    public Task<byte[]> GenerateAsync(CancellationToken token) =>
        ReadSmallAsync("generate", [], Stream.Null, 128, token);

    public async Task<byte[]> ReadSmallAsync(string mode, byte[] secret, Stream source, int cap, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(checked(cap + 1));
        int size = 0;
        try
        {
            await RunAsync(mode, secret, (stream, ct) => source.CopyToAsync(stream, ct), async (stream, ct) =>
            {
                while (size <= cap)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(size, cap + 1 - size), ct).ConfigureAwait(false);
                    if (read == 0) return;
                    size += read;
                }
                throw new InvalidDataException("El metadato cifrado supera el límite.");
            }, token).ConfigureAwait(false);
            return buffer.AsSpan(0, size).ToArray();
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    public Task TransformAsync(string mode, byte[] secret, Stream input, Stream output, CancellationToken token) =>
        RunAsync(mode, secret, (stream, ct) => input.CopyToAsync(stream, ct),
            (stream, ct) => stream.CopyToAsync(output, ct), token);

    public async Task RunAsync(string mode, byte[] secret, Func<Stream, CancellationToken, Task> produce,
        Func<Stream, CancellationToken, Task> consume, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Available) throw new IOException("El motor local de Guardian Vault no está instalado.");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        };
        start.ArgumentList.Add(mode);
        using var child = Process.Start(start) ?? throw new IOException("No se pudo abrir el motor local.");
        using var onCancel = token.Register(() => Stop(child));
        using var input = child.StandardInput.BaseStream;
        using var output = child.StandardOutput.BaseStream;
        var worker = ProduceAsync();
        try
        {
            await consume(output, token).ConfigureAwait(false);
            await child.WaitForExitAsync(token).ConfigureAwait(false);
            if (child.ExitCode != 0)
            {
                token.ThrowIfCancellationRequested();
                throw new InvalidDataException("La clave no coincide o los datos cifrados están dañados.");
            }
            await worker.ConfigureAwait(false);
        }
        finally
        {
            Stop(child);
            try { await worker.ConfigureAwait(false); }
            catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException) { }
        }

        async Task ProduceAsync()
        {
            try
            {
                if (mode != "generate")
                {
                    byte[] size = new byte[2];
                    BinaryPrimitives.WriteUInt16LittleEndian(size, checked((ushort)secret.Length));
                    await input.WriteAsync(size, token).ConfigureAwait(false);
                    await input.WriteAsync(secret, token).ConfigureAwait(false);
                    await produce(input, token).ConfigureAwait(false);
                }
            }
            finally { await input.DisposeAsync().ConfigureAwait(false); }
        }
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
