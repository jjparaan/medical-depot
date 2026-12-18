using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Audit;

public sealed record AuditActorDto(string Id, string Name);

public sealed record AuditFiltersDto(List<AuditActorDto> Actors, List<string> Areas);

/// <summary>
/// What the Audit log page offers in its filters: every account that appears in the log (once each, under the name of its
/// latest entry, by name) and the areas.
/// </summary>
public sealed class GetAuditFilters(IAppDbContext db)
{
    public async Task<Result<AuditFiltersDto>> ExecuteAsync()
    {
        var actors = await db.AuditEntries.AsNoTracking()
            .Where(a => a.ActorId != null)
            .GroupBy(a => a.ActorId!)
            .Select(g => new
            {
                Id = g.Key,
                Name = g.OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Select(a => a.ActorName).First(),
            })
            .ToListAsync();

        return new AuditFiltersDto(
            actors.Select(a => new AuditActorDto(a.Id, a.Name ?? "Unknown"))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Id, StringComparer.Ordinal)
                .ToList(),
            [.. AuditAreas.All]);
    }
}
