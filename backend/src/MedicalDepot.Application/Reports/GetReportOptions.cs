using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Application.Reports;

/// <summary>What the Reports page offers: the configured day ranges and the one selected first.</summary>
public sealed record ReportOptions(IReadOnlyList<int> RangeDays, int DefaultDays)
{
    public const int PreferredDays = 30;

    public static ReportOptions From(ISystemSettings settings)
    {
        var days = settings.GetIntList(SettingNames.ReportRangeDays);
        return new ReportOptions(days, PickDefault(days));
    }

    /// <summary>The configured value closest to 30 days; a tie goes to the larger.</summary>
    public static int PickDefault(IReadOnlyList<int> days) =>
        days.OrderBy(d => Math.Abs(d - PreferredDays)).ThenByDescending(d => d).First();
}

/// <summary>The Reports page's choices. Readers of Reports cannot read System Config, so they get them here.</summary>
public sealed class GetReportOptions(ISystemSettings settings)
{
    public Result<ReportOptions> Execute() => ReportOptions.From(settings);
}
