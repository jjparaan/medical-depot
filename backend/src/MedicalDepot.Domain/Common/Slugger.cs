using System.Text.RegularExpressions;

namespace MedicalDepot.Domain.Common;

public static partial class Slugger
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    /// <summary>Lower-cases, replaces runs of non-alphanumerics with '-' and trims '-'. ASCII only.</summary>
    public static string From(string text) =>
        NonAlphanumeric().Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');

    /// <summary>
    /// Builds a unique slug from <paramref name="text"/> alone (never from the SKU, which must stay private):
    /// the plain slug when free, otherwise the first free "slug-2", "slug-3", ... Falls back to "product" when
    /// the text has no letters or digits.
    /// </summary>
    public static string Unique(string text, ISet<string> taken)
    {
        var slug = From(text);
        if (slug.Length == 0) slug = "product";
        if (!taken.Contains(slug)) return slug;
        for (var n = 2; ; n++)
        {
            var candidate = $"{slug}-{n}";
            if (!taken.Contains(candidate)) return candidate;
        }
    }
}
