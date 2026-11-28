using System.Text.Json;
using Guardian.Core;
using Microsoft.Data.Sqlite;

namespace Guardian.Storage;

public sealed partial class LocalStore
{
    public IReadOnlyList<ConnectionReference> GetConnectionReferences()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT path,payload FROM connection_references ORDER BY path");
        using var rows = command.ExecuteReader();
        var references = new List<ConnectionReference>();
        while (rows.Read())
        {
            string json = ReadEvidence(rows.GetValue(1));
            try
            {
                if (JsonSerializer.Deserialize<string[]>(json) is { Length: > 0 } endpoints)
                    references.Add(new(rows.GetString(0), endpoints));
            }
            catch (JsonException) { /* Unreadable references cannot authorize classification. */ }
        }
        return references;
    }

    public void SetConnectionReference(string path, IReadOnlyList<string> endpoints)
    {
        using var connection = Open();
        if (endpoints.Count == 0)
        {
            using var remove = Command(connection, "DELETE FROM connection_references WHERE path=$path", ("$path", path));
            remove.ExecuteNonQuery();
            return;
        }

        using var command = Command(connection, """
            INSERT INTO connection_references(path,payload) SELECT path,$value FROM watched WHERE path=$path
            ON CONFLICT(path) DO UPDATE SET payload=excluded.payload
            """, ("$path", path), ("$value", ProtectMetadata(JsonSerializer.Serialize(endpoints))));
        if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("La aplicación ya no está en vigilancia.");
    }

    public BurstExclusions GetBurstExclusions()
    {
        using var connection = Open();
        using var command = Command(connection, "SELECT payload FROM private_preferences WHERE name='burst-exclusions'");
        object? value = command.ExecuteScalar();
        if (value is null) return BurstExclusions.Empty;
        try { return JsonSerializer.Deserialize<BurstExclusions>(ReadEvidence(value)) ?? BurstExclusions.Empty; }
        catch (JsonException) { return BurstExclusions.Empty; }
    }

    public void SaveBurstExclusions(BurstExclusions exclusions)
    {
        using var connection = Open();
        using var command = Command(connection, """
            INSERT INTO private_preferences(name,payload) VALUES('burst-exclusions',$value)
            ON CONFLICT(name) DO UPDATE SET payload=excluded.payload
            """, ("$value", ProtectMetadata(JsonSerializer.Serialize(exclusions))));
        command.ExecuteNonQuery();
    }

    private object ProtectMetadata(string value) => evidenceProtection is null ? value : evidenceProtection.Protect(value);
}
