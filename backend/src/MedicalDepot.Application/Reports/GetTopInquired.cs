using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

/// <param name="PreviousInquiries">The same count over the period just before; null for all time (it has none).</param>
public record TopInquiredRow(Guid ProductId, string Name, int Inquiries, int Units, int? PreviousInquiries);

/// <summary>The products on the most inquiries in a period, with how they compare to the period before.</summary>
public sealed class GetTopInquired(IAppDbContext db, TimeProvider clock, ISystemSettings settings)
{
    public const int Size = 20;

    public async Task<Result<List<TopInquiredRow>>> ExecuteAsync(string? range)
    {
        var parsed = ReportRange.Parse(range, ReportOptions.From(settings).DefaultDays);
        if (parsed is null) return ReportRange.InvalidRange();

        var now = clock.GetUtcNow();
        var start = parsed.Start(now);
        var previous = parsed.Previous(now);
        var lines = await InquiryLines.LoadAsync(db, previous?.Start ?? start, now);

        var current = lines.Where(l => start is null || l.CreatedAt >= start);
        var top = InquiryLines.Rank(InquiryLines.Demand(current)).Take(Size).ToList();

        // A product keeps its current name; the inquiry-line snapshot is only a fallback.
        var ids = top.Select(d => d.ProductId).ToList();
        var names = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);

        var before = previous is null
            ? null
            : InquiryLines.Demand(lines.Where(l => l.CreatedAt < start)).ToDictionary(d => d.ProductId, d => d.Inquiries);

        return top
            .Select(d => new TopInquiredRow(
                d.ProductId,
                names.GetValueOrDefault(d.ProductId) ?? d.Name,
                d.Inquiries,
                d.Units,
                before is null ? null : before.GetValueOrDefault(d.ProductId)))
            .ToList();
    }
}
