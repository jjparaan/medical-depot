using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

/// <param name="Count">Null while today is not counted. The expected amount is not in this answer on purpose: count first.</param>
public record TodaysCashCountDto(DateOnly Date, decimal DefaultStartingCash, CashCountDto? Count);

/// <summary>What the cash count page starts from: today's date, the usual starting cash and today's count, if any.</summary>
public sealed class GetTodaysCashCount(IAppDbContext db, ISystemSettings settings, TimeProvider clock)
{
    public async Task<Result<TodaysCashCountDto>> ExecuteAsync()
    {
        var today = PhilippineTime.DateOf(clock.GetUtcNow());
        var count = await db.CashCounts.AsNoTracking().FirstOrDefaultAsync(c => c.Date == today);
        var dto = count is null
            ? null
            : CashCountDto.From(count, (await CashLedger.ByDayAsync(db, today, today)).GetValueOrDefault(today));
        return new TodaysCashCountDto(today, settings.GetDecimal(SettingNames.CashCountStartingCash), dto);
    }
}
