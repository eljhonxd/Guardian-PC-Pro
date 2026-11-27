namespace Guardian.Core;

public static class FileHistoryPrivacy
{
    public static SecurityEvent Minimize(SecurityEvent entry, bool keepFileNames) => entry.Title switch
    {
        "Creación" or "Modificación" or "Eliminación" or "Renombrado" => entry with
        {
            Evidence = keepFileNames ? Path.GetFileName(entry.Evidence) : "Cambio observado en una carpeta seleccionada."
        },
        _ => entry
    };
}
