using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

/// <param name="Date">The day being counted, as the page was given it.</param>
/// <param name="Replaces">The attempt a recount replaces; null for the first count of the day.</param>
public record CashCountRequest(
    DateOnly Date, int? Replaces, int Bills1000, int Bills500, int Bills200, int Bills100, int Bills50, int Bills20,
    decimal Coins, decimal? StartingCash, decimal CashOut, string? CashOutReason);

/// <summary>Saves today's count of the cash drawer, or replaces it with a recount, against the cash sales on record at this moment.</summary>
public sealed class SaveCashCount(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public const int MaxQuantity = 9999;
    public const decimal MaxAmount = 9_999_999.99m;
    public const int MaxReasonLength = 200;
    private const string AlreadyCounted = "Someone already counted today. Check their count first.";
    private const string DayChanged = "The day has changed. Count today's cash.";

    public async Task<Result<CashCountDto>> ExecuteAsync(CashCountRequest request, CurrentUser user)
    {
        var errors = new ValidationErrors();
        var reason = Validate(request, errors);
        if (errors.Any) return errors;

        var now = clock.GetUtcNow();
        var today = PhilippineTime.DateOf(now);
        if (request.Date != today) return Result<CashCountDto>.Conflict(DayChanged);

        var count = await db.CashCounts.FirstOrDefaultAsync(c => c.Date == today);
        if (count?.Attempt != request.Replaces) return Result<CashCountDto>.Conflict(AlreadyCounted);

        var sums = (await CashLedger.ByDayAsync(db, today, today)).GetValueOrDefault(today);
        var before = count is null ? null : CashCountDto.From(count, sums);
        if (count is null)
        {
            count = new CashCount { Date = today };
            db.CashCounts.Add(count);
        }
        else count.Attempt++;
        count.Bills1000 = request.Bills1000;
        count.Bills500 = request.Bills500;
        count.Bills200 = request.Bills200;
        count.Bills100 = request.Bills100;
        count.Bills50 = request.Bills50;
        count.Bills20 = request.Bills20;
        count.Coins = request.Coins;
        count.StartingCash = request.StartingCash!.Value;
        count.CashOut = request.CashOut;
        count.CashOutReason = reason;
        count.CashSales = sums.Sales;
        count.Refunds = sums.Refunds;
        count.CountedBy = user.Name ?? user.Username ?? "unknown";
        count.CountedAt = now;

        var saved = CashCountDto.From(count, sums);
        Record(count.Id, before, saved, user);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<CashCountDto>.Conflict(AlreadyCounted);
        }
        return saved;
    }

    /// <summary>What is wrong goes into <paramref name="errors"/>; returns the reason to keep (none when no cash was taken out).</summary>
    private static string? Validate(CashCountRequest request, ValidationErrors errors)
    {
        foreach (var (field, quantity) in new[]
                 {
                     ("bills1000", request.Bills1000), ("bills500", request.Bills500), ("bills200", request.Bills200),
                     ("bills100", request.Bills100), ("bills50", request.Bills50), ("bills20", request.Bills20),
                 })
            if (quantity is < 0 or > MaxQuantity) errors.Add(field, "Enter a whole number from 0 to 9,999.");

        CheckAmount("coins", request.Coins, errors);
        if (request.StartingCash is { } starting) CheckAmount("startingCash", starting, errors);
        else errors.Add("startingCash", "Enter the starting cash.");
        CheckAmount("cashOut", request.CashOut, errors);

        if (request.CashOut <= 0) return null;
        var reason = request.CashOutReason?.Trim() ?? "";
        if (reason.Length == 0) errors.Add("cashOutReason", "Say what the cash was for.");
        else if (reason.Length > MaxReasonLength) errors.Add("cashOutReason", $"Must be {MaxReasonLength} characters or fewer.");
        return reason;
    }

    private static void CheckAmount(string field, decimal amount, ValidationErrors errors)
    {
        if (amount is < 0 or > MaxAmount || decimal.Round(amount, 2) != amount)
            errors.Add(field, "Enter an amount of 0 or more, with at most two decimals.");
    }

    /// <summary>A recount lists every figure it changed, so the earlier attempts stay visible.</summary>
    private void Record(Guid id, CashCountDto? before, CashCountDto after, CurrentUser user)
    {
        var counted = AuditText.Money(after.Counted);
        var result = after.Difference switch
        {
            < 0 => $"short by {AuditText.Money(-after.Difference)}",
            > 0 => $"over by {AuditText.Money(after.Difference)}",
            _ => "matches",
        };
        var changes = new ChangeSet();
        if (before is not null)
            changes
                .Add("₱1,000 bills", before.Bills1000, after.Bills1000)
                .Add("₱500 bills", before.Bills500, after.Bills500)
                .Add("₱200 bills", before.Bills200, after.Bills200)
                .Add("₱100 bills", before.Bills100, after.Bills100)
                .Add("₱50 bills", before.Bills50, after.Bills50)
                .Add("₱20 bills", before.Bills20, after.Bills20)
                .Add("Coins", Money(before.Coins), Money(after.Coins))
                .Add("Starting cash", Money(before.StartingCash), Money(after.StartingCash))
                .Add("Cash taken out", Money(before.CashOut), Money(after.CashOut))
                .Add("Reason", before.CashOutReason, after.CashOutReason)
                .Add("Cash sales", Money(before.CashSales), Money(after.CashSales))
                .Add("Refunds", Money(before.Refunds), Money(after.Refunds))
                .Add("Expected", Money(before.Expected), Money(after.Expected))
                .Add("Counted", Money(before.Counted), Money(after.Counted))
                .Add("Difference", Money(before.Difference), Money(after.Difference));

        audit.Record(new AuditRecord(
            AuditAreas.Sales,
            before is null ? "cash.counted" : "cash.recounted",
            before is null ? $"Counted {counted} cash: {result}" : $"Counted the cash again: {counted} cash, {result}",
            "CashCount", id.ToString(), AuditText.Iso(after.Date), changes.ToList()), user);
    }

    private static string Money(decimal amount) => (amount < 0 ? "-" : "") + AuditText.Money(Math.Abs(amount));
}
