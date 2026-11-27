namespace Guardian.Core;

public static class ObservationFilters
{
    public static bool Matches(string query, params string?[] fields)
    {
        query = query.Trim();
        return query.Length == 0 || fields.Any(field =>
            field?.Contains(query, StringComparison.OrdinalIgnoreCase) is true);
    }
}
