using MedicalDepot.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Reports;

/// <summary>One product line of one inquiry, as the demand reports read it.</summary>
internal sealed record InquiryLine(Guid InquiryId, DateTimeOffset CreatedAt, Guid ProductId, string ProductName, int Quantity);

/// <summary>A product's demand over some set of lines: how many distinct inquiries asked for it and how many units.</summary>
internal sealed record ProductDemand(Guid ProductId, string Name, int Inquiries, int Units);

internal static class InquiryLines
{
    /// <summary>
    /// Every inquiry line created in <c>[from, to]</c> (no lower bound when <paramref name="from"/> is null), any status.
    /// Aggregation is done in memory afterwards, like the dashboard; fine at shop scale.
    /// </summary>
    public static async Task<List<InquiryLine>> LoadAsync(IAppDbContext db, DateTimeOffset? from, DateTimeOffset to)
    {
        var inquiries = db.Inquiries.AsNoTracking().Where(i => i.CreatedAt <= to);
        if (from is { } start) inquiries = inquiries.Where(i => i.CreatedAt >= start);
        return await inquiries
            .SelectMany(i => i.Items, (i, line) => new InquiryLine(i.Id, i.CreatedAt, line.ProductId, line.ProductName, line.Quantity))
            .ToListAsync();
    }

    /// <summary>
    /// Demand per product. Inquiries counts each inquiry once however many lines it has for the product; the name is the
    /// snapshot on the most recent line.
    /// </summary>
    public static List<ProductDemand> Demand(IEnumerable<InquiryLine> lines) =>
        lines.GroupBy(l => l.ProductId)
            .Select(g => new ProductDemand(
                g.Key,
                g.OrderByDescending(l => l.CreatedAt).First().ProductName,
                g.Select(l => l.InquiryId).Distinct().Count(),
                g.Sum(l => l.Quantity)))
            .ToList();

    /// <summary>Most inquiries first, then most units, then name (case-insensitive), then id so the order is always the same.</summary>
    public static IOrderedEnumerable<ProductDemand> Rank(IEnumerable<ProductDemand> demand) =>
        demand.OrderByDescending(d => d.Inquiries)
            .ThenByDescending(d => d.Units)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.ProductId);
}
