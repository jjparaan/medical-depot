using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

public record OpenInquiryRow(Guid Id, string CustomerName, InquiryStatus Status, DateTimeOffset CreatedAt, int AgeHours, int ItemCount);

/// <summary>Open (New or Contacted) inquiries counted by how long they have waited, and the oldest few.</summary>
public record OpenInquiries(
    int Under1Day, int OneToThreeDays, int ThreeToSevenDays, int SevenDaysOrMore, IReadOnlyList<OpenInquiryRow> Oldest);

/// <summary>Which open inquiries are going cold. It is about now, so it takes no range.</summary>
public sealed class GetOpenInquiries(IAppDbContext db, TimeProvider clock)
{
    public const int OldestSize = 10;

    public async Task<Result<OpenInquiries>> ExecuteAsync()
    {
        var now = clock.GetUtcNow();
        var open = await db.Inquiries.AsNoTracking()
            .Where(i => i.Status != InquiryStatus.Closed)
            .Select(i => new { i.Id, i.CustomerName, i.Status, i.CreatedAt, ItemCount = i.Items.Count })
            .ToListAsync();

        // A lower bound is inclusive and an upper bound exclusive. An inquiry stamped in the future counts as brand new.
        var ages = open.Select(i => (Row: i, Age: now - i.CreatedAt < TimeSpan.Zero ? TimeSpan.Zero : now - i.CreatedAt)).ToList();
        return new OpenInquiries(
            Under1Day: ages.Count(a => a.Age < TimeSpan.FromDays(1)),
            OneToThreeDays: ages.Count(a => a.Age >= TimeSpan.FromDays(1) && a.Age < TimeSpan.FromDays(3)),
            ThreeToSevenDays: ages.Count(a => a.Age >= TimeSpan.FromDays(3) && a.Age < TimeSpan.FromDays(7)),
            SevenDaysOrMore: ages.Count(a => a.Age >= TimeSpan.FromDays(7)),
            Oldest: ages
                .OrderBy(a => a.Row.CreatedAt).ThenBy(a => a.Row.Id)
                .Take(OldestSize)
                .Select(a => new OpenInquiryRow(
                    a.Row.Id, a.Row.CustomerName, a.Row.Status, a.Row.CreatedAt, (int)Math.Floor(a.Age.TotalHours), a.Row.ItemCount))
                .ToList());
    }
}
