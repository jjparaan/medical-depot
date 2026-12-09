using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Rbac;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedicalDepot.Application.Tests.UseCases;

/// <summary>A rename or delete that lost a race to another administrator is a conflict to reload from, not a taken name or an error.</summary>
public class RoleWriteConflictTests
{
    private readonly FakeIdentityService _identity = new();
    private readonly FakeAppDbContext _db = new();
    private readonly FakePermissionStore _permissions = TestGrants.Defaults();

    public RoleWriteConflictTests()
    {
        _identity.RoleNames.Add("Cashier");
        _identity.ForceRoleWrite = RoleWrite.Conflict;
    }

    [Fact]
    public async Task Rename_returns_a_conflict_and_ends_no_sessions()
    {
        var result = await new RenameRole(_db, _identity, _permissions, NullLogger<RenameRole>.Instance)
            .ExecuteAsync("Cashier", new RenameRoleRequest("Teller"));

        Assert.Equal(ResultKind.Conflict, result.Kind);
        Assert.Equal(RoleMessages.Conflict, result.Message);
        Assert.Equal("These roles were changed by someone else. Reload and try again.", result.Message);
        Assert.Empty(_identity.SessionsEnded);
        Assert.Contains("Cashier", _identity.RoleNames);
        Assert.Equal(0, _db.Commits);
        Assert.Equal(0, _permissions.Refreshes);
    }

    [Fact]
    public async Task Delete_returns_a_conflict_and_commits_nothing()
    {
        var result = await new DeleteRole(_db, _identity, _permissions, NullLogger<DeleteRole>.Instance).ExecuteAsync("Cashier");

        Assert.Equal(ResultKind.Conflict, result.Kind);
        Assert.Equal(RoleMessages.Conflict, result.Message);
        Assert.Contains("Cashier", _identity.RoleNames);
        Assert.Equal(0, _db.Commits);
        Assert.Equal(0, _permissions.Refreshes);
    }
}
