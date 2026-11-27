using Guardian.FileMonitor;

namespace Guardian.Core.Tests;

public sealed class FolderMonitorTests
{
    [Fact]
    public async Task SelectedFolderReportsActualInnocuousChange()
    {
        var folder = Directory.CreateTempSubdirectory("guardian-watch-");
        try
        {
            using var monitor = new FolderMonitor();
            Assert.Equal("Carpetas activas: 1.", monitor.Configure([folder.FullName]));
            string file = Path.Combine(folder.FullName, "observacion.txt");
            await File.WriteAllTextAsync(file, "archivo sintético");

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (true)
            {
                var events = monitor.Drain();
                if (events.Any(item => item.Evidence == file && item.Title is "Creación" or "Modificación"))
                {
                    Assert.All(events, item => Assert.Empty(item.Application));
                    break;
                }
                await Task.Delay(25, timeout.Token);
            }
            monitor.Stop();
            await File.WriteAllTextAsync(file, "monitor detenido");
            Assert.Empty(monitor.Drain());
        }
        finally { folder.Delete(recursive: true); }
    }
}
