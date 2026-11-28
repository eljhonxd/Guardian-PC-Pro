namespace Guardian.Core;

public static class AlertExplanation
{
    public static string Classification(Severity severity) => severity switch
    {
        Severity.Information => "Actividad observada",
        Severity.Confirmed => "Detección confirmada por la fuente",
        _ => "Actividad por revisar"
    };

    public static string SafeAction(SecurityEvent entry)
    {
        if (entry.Severity == Severity.Confirmed)
            return "Abre Seguridad de Windows y consulta el historial de protección para comprobar la detección y la acción aplicada.";
        return entry.Title switch
        {
            "Cambio de integridad · revisar" => "Comprueba si actualizaste la aplicación. Si el cambio es inesperado, revisa su origen y consulta Seguridad de Windows.",
            "Consumo sostenido de CPU" => "Comprueba si estabas actualizando, jugando o procesando archivos. Revisa el proceso en el Administrador de tareas si el consumo sigue alto.",
            "Conexión fuera de la referencia" => "Comprueba si el destino pertenece a un servicio que esperabas usar. Añádelo a tu referencia solo si puedes reconocerlo.",
            "Cobertura incompleta" => "Consulta Diagnóstico de sensores y revisa qué carpeta o permiso ha cambiado.",
            "Ráfaga de cambios en carpeta" => "Comprueba si había una actualización, copia o sincronización en curso en esa carpeta.",
            _ when entry.Severity == Severity.Information => "Puedes comparar el aviso con la actividad que esperabas y marcarlo como revisado.",
            _ => "Revisa la fuente, la hora y la evidencia. Si la actividad sigue sin explicación, consulta Seguridad de Windows."
        };
    }
}
