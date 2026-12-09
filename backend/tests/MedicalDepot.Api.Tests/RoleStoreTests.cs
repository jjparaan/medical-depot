using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

/// <summary>The role operations of the identity store, against the real database.</summary>
public class RoleStoreTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string NewName() => "Role" + Guid.NewGuid().ToString("N")[..8];

    private async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        _ = factory.Server;
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    private Task<T> WithIdentityAsync<T>(Func<IIdentityService, Task<T>> action) =>
        WithScopeAsync(services => action(services.GetRequiredService<IIdentityService>()));

    [Fact]
    public async Task Create_adds_a_role_and_refuses_a_name_taken_ignoring_case()
    {
        var name = NewName();

        Assert.Equal(RoleWrite.Done, await WithIdentityAsync(i => i.CreateRoleAsync(name)));
        Assert.Equal(RoleWrite.NameTaken, await WithIdentityAsync(i => i.CreateRoleAsync(name.ToUpperInvariant())));
        Assert.Contains(name, await WithIdentityAsync(i => i.ListRoleNamesAsync()));
    }

    [Fact]
    public async Task The_list_holds_the_built_in_roles()
    {
        var names = await WithIdentityAsync(i => i.ListRoleNamesAsync());

        Assert.All(Roles.BuiltIn, role => Assert.Contains(role, names));
    }

    [Fact]
    public async Task Rename_changes_the_name_and_keeps_the_members()
    {
        var name = NewName();
        var renamed = NewName();
        await WithIdentityAsync(i => i.CreateRoleAsync(name));
        var username = await factory.CreateUserAsync(name);

        Assert.Equal(RoleWrite.Done, await WithIdentityAsync(i => i.RenameRoleAsync(name.ToLowerInvariant(), renamed)));

        var names = await WithIdentityAsync(i => i.ListRoleNamesAsync());
        Assert.Contains(renamed, names);
        Assert.DoesNotContain(name, names);
        var roles = await WithScopeAsync(async s =>
        {
            var users = s.GetRequiredService<UserManager<AppUser>>();
            return await users.GetRolesAsync((await users.FindByNameAsync(username))!);
        });
        Assert.Equal([renamed], roles);
    }

    [Fact]
    public async Task Rename_reports_an_unknown_role_and_a_name_that_is_taken()
    {
        var first = NewName();
        var second = NewName();
        await WithIdentityAsync(i => i.CreateRoleAsync(first));
        await WithIdentityAsync(i => i.CreateRoleAsync(second));

        Assert.Equal(RoleWrite.NotFound, await WithIdentityAsync(i => i.RenameRoleAsync(NewName(), NewName())));
        Assert.Equal(RoleWrite.NameTaken, await WithIdentityAsync(i => i.RenameRoleAsync(first, second.ToUpperInvariant())));
    }

    [Fact]
    public async Task A_case_only_rename_of_the_same_role_is_allowed()
    {
        var name = NewName();
        await WithIdentityAsync(i => i.CreateRoleAsync(name));

        Assert.Equal(RoleWrite.Done, await WithIdentityAsync(i => i.RenameRoleAsync(name, name.ToUpperInvariant())));
        Assert.Contains(name.ToUpperInvariant(), await WithIdentityAsync(i => i.ListRoleNamesAsync()));
    }

    [Fact]
    public async Task Delete_removes_the_role_and_reports_an_unknown_one()
    {
        var name = NewName();
        await WithIdentityAsync(i => i.CreateRoleAsync(name));

        Assert.Equal(RoleWrite.Done, await WithIdentityAsync(i => i.DeleteRoleAsync(name)));
        Assert.DoesNotContain(name, await WithIdentityAsync(i => i.ListRoleNamesAsync()));
        Assert.Equal(RoleWrite.NotFound, await WithIdentityAsync(i => i.DeleteRoleAsync(name)));
    }

    [Fact]
    public async Task A_rename_or_delete_that_loses_a_race_reports_a_conflict_not_a_taken_name_or_an_error()
    {
        var name = NewName();
        await WithIdentityAsync(i => i.CreateRoleAsync(name));
        using var stale = StaleRoleManager.Host(factory);
        using var scope = stale.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();

        Assert.Equal(RoleWrite.Conflict, await identity.RenameRoleAsync(name, NewName()));
        Assert.Equal(RoleWrite.Conflict, await identity.DeleteRoleAsync(name));
        Assert.Contains(name, await WithIdentityAsync(i => i.ListRoleNamesAsync())); // neither write went through
    }

    [Fact]
    public async Task Ending_sessions_changes_the_stamp_of_every_member_and_nobody_else()
    {
        var name = NewName();
        await WithIdentityAsync(i => i.CreateRoleAsync(name));
        var member1 = await factory.CreateUserAsync(name);
        var member2 = await factory.CreateUserAsync(name);
        var outsider = await factory.CreateUserAsync(Roles.Staff);

        async Task<string?> StampAsync(string username) => await WithScopeAsync(async s =>
            (await s.GetRequiredService<UserManager<AppUser>>().FindByNameAsync(username))!.SecurityStamp);
        var before = (await StampAsync(member1), await StampAsync(member2), await StampAsync(outsider));

        var ended = await WithIdentityAsync(i => i.EndSessionsInRoleAsync(name));

        Assert.Equal(2, ended);
        Assert.NotEqual(before.Item1, await StampAsync(member1));
        Assert.NotEqual(before.Item2, await StampAsync(member2));
        Assert.Equal(before.Item3, await StampAsync(outsider));
    }
}
