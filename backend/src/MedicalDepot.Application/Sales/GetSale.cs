using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Sales;

/// <summary>One sale with its lines. Without the Sales module a sale of an earlier day is not found.</summary>
public sealed class GetSale(IAppDbContext db, IPermissionStore permissions, TimeProvider clock)
{
    public async Task<Result<SaleDto>> ExecuteAsync(Guid id, CurrentUser user)
    {
        var soldFrom = SaleQueries.SeesEveryDay(permissions, user) ? null : SalesPeriodRules.From(SalesPeriod.Today, clock.GetUtcNow());
        return await SaleQueries.FindAsync(db, id, soldFrom) is { } sale ? sale : Result<SaleDto>.NotFound();
    }
}
