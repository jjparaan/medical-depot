using System.Globalization;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Reports;

/// <summary>
/// The period a report covers: the last N days, or all time. The API accepts any N from 1 to 3650, not only the values the
/// Reports page offers, so a page left open while a SuperAdmin edits the setting never gets a 400.
/// </summary>
public sealed record ReportRange(int? Days)
{
    public const int MaxDays = 3650;

    public static readonly ReportRange AllTime = new(Days: null);

    public bool IsAllTime => Days is null;

    /// <summary>Blank gives <paramref name="defaultDays"/>; <c>all</c> (any case) is all time; digits from 1 to 3650 are days; anything else is null.</summary>
    public static ReportRange? Parse(string? text, int defaultDays)
    {
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value)) return new ReportRange(defaultDays);
        if (value.Equals("all", StringComparison.OrdinalIgnoreCase)) return AllTime;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= MaxDays
            ? new ReportRange(days)
            : null;
    }

    /// <summary>The error for a value <see cref="Parse"/> rejected (a 400 keyed <c>range</c>).</summary>
    public static ValidationErrors InvalidRange() =>
        new ValidationErrors().Add("range", "Choose a number of days from 1 to 3,650, or all.");

    /// <summary>The first instant of the window (inclusive); null for all time. The window runs to <paramref name="now"/>.</summary>
    public DateTimeOffset? Start(DateTimeOffset now) => Days is { } days ? now - TimeSpan.FromDays(days) : null;

    /// <summary>The window of the same length just before this one, <c>[now - 2N, now - N)</c>; null for all time.</summary>
    public (DateTimeOffset Start, DateTimeOffset End)? Previous(DateTimeOffset now) =>
        Days is { } days ? (now - TimeSpan.FromDays(2 * days), now - TimeSpan.FromDays(days)) : null;
}
