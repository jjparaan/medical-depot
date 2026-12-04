using System.Text.RegularExpressions;

namespace MedicalDepot.Api.Common;

public static partial class Slugger
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    /// <summary>Lower-cases, replaces runs of non-alphanumerics with '-' and trims '-'. ASCII only.</summary>
    public static string From(string text) =>
        NonAlphanumeric().Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');
}
