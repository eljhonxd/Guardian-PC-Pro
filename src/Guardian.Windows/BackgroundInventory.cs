using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Guardian.Core;
using Microsoft.CSharp.RuntimeBinder;

namespace Guardian.Windows;

public sealed record BackgroundComponent(string Name, string Kind, string State);

public sealed class BackgroundInventory
{
    public SensorResult<IReadOnlyList<BackgroundComponent>> Read(CancellationToken token)
    {
        var items = new List<BackgroundComponent>();
        bool servicesComplete = ReadServices(items, token);
        bool tasksComplete = ReadTasks(items, token);
        return new(items, servicesComplete && tasksComplete ? SensorState.Available :
            items.Count == 0 ? SensorState.Unavailable : SensorState.Partial,
            "Windows · SCM y Task Scheduler",
            servicesComplete && tasksComplete ? null : "Algunos elementos están protegidos o se alcanzó el límite de inventario.");
    }

    private static bool ReadServices(List<BackgroundComponent> items, CancellationToken token)
    {
        ServiceController[] controllers;
        try { controllers = ServiceController.GetServices(); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return false; }
        try
        {
            bool complete = controllers.Length <= 600;
            foreach (var service in controllers.Take(600))
            {
                token.ThrowIfCancellationRequested();
                try { items.Add(new(service.DisplayName, "Servicio", service.Status.ToString())); }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                {
                    complete = false;
                }
            }
            return complete;
        }
        finally { foreach (var service in controllers) service.Dispose(); }
    }

    private static bool ReadTasks(List<BackgroundComponent> items, CancellationToken token)
    {
        object? serviceObject = null;
        try
        {
            var serviceType = Type.GetTypeFromProgID("Schedule.Service");
            if (serviceType is null || (serviceObject = Activator.CreateInstance(serviceType)) is null) return false;
            dynamic service = serviceObject;
            service.Connect();
            var paths = new Queue<string>();
            paths.Enqueue(@"\");
            int count = 0, folders = 0;
            bool complete = true;
            while (paths.Count != 0 && count < 400 && folders < 64)
            {
                token.ThrowIfCancellationRequested();
                string path = paths.Dequeue();
                folders++;
                try { complete &= ReadTaskFolder(service, path, items, paths, ref count, token); }
                catch (Exception error) when (error is COMException or UnauthorizedAccessException or RuntimeBinderException)
                {
                    complete = false;
                }
            }
            return complete && paths.Count == 0 && count < 400;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or RuntimeBinderException)
        {
            return false;
        }
        finally { Release(serviceObject); }
    }

    private static bool ReadTaskFolder(dynamic service, string path, List<BackgroundComponent> items,
        Queue<string> paths, ref int count, CancellationToken token)
    {
        object? folderObject = null, taskCollection = null, folderCollection = null;
        try
        {
            dynamic folder = folderObject = service.GetFolder(path);
            dynamic tasks = taskCollection = folder.GetTasks(1); // TASK_ENUM_HIDDEN includes metadata for hidden tasks.
            for (int index = 1; index <= (int)tasks.Count && count < 400; index++)
            {
                token.ThrowIfCancellationRequested();
                dynamic task = tasks.Item(index);
                try
                {
                    string state = (int)task.State switch
                    {
                        1 => "Deshabilitada", 2 => "En cola", 3 => "Preparada", 4 => "En ejecución", _ => "Desconocido"
                    };
                    items.Add(new((string)task.Name, "Tarea", state));
                    count++;
                }
                finally { Release(task); }
            }

            dynamic subfolders = folderCollection = folder.GetFolders(0);
            bool complete = true;
            for (int index = 1; index <= (int)subfolders.Count; index++)
            {
                if (paths.Count == 64) { complete = false; break; }
                dynamic child = subfolders.Item(index);
                try { paths.Enqueue((string)child.Path); }
                finally { Release(child); }
            }
            return complete;
        }
        finally
        {
            Release(folderCollection);
            Release(taskCollection);
            Release(folderObject);
        }
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
