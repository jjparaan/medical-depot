namespace MedicalDepot.Api.Common;

public static class Like
{
    /// <summary>Builds a "contains" pattern for PostgreSQL ILIKE, escaping the wildcard characters in <paramref name="term"/>.</summary>
    public static string Contains(string term) =>
        "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
