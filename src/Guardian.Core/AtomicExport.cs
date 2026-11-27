namespace Guardian.Core;

public static class AtomicExport
{
    public static async Task WriteAsync(string path, Func<Stream, CancellationToken, Task> write, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Path.IsPathFullyQualified(path) || Path.GetDirectoryName(path) is not { } directory)
            throw new ArgumentException("Escoge un archivo con ruta absoluta.", nameof(path));

        token.ThrowIfCancellationRequested();
        string temporary = Path.Combine(directory, $".guardian-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous))
            {
                created = true;
                await write(stream, token);
                await stream.FlushAsync(token);
            }

            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }
}
