using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record FollowUpCountDto(int Due);

/// <summary>How many inquiries are due for a call back: a follow-up date on or before today (Philippine time), not Closed.</summary>
public sealed class GetFollowUpCount(IAppDbContext db, TimeProvider clock)
{
    public async Task<Result<FollowUpCountDto>> ExecuteAsync() =>
        new FollowUpCountDto(await db.Inquiries.DueOn(PhilippineTime.DateOf(clock.GetUtcNow())).CountAsync());
}
