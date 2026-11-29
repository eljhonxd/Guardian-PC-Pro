using System.Text.Json;
using Microsoft.Diagnostics.Symbols;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

if (args.Length != 3 || !int.TryParse(args[1], out int pid) || pid <= 0)
    throw new ArgumentException("Se requieren la traza local, el PID observado y el destino JSON.");

string etlx = Path.ChangeExtension(args[0], ".etlx");
try
{
    TraceLog.CreateFromEventTraceLogFile(args[0], etlx);
    using var trace = new TraceLog(etlx);
    // Resolve only the Microsoft runtime native image. The hosted VM uses Microsoft's public symbols.
    using var symbols = new SymbolReader(TextWriter.Null,
        $"srv*{Path.Combine(Path.GetTempPath(), "guardian-wpr-symbols")}*https://msdl.microsoft.com/download/symbols");
    foreach (var image in trace.ModuleFiles.Where(m => Path.GetFileNameWithoutExtension(m.Name)
                 .Equals("coreclr", StringComparison.OrdinalIgnoreCase)))
        trace.CodeAddresses.LookupSymbolsForModule(symbols, image);
    using var source = trace.Events.GetSource();
    var open = new Dictionary<int, (string Type, string Stack, int Second)>();
    int creates = 0, closes = 0, duplicates = 0, replaced = 0;
    source.Kernel.ObjectCreateHandle += e =>
    {
        if (e.ProcessID != pid) return;
        if (open.ContainsKey(e.Handle)) replaced++;
        open[e.Handle] = (TypeName(e.ObjectTypeName, e.ObjectType), Modules(e), (int)(e.TimeStampRelativeMSec / 1000));
        creates++;
    };
    source.Kernel.ObjectDuplicateHandle += e =>
    {
        if (e.TargetProcessID != pid) return;
        if (open.ContainsKey(e.TargetHandle)) replaced++;
        open[e.TargetHandle] = (TypeName(e.ObjectTypeName, e.ObjectType),
            e.ProcessID == pid ? Modules(e) : "Duplicado desde otro proceso", (int)(e.TimeStampRelativeMSec / 1000));
        duplicates++;
    };
    source.Kernel.ObjectCloseHandle += e =>
    {
        if (e.ProcessID != pid) return;
        open.Remove(e.Handle);
        closes++;
    };
    source.Process();

    var result = new
    {
        creaciones = creates, cierres = closes, duplicados = duplicates, reutilizacionesSinCierreObservado = replaced,
        eventosPerdidos = trace.EventsLost, trazaTruncada = trace.Truncated,
        altasRetenidasPorDiezSegundos = open.Values.GroupBy(x => (Ventana: x.Second / 10 * 10, x.Type))
            .OrderBy(g => g.Key.Ventana).Select(g => new { segundo = g.Key.Ventana, tipo = g.Key.Type, cantidad = g.Count() }),
        gruposAbiertosAlTerminar = open.Values.GroupBy(x => (x.Type, x.Stack)).OrderByDescending(g => g.Count())
            .Select(g => new { tipo = g.Key.Type, pilaDeModulos = g.Key.Stack, cantidad = g.Count() }).ToArray()
    };
    File.WriteAllText(args[2], JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    if (creates + duplicates == 0) throw new InvalidDataException("WPR no observó aperturas del proceso durante el intervalo.");
}
finally
{
    if (File.Exists(etlx)) File.Delete(etlx);
}

static string TypeName(string? name, int type) => string.IsNullOrWhiteSpace(name) ? $"Tipo {type}" : name;

static string Modules(TraceEvent item)
{
    // Only emit known runtime/OS component names. Never emit object names, paths or raw addresses.
    List<string> modules = [];
    for (var frame = item.CallStack(); frame is not null; frame = frame.Caller)
    {
        string name = (frame.CodeAddress.ModuleName ?? "").ToLowerInvariant();
        if (name.Length == 0) continue;
        if (name.EndsWith(".dll") || name.EndsWith(".sys") || name.EndsWith(".exe")) name = name[..^4];
        string module = name switch
        {
            "ntdll" or "ntoskrnl" or "kernelbase" or "kernel32" or "coreclr" or "clrjit" or "clrgc" or
            "wpfgfx_cor3" or "presentationcore" or "presentationframework" or "windowsbase" or
            "uiautomationcore" or "uiautomationprovider" or "uiautomationclient" or "ole32" or "combase" or
            "user32" or "win32u" or "dwmcore" or "uxtheme" or "pdh" or "wevtapi" or "advapi32" or
            "rpcrt4" or "wbemprox" or "wmiutils" or "e_sqlite3" or "guardianpcpro" => name,
            _ when name.StartsWith("guardian.", StringComparison.Ordinal) || name.StartsWith("system.", StringComparison.Ordinal) => name,
            _ => "otro"
        };
        if (module == "coreclr" || module.StartsWith("system.") || module.StartsWith("guardian.") ||
            module is "windowsbase" or "presentationcore" or "presentationframework" or "guardianpcpro")
        {
            string method = frame.CodeAddress.FullMethodName ?? "";
            int bang = method.IndexOf('!');
            if (bang >= 0) method = method[(bang + 1)..];
            int argsStart = method.IndexOf('(');
            if (argsStart >= 0) method = method[..argsStart];
            if (method.Length is > 0 and <= 200 && method.Any(char.IsLetter) &&
                method.All(c => char.IsLetterOrDigit(c) || ".:_+<>$`[]-".Contains(c)))
                module += "!" + method;
        }
        if (modules.Count == 0 || modules[^1] != module) modules.Add(module);
        if (modules.Count == 24) break;
    }
    return modules.Count == 0 ? "Sin pila resuelta" : string.Join(" / ", modules);
}
