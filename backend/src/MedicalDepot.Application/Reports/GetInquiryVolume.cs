using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

public enum BucketSize
{
    Day,
    Week,
}

/// <param name="Start">The Philippine date of the bucket's first day (a Monday for weekly buckets).</param>
public record VolumeBucket(DateOnly Start, int Count);

/// <param name="Weekdays">Inquiries per weekday over the period, Monday first.</param>
/// <param name="PreviousTotal">Inquiries in the period of the same length just before this one; null for all time (it has none).</param>
public record InquiryVolume(
    int Total, BucketSize Granularity, IReadOnlyList<VolumeBucket> Buckets, IReadOnlyList<int> Weekdays, int? PreviousTotal = null);

/// <summary>How many inquiries arrived, per day or week, in Philippine time.</summary>
public sealed class GetInquiryVolume(IAppDbContext db, TimeProvider clock, ISystemSettings settings)
{
    /// <summary>Windows up to this many days get daily buckets; longer ones (and all time) get weekly buckets.</summary>
    public const int MaxDailyDays = 31;

    public async Task<Result<InquiryVolume>> ExecuteAsync(string? range)
    {
        var parsed = ReportRange.Parse(range, ReportOptions.From(settings).DefaultDays);
        if (parsed is null) return ReportRange.InvalidRange();

        var now = clock.GetUtcNow();
        var inquiries = db.Inquiries.AsNoTracking().Where(i => i.CreatedAt <= now);
        if (parsed.Start(now) is { } start) inquiries = inquiries.Where(i => i.CreatedAt >= start);
        var dates = (await inquiries.Select(i => i.CreatedAt).ToListAsync()).Select(PhilippineTime.DateOf).ToList();

        // The same count over the window just before, so the page can say whether this period is busier or quieter.
        int? previousTotal = null;
        if (parsed.Previous(now) is var (previousStart, previousEnd))
            previousTotal = await db.Inquiries.AsNoTracking().CountAsync(i => i.CreatedAt >= previousStart && i.CreatedAt < previousEnd);

        var weekdays = new int[7];
        foreach (var date in dates) weekdays[PhilippineTime.WeekdayIndex(date)]++;

        var size = parsed.Days is <= MaxDailyDays ? BucketSize.Day : BucketSize.Week;
        if (dates.Count == 0) return new InquiryVolume(0, size, [], weekdays, previousTotal);

        DateOnly Bucket(DateOnly date) => size == BucketSize.Day ? date : PhilippineTime.WeekStart(date);
        var step = size == BucketSize.Day ? 1 : 7;

        // The first bucket holds the window start (or, for all time, the first inquiry), so it can be a partial day or week.
        var firstDate = parsed.Start(now) is { } windowStart ? PhilippineTime.DateOf(windowStart) : dates.Min();
        var counts = dates.GroupBy(Bucket).ToDictionary(g => g.Key, g => g.Count());

        var buckets = new List<VolumeBucket>();
        var last = Bucket(PhilippineTime.DateOf(now));
        for (var bucket = Bucket(firstDate); bucket <= last; bucket = bucket.AddDays(step))
            buckets.Add(new VolumeBucket(bucket, counts.GetValueOrDefault(bucket)));

        return new InquiryVolume(dates.Count, size, buckets, weekdays, previousTotal);
    }
}
