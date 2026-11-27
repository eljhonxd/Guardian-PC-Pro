using System.Diagnostics;
using Guardian.Core;
using Guardian.Storage;
using Xunit.Abstractions;

namespace Guardian.Integration.Tests;

public sealed class RetentionWorkloadTests(ITestOutputHelper output)
{
    [Fact]
    public void SyntheticHistoryRetainsRowsAcrossRepeatedSmallBatches()
    {
        var root = Directory.CreateTempSubdirectory("guardian-workload-");
        try
        {
            var store = new LocalStore(Path.Combine(root.FullName, "guardian.db"));
            store.Initialize();
            store.SaveSettings(new GuardianSettings(EventLimit: 12_000));
            var time = DateTimeOffset.UtcNow;
            SecurityEvent Event(int index) => new(time.AddMilliseconds(index), "Sintético", "Sample.exe",
                $"Fila {index}", Severity.Information, new string('x', 256));
            store.Record(Enumerable.Range(0, 10_000).Select(Event).ToArray(), time);
            var elapsed = new double[20];
            for (int batch = 0; batch < elapsed.Length; batch++)
            {
                var records = Enumerable.Range(10_000 + batch * 25, 25).Select(Event).ToArray();
                long start = Stopwatch.GetTimestamp();
                store.Record(records, time);
                elapsed[batch] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(elapsed);
            output.WriteLine("SQLite, 10 000 filas iniciales y 20 lotes de 25. Mediana {0:F3} ms. P95 {1:F3} ms.",
                (elapsed[9] + elapsed[10]) / 2, elapsed[18]);
            Assert.Equal("Fila 10499", Assert.Single(store.Query(new TimelineQuery(Limit: 1))).Title);
            Assert.Equal(10_500, store.Query(new TimelineQuery(Limit: 12_000)).Count);
        }
        finally { root.Delete(recursive: true); }
    }
}
