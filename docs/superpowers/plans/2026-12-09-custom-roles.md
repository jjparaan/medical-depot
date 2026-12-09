# Custom Roles Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A SuperAdmin can create, rename and delete custom roles on the Roles screen, tick their modules, and Users-module holders can give those roles to accounts within the limit of their own access, with no code change or deploy.

**Architecture:** A custom role is an ordinary ASP.NET Identity role (`AspNetRoles`) that is not one of the four built-in names; grants stay in `RolePermissions` keyed by role name. No migration. New `Application/Rbac` use cases (`CreateRole`, `RenameRole`, `DeleteRole`) and `Application/Users` changes (`GetAssignableRoles`, an escalation limit in `UserPolicy`) sit on a few new `IIdentityService` role operations. The React Roles page gets Add, Rename and Delete dialogs and the Users forms read their role list from the API.

**Tech Stack:** .NET 10, ASP.NET Core minimal APIs, EF Core + PostgreSQL, ASP.NET Core Identity, xUnit; React 19 + TypeScript + Vite, TanStack Query, Vitest + Testing Library.

**Spec:** `docs/superpowers/specs/2026-12-09-custom-roles-design.md` (read it; it is the authority this plan argues from).

## Global Constraints

- **No migration, no change to `AppDbContext`.** Roles stay in `AspNetRoles`; grants stay in `RolePermissions (RoleName, Permission)`.
- **Built-in roles:** `SuperAdmin`, `Owner`, `Staff`, `Investor` (`Roles.BuiltIn`). Never renamed or deleted. SuperAdmin stays locked and has no stored grants. Any other role in `AspNetRoles` is custom.
- **Role name rules:** trimmed; 2 to 40 characters; ASCII letters, digits, spaces and hyphens only; unique ignoring case across built-in and custom roles. Field errors are keyed `name` (HTTP 400).
- **Exact messages** (tests assert them verbatim):
  - `A role with this name already exists.`
  - `Role name is required.`
  - `Role name must be 2 to 40 characters.`
  - `Role name can contain only letters, digits, spaces and hyphens.`
  - `Built-in roles cannot be renamed.`
  - `Built-in roles cannot be deleted.`
  - `1 account still has this role. Move it first.` and `N accounts still have this role. Move them first.` (N is 2 or more)
  - `These roles were changed by someone else. Reload and try again.` (lost race, HTTP 409)
  - `That role is not available to you.` (field `role`, HTTP 400)
  - `That account has more access than you.` (HTTP 403)
- **HTTP:** unknown role 404; built-in role or bad or duplicate name 400 (field `name`); delete of a role that has accounts 409; the three role write endpoints and the existing matrix `PUT` require the `roles` permission (SuperAdmin only, unchanged).
- **Custom roles can never hold `system_config` or `roles`** (existing reserved-module rule in `UpdateRoleMatrix`, unchanged).
- **Escalation limit:** a caller who is not SuperAdmin may assign, and may manage accounts on, a custom role only when every module that role holds is a module the caller holds. Staff, Investor, Owner and SuperAdmin behave exactly as before.
- **Role names are matched exactly in requests that assign a role** (the front end sends the names the API listed). Role lookup by name for the Roles screen endpoints ignores case.
- **Tests:** backend xUnit with the real-database `ApiFactory` (`MD_TEST_PG`); the whole class shares one database, so every test that creates roles uses unique names (`"Role" + Guid.NewGuid().ToString("N")[..8]`, letters and digits only, no spaces, because usernames are derived from them). Front end Vitest with `mockApi`, `signedIn`, `renderApp`; mock route keys use the encoded path, so test role names must not contain spaces.
- **Dev servers:** the running dev API locks the build output. Stop it before any `dotnet build` or `dotnet test`; the controller restarts it afterward.
- **Commands:** backend `dotnet test backend/MedicalDepot.slnx` (add `--filter "FullyQualifiedName~Name"` to narrow). Front end, from `frontend/`: `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`.
- **Front-end boundaries (ESLint):** the `roles` slice may import only `auth` and `shared`; the `users` slice only `auth` and `shared`. Do not import across them.
- **Commit messages** end with the trailer line `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. Never push.

---

### Task 1: Built-in role list and role-name rules

**Files:**
- Modify: `backend/src/MedicalDepot.Domain/Auth/Roles.cs`
- Create: `backend/src/MedicalDepot.Application/Rbac/RoleMessages.cs`
- Create: `backend/src/MedicalDepot.Application/Rbac/RoleNameRules.cs`
- Modify (rename `Roles.All` to `Roles.BuiltIn`): `backend/src/MedicalDepot.Infrastructure/Identity/IdentitySeeder.cs`, `backend/src/MedicalDepot.Application/Rbac/GetRoleMatrix.cs`, `backend/src/MedicalDepot.Application/Rbac/UpdateRoleMatrix.cs`, `backend/tests/MedicalDepot.Api.Tests/RbacTests.cs` (line 341), `backend/tests/MedicalDepot.Api.Tests/RolesTests.cs` (line 245), `backend/tests/MedicalDepot.Application.Tests/Domain/RegistryTests.cs` (line 28)
- Test: `backend/tests/MedicalDepot.Application.Tests/UseCases/RoleNameRulesTests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: `Roles.BuiltIn : string[]` (replaces `Roles.All`), `Roles.IsBuiltIn(string name) : bool` (ignores case); `RoleMessages` constants (`NameTaken`, `BuiltInRename`, `BuiltInDelete`, `Conflict`, `InUse(int accounts)`); `RoleNameRules.Validate(string? raw, string field, ValidationErrors errors) : string?` (the trimmed name, or null after adding one error to `errors`).

- [ ] **Step 1: Write the failing test**

`backend/tests/MedicalDepot.Application.Tests/UseCases/RoleNameRulesTests.cs`:

```csharp
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Rbac;

namespace MedicalDepot.Application.Tests.UseCases;

public class RoleNameRulesTests
{
    [Theory]
    [InlineData("Cashier", "Cashier")]
    [InlineData("  Night Pharmacist ", "Night Pharmacist")]
    [InlineData("Part-time 2", "Part-time 2")]
    [InlineData("QA", "QA")]
    [InlineData("Abcdefghijklmnopqrstuvwxyzabcdefghijklmn", "Abcdefghijklmnopqrstuvwxyzabcdefghijklmn")] // exactly 40
    public void A_good_name_is_returned_trimmed(string raw, string expected)
    {
        var errors = new ValidationErrors();

        Assert.Equal(expected, RoleNameRules.Validate(raw, "name", errors));
        Assert.False(errors.Any);
    }

    [Theory]
    [InlineData(null, "Role name is required.")]
    [InlineData("   ", "Role name is required.")]
    [InlineData("A", "Role name must be 2 to 40 characters.")]
    [InlineData("Abcdefghijklmnopqrstuvwxyzabcdefghijklmno", "Role name must be 2 to 40 characters.")] // 41
    [InlineData("Cash_ier", "Role name can contain only letters, digits, spaces and hyphens.")]
    [InlineData("Cashier!", "Role name can contain only letters, digits, spaces and hyphens.")]
    [InlineData("Ünicode", "Role name can contain only letters, digits, spaces and hyphens.")]
    [InlineData("owner", "A role with this name already exists.")]
    [InlineData(" SUPERADMIN ", "A role with this name already exists.")]
    [InlineData("Staff", "A role with this name already exists.")]
    public void A_bad_name_is_reported_on_the_field_and_returns_null(string? raw, string message)
    {
        var errors = new ValidationErrors();

        Assert.Null(RoleNameRules.Validate(raw, "name", errors));
        Assert.Equal([message], errors.ToDictionary()["name"]);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~RoleNameRules"`
Expected: build FAIL (`RoleNameRules` / `RoleMessages` not defined).

- [ ] **Step 3: Implement**

`backend/src/MedicalDepot.Domain/Auth/Roles.cs` (replace the file):

```csharp
namespace MedicalDepot.Domain.Auth;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string Investor = "Investor";

    /// <summary>
    /// The four roles the system itself relies on, in the order the Roles screen lists them. They cannot be renamed or
    /// deleted. Every other role in the identity store is a custom role.
    /// </summary>
    public static readonly string[] BuiltIn = [SuperAdmin, Owner, Staff, Investor];

    /// <summary>True for the name of a built-in role (ignoring case).</summary>
    public static bool IsBuiltIn(string name) => BuiltIn.Contains(name, StringComparer.OrdinalIgnoreCase);
}
```

`backend/src/MedicalDepot.Application/Rbac/RoleMessages.cs`:

```csharp
namespace MedicalDepot.Application.Rbac;

/// <summary>The texts of the role refusals, in one place so the use cases and their tests agree.</summary>
public static class RoleMessages
{
    public const string NameTaken = "A role with this name already exists.";
    public const string BuiltInRename = "Built-in roles cannot be renamed.";
    public const string BuiltInDelete = "Built-in roles cannot be deleted.";

    /// <summary>Another administrator changed the same roles at the same moment.</summary>
    public const string Conflict = UpdateRoleMatrix.ConflictMessage;

    public static string InUse(int accounts) =>
        accounts == 1
            ? "1 account still has this role. Move it first."
            : $"{accounts} accounts still have this role. Move them first.";
}
```

`backend/src/MedicalDepot.Application/Rbac/RoleNameRules.cs`:

```csharp
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Rbac;

/// <summary>What a custom role's name may be. Uniqueness against the custom roles is checked by the use case that knows them.</summary>
public static class RoleNameRules
{
    public const int MinLength = 2;
    public const int MaxLength = 40;

    /// <summary>The trimmed name, or null after adding one error under <paramref name="field"/>.</summary>
    public static string? Validate(string? raw, string field, ValidationErrors errors)
    {
        var name = (raw ?? "").Trim();
        if (name.Length == 0)
        {
            errors.Add(field, "Role name is required.");
            return null;
        }
        if (name.Length < MinLength || name.Length > MaxLength)
        {
            errors.Add(field, $"Role name must be {MinLength} to {MaxLength} characters.");
            return null;
        }
        if (!name.All(c => char.IsAsciiLetterOrDigit(c) || c == ' ' || c == '-'))
        {
            errors.Add(field, "Role name can contain only letters, digits, spaces and hyphens.");
            return null;
        }
        if (Roles.IsBuiltIn(name))
        {
            errors.Add(field, RoleMessages.NameTaken);
            return null;
        }
        return name;
    }
}
```

Rename every `Roles.All` to `Roles.BuiltIn` in the six files listed under Modify (a plain text replacement; in `GetRoleMatrix.cs` and `UpdateRoleMatrix.cs` this is temporary, Task 3 replaces the lookups). In `RegistryTests.cs` line 28 the assertion becomes `Assert.Equal(["SuperAdmin", "Owner", "Staff", "Investor"], Roles.BuiltIn);`.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS (all suites; the existing counts plus the new `RoleNameRulesTests` cases).

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(roles): built-in role list and role-name rules

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Role operations on the identity store

**Files:**
- Modify: `backend/src/MedicalDepot.Application/Abstractions/IIdentityService.cs`
- Modify: `backend/src/MedicalDepot.Infrastructure/Identity/IdentityService.cs`
- Modify: `backend/tests/MedicalDepot.Application.Tests/UseCases/Fakes.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/RoleStoreTests.cs`

**Interfaces:**
- Consumes: `Roles.BuiltIn` (Task 1).
- Produces, on `IIdentityService`:
  - `enum RoleWrite { Done, NotFound, NameTaken }` (in `IIdentityService.cs`)
  - `Task<IReadOnlyList<string>> ListRoleNamesAsync()` (every stored role name, unordered)
  - `Task<RoleWrite> CreateRoleAsync(string name)` (`Done` or `NameTaken`)
  - `Task<RoleWrite> RenameRoleAsync(string name, string newName)` (`Done`, `NotFound`, `NameTaken`; `name` is matched ignoring case)
  - `Task<RoleWrite> DeleteRoleAsync(string name)` (`Done` or `NotFound`)
  - `Task<int> EndSessionsInRoleAsync(string name)` (changes the security stamp of every account in the role; returns how many)
  - `FakeIdentityService` gains `List<string> RoleNames` (starts with the built-in names) and `List<string> SessionsEnded`, implementing all of the above in memory.

- [ ] **Step 1: Write the failing test**

`backend/tests/MedicalDepot.Api.Tests/RoleStoreTests.cs`:

```csharp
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
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~RoleStoreTests"`
Expected: build FAIL (`RoleWrite` and the new methods do not exist).

- [ ] **Step 3: Implement**

In `IIdentityService.cs` add, above the interface:

```csharp
/// <summary>The outcome of a role write in the identity store.</summary>
public enum RoleWrite
{
    Done,
    NotFound,

    /// <summary>Another role already has that name (ignoring case).</summary>
    NameTaken,
}
```

and inside `IIdentityService`, after `CountUsersByRoleAsync`:

```csharp
    /// <summary>Every stored role name (built-in and custom), in no particular order.</summary>
    Task<IReadOnlyList<string>> ListRoleNamesAsync();

    /// <summary>Creates a role: <see cref="RoleWrite.Done"/>, or <see cref="RoleWrite.NameTaken"/> when the name exists ignoring case.</summary>
    Task<RoleWrite> CreateRoleAsync(string name);

    /// <summary>
    /// Renames the role <paramref name="name"/> (matched ignoring case). Its members keep it under the new name. A change of
    /// case only is allowed. It does not touch the role's grants or the members' sessions: the caller does both.
    /// </summary>
    Task<RoleWrite> RenameRoleAsync(string name, string newName);

    /// <summary>Deletes the role (matched ignoring case). The caller has already checked that nobody holds it.</summary>
    Task<RoleWrite> DeleteRoleAsync(string name);

    /// <summary>Changes the security stamp of every account holding the role, which ends their current sign-ins. Returns how many.</summary>
    Task<int> EndSessionsInRoleAsync(string name);
```

In `IdentityService.cs`, change the declaration to take the role manager:

```csharp
public sealed class IdentityService(UserManager<AppUser> users, RoleManager<IdentityRole> roles, AppDbContext db) : IIdentityService
```

and append before the closing brace:

```csharp
    public async Task<IReadOnlyList<string>> ListRoleNamesAsync() =>
        await roles.Roles.AsNoTracking().Select(r => r.Name!).ToListAsync();

    public async Task<RoleWrite> CreateRoleAsync(string name) =>
        (await roles.CreateAsync(new IdentityRole(name))).Succeeded ? RoleWrite.Done : RoleWrite.NameTaken;

    public async Task<RoleWrite> RenameRoleAsync(string name, string newName)
    {
        var role = await roles.FindByNameAsync(name);
        if (role is null) return RoleWrite.NotFound;

        role.Name = newName;
        // The role validator refuses a name another role holds; renaming a role to its own name in another case is fine.
        return (await roles.UpdateAsync(role)).Succeeded ? RoleWrite.Done : RoleWrite.NameTaken;
    }

    public async Task<RoleWrite> DeleteRoleAsync(string name)
    {
        var role = await roles.FindByNameAsync(name);
        if (role is null) return RoleWrite.NotFound;

        var result = await roles.DeleteAsync(role);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not delete the role: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        return RoleWrite.Done;
    }

    public async Task<int> EndSessionsInRoleAsync(string name)
    {
        var members = await users.GetUsersInRoleAsync(name);
        foreach (var member in members) await users.UpdateSecurityStampAsync(member);
        return members.Count;
    }
```

In `Fakes.cs`, inside `FakeIdentityService` add (after `CountUsersByRoleAsync`):

```csharp
    /// <summary>Every role name in the store; starts with the built-in four.</summary>
    public List<string> RoleNames { get; } = [.. Roles.BuiltIn];

    /// <summary>The roles whose members had their sessions ended, in call order.</summary>
    public List<string> SessionsEnded { get; } = [];

    public Task<IReadOnlyList<string>> ListRoleNamesAsync() => Task.FromResult<IReadOnlyList<string>>(RoleNames.ToList());

    public Task<RoleWrite> CreateRoleAsync(string name)
    {
        if (RoleNames.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase))) return Task.FromResult(RoleWrite.NameTaken);
        RoleNames.Add(name);
        return Task.FromResult(RoleWrite.Done);
    }

    public Task<RoleWrite> RenameRoleAsync(string name, string newName)
    {
        var index = RoleNames.FindIndex(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return Task.FromResult(RoleWrite.NotFound);
        if (RoleNames.Where((r, i) => i != index).Any(r => string.Equals(r, newName, StringComparison.OrdinalIgnoreCase)))
            return Task.FromResult(RoleWrite.NameTaken);

        var old = RoleNames[index];
        RoleNames[index] = newName;
        for (var i = 0; i < Users.Count; i++)
            if (Users[i].Account.Roles.Contains(old))
                Users[i] = (Users[i].Account with { Roles = Users[i].Account.Roles.Select(r => r == old ? newName : r).ToArray() }, Users[i].Password);
        return Task.FromResult(RoleWrite.Done);
    }

    public Task<RoleWrite> DeleteRoleAsync(string name)
    {
        var removed = RoleNames.RemoveAll(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(removed > 0 ? RoleWrite.Done : RoleWrite.NotFound);
    }

    public Task<int> EndSessionsInRoleAsync(string name)
    {
        SessionsEnded.Add(name);
        return Task.FromResult(Users.Count(u => u.Account.Roles.Contains(name)));
    }
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(roles): role create, rename, delete and session-end on the identity store

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 3: The matrix lists stored roles and saves custom ones

**Files:**
- Modify: `backend/src/MedicalDepot.Application/Rbac/GetRoleMatrix.cs`
- Modify: `backend/src/MedicalDepot.Application/Rbac/UpdateRoleMatrix.cs`
- Modify: `backend/tests/MedicalDepot.Api.Tests/ApiFactory.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/RolesTests.cs`

**Interfaces:**
- Consumes: `IIdentityService.ListRoleNamesAsync()`, `Roles.IsBuiltIn` (Tasks 1 and 2).
- Produces: `RoleDto(string Name, bool Locked, bool BuiltIn, string[] Permissions, int UserCount)` (new `BuiltIn` field, third position; the JSON property is `builtIn`); `GetRoleMatrix.LoadAsync` lists built-in roles first in code order, then custom roles by name (case-insensitive); `UpdateRoleMatrix` accepts any stored role; `ApiFactory.CreateCustomRoleAsync(string? name = null, params string[] permissions) : Task<string>` (arranges a custom role and its grants directly in the database, refreshes the permission cache, returns the name).

- [ ] **Step 1: Write the failing tests**

Add to `ApiFactory.cs` (new usings `using MedicalDepot.Infrastructure.Caching;`):

```csharp
    /// <summary>
    /// Arranges a custom role directly in the database, with the given grants, and refreshes the permission cache.
    /// Returns its name (a unique one unless <paramref name="name"/> is given).
    /// </summary>
    public async Task<string> CreateCustomRoleAsync(string? name = null, params string[] permissions)
    {
        _ = Server;
        name ??= "Role" + Guid.NewGuid().ToString("N")[..8];
        using var scope = Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var created = await roles.CreateAsync(new IdentityRole(name));
        if (!created.Succeeded)
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var permission in permissions)
            db.RolePermissions.Add(new RolePermission { RoleName = name, Permission = permission });
        await db.SaveChangesAsync();
        await Services.GetRequiredService<PermissionCache>().RefreshAsync(db);
        return name;
    }
```

In `RolesTests.cs`, in `List_returns_the_registry_and_the_four_roles_in_order` add after the `Locked` assertion:

```csharp
        Assert.Equal([true, true, true, true], response.Roles.Take(4).Select(r => r.BuiltIn));
```

and add these tests (new section before `// ---- live effect ----`):

```csharp
    // ---- custom roles ----

    [Fact]
    public async Task Custom_roles_are_listed_after_the_built_in_ones_by_name_and_their_modules_can_be_saved()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var zed = await factory.CreateCustomRoleAsync("Zed" + suffix);
        var abe = await factory.CreateCustomRoleAsync("abe" + suffix);

        var listed = await RolesApi.GetAsync(superAdmin);

        var names = listed.Roles.Select(r => r.Name).ToList();
        Assert.Equal([Roles.SuperAdmin, Roles.Owner, Roles.Staff, Roles.Investor], names.Take(4));
        Assert.True(names.IndexOf(abe) > 3 && names.IndexOf(abe) < names.IndexOf(zed)); // by name, ignoring case
        var custom = listed.Roles.Single(r => r.Name == zed);
        Assert.False(custom.BuiltIn);
        Assert.False(custom.Locked);
        Assert.Empty(custom.Permissions);
        Assert.Equal(0, custom.UserCount);

        var saved = await RolesApi.PutAsync(superAdmin, RolesApi.Item(zed, "products", "reports"));

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(["products", "reports"], RolesApi.Of(await saved.ReadAsAsync<RolesResponse>(), zed));
        Assert.Equal(["products", "reports"], RolesApi.Of(await RolesApi.GetAsync(superAdmin), zed));
    }

    [Fact]
    public async Task A_custom_role_cannot_hold_the_superadmin_only_modules()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var custom = await factory.CreateCustomRoleAsync();

        var errors = await SettingsApi.ErrorsAsync(await RolesApi.PutAsync(superAdmin, RolesApi.Item(custom, "products", "roles")));

        Assert.Equal([ReservedMessage], errors["roles[0].permissions"]);
    }

    [Fact]
    public async Task Saving_an_unknown_role_is_still_refused()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var errors = await SettingsApi.ErrorsAsync(await RolesApi.PutAsync(superAdmin, RolesApi.Item("NoSuchRole", "products")));

        Assert.Equal(["Role not found."], errors["roles[0].name"]);
    }

    [Fact]
    public async Task A_custom_role_with_grants_gives_its_members_access_at_once()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var custom = await factory.CreateCustomRoleAsync();
        var member = await factory.ClientAsync(custom);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/admin/products")).StatusCode);

        await RolesApi.SetAsync(superAdmin, custom, "products");

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/admin/products")).StatusCode);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~RolesTests"`
Expected: build FAIL (`BuiltIn` missing on `RoleDto`), then, after that is added, the custom-role tests FAIL (roles come from the code list).

- [ ] **Step 3: Implement**

`GetRoleMatrix.cs`: change the record and the roles projection.

```csharp
public record RoleDto(string Name, bool Locked, bool BuiltIn, string[] Permissions, int UserCount);
```

Replace the body of `LoadAsync`'s role building (everything from `var counts` to the `roles` variable) with:

```csharp
        var counts = await identity.CountUsersByRoleAsync();

        // Built-in roles first, in code order; custom roles after them, by name.
        var stored = await identity.ListRoleNamesAsync();
        var names = Roles.BuiltIn
            .Concat(stored.Where(n => !Roles.IsBuiltIn(n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var roles = names.Select(name => new RoleDto(
            name,
            Locked: name == Roles.SuperAdmin,
            BuiltIn: Roles.IsBuiltIn(name),
            Permissions: Permissions.All
                // A stored grant of a SuperAdmin-only module to another role (stale or hand-inserted) grants nothing, so it is not shown either.
                .Where(p => name == Roles.SuperAdmin || (!p.SuperAdminOnly && grants.TryGetValue(name, out var set) && set.Contains(p.Key)))
                .Select(p => p.Key).ToArray(),
            UserCount: counts.TryGetValue(name, out var count) ? count : 0));
```

(keep the `grants` line above it and the `return new RolesResponse(...)` below it unchanged).

`UpdateRoleMatrix.cs`: update the summary to "SuperAdmin cannot be changed, and no other role may hold a SuperAdmin-only module. Roles are created, renamed and deleted by CreateRole, RenameRole and DeleteRole." Before the `for` loop add `var stored = await identity.ListRoleNamesAsync();` and change the lookup:

```csharp
            var role = stored.FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(roles): the role matrix lists and saves custom roles

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Create, rename and delete role endpoints

**Files:**
- Create: `backend/src/MedicalDepot.Application/Rbac/CreateRole.cs`, `RenameRole.cs`, `DeleteRole.cs`
- Modify: `backend/src/MedicalDepot.Application/DependencyInjection.cs`
- Modify: `backend/src/MedicalDepot.Api/Endpoints/RoleEndpoints.cs`
- Modify: `backend/tests/MedicalDepot.Api.Tests/RolesTests.cs` (remove `There_are_no_create_or_delete_routes`)
- Test: `backend/tests/MedicalDepot.Api.Tests/RoleManagementTests.cs`

**Interfaces:**
- Consumes: `RoleNameRules.Validate`, `RoleMessages`, `IIdentityService` role operations, `GetRoleMatrix.LoadAsync`, `IPermissionStore.RefreshAfterWriteAsync`, `IAppDbContext.BeginTransactionAsync` (all existing or from earlier tasks).
- Produces: `CreateRole.ExecuteAsync(CreateRoleRequest) : Task<Result<RolesResponse>>`; `RenameRole.ExecuteAsync(string name, RenameRoleRequest) : Task<Result<RolesResponse>>`; `DeleteRole.ExecuteAsync(string name) : Task<Result<RolesResponse>>`; records `CreateRoleRequest(string? Name)` and `RenameRoleRequest(string? Name)`; routes `POST /api/admin/roles`, `PUT /api/admin/roles/{name}`, `DELETE /api/admin/roles/{name}`, each answering the matrix (HTTP 200).

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/RoleManagementTests.cs`:

```csharp
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Rbac;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>Creating, renaming and deleting custom roles through the API.</summary>
public class RoleManagementTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string NewName() => "Role" + Guid.NewGuid().ToString("N")[..8];

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, string name) =>
        client.PostJsonAsync(RolesApi.Url, new { name });

    private static Task<HttpResponseMessage> RenameAsync(HttpClient client, string name, string newName) =>
        client.PutJsonAsync($"{RolesApi.Url}/{Uri.EscapeDataString(name)}", new { name = newName });

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string name) =>
        client.DeleteAsync($"{RolesApi.Url}/{Uri.EscapeDataString(name)}");

    private static async Task<string> TitleAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString()!;

    private async Task<(HttpClient Client, string Username)> SignedInUserAsync(string role)
    {
        var username = await factory.CreateUserAsync(role);
        var client = factory.CreateClient();
        var login = await (await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password })).ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return (client, username);
    }

    // ---- authorization ----

    [Fact]
    public async Task Anonymous_requests_are_unauthorized()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await CreateAsync(client, "Cashier")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RenameAsync(client, "Cashier", "Teller")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeleteAsync(client, "Cashier")).StatusCode);
    }

    [Theory]
    [InlineData(Roles.Owner)]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Investor)]
    public async Task Everyone_but_the_superadmin_is_forbidden(string role)
    {
        var client = await factory.ClientAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAsync(client, NewName())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await RenameAsync(client, NewName(), NewName())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeleteAsync(client, NewName())).StatusCode);
    }

    // ---- create ----

    [Fact]
    public async Task Create_adds_a_role_with_no_modules_and_lists_it()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = NewName();

        var response = await CreateAsync(superAdmin, $"  {name} ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var role = (await response.ReadAsAsync<RolesResponse>()).Roles.Single(r => r.Name == name);
        Assert.False(role.BuiltIn);
        Assert.False(role.Locked);
        Assert.Empty(role.Permissions);
        Assert.Equal(0, role.UserCount);
        Assert.Contains(name, (await RolesApi.GetAsync(superAdmin)).Roles.Select(r => r.Name));
    }

    [Theory]
    [InlineData("", "Role name is required.")]
    [InlineData("   ", "Role name is required.")]
    [InlineData("A", "Role name must be 2 to 40 characters.")]
    [InlineData("Abcdefghijklmnopqrstuvwxyzabcdefghijklmno", "Role name must be 2 to 40 characters.")]
    [InlineData("Cash_ier", "Role name can contain only letters, digits, spaces and hyphens.")]
    [InlineData("owner", "A role with this name already exists.")]
    [InlineData("SUPERADMIN", "A role with this name already exists.")]
    public async Task Create_validates_the_name(string name, string message)
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var response = await CreateAsync(superAdmin, name);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([message], (await SettingsApi.ErrorsAsync(response))["name"]);
    }

    [Fact]
    public async Task Create_refuses_a_name_that_exists_ignoring_case()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = NewName();
        Assert.Equal(HttpStatusCode.OK, (await CreateAsync(superAdmin, name)).StatusCode);

        var response = await CreateAsync(superAdmin, name.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([RoleMessages.NameTaken], (await SettingsApi.ErrorsAsync(response))["name"]);
    }

    // ---- rename ----

    [Fact]
    public async Task Rename_moves_the_grants_and_signs_the_members_out_once()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = await factory.CreateCustomRoleAsync(null, "products");
        var renamed = NewName();
        var (member, username) = await SignedInUserAsync(name);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/admin/products")).StatusCode);

        var response = await RenameAsync(superAdmin, name, renamed);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var matrix = await response.ReadAsAsync<RolesResponse>();
        Assert.DoesNotContain(name, matrix.Roles.Select(r => r.Name));
        var role = matrix.Roles.Single(r => r.Name == renamed);
        Assert.Equal(["products"], role.Permissions);
        Assert.Equal(1, role.UserCount);
        Assert.Equal(0, await factory.WithDbAsync(db => db.RolePermissions.CountAsync(r => r.RoleName == name)));

        // The old token carried the old name, so the session ended; a new sign-in has the same access under the new name.
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/auth/me")).StatusCode);
        var again = factory.CreateClient();
        var login = await (await again.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password })).ReadAsAsync<LoginResponse>();
        Assert.Equal([renamed], login.Roles);
        again.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/admin/products")).StatusCode);
    }

    [Fact]
    public async Task Rename_refuses_a_built_in_role_an_unknown_role_and_a_bad_or_taken_name()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = await factory.CreateCustomRoleAsync();
        var other = await factory.CreateCustomRoleAsync();

        var builtIn = await RenameAsync(superAdmin, Roles.Staff, NewName());
        Assert.Equal(HttpStatusCode.BadRequest, builtIn.StatusCode);
        Assert.Equal([RoleMessages.BuiltInRename], (await SettingsApi.ErrorsAsync(builtIn))["name"]);

        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(superAdmin, NewName(), NewName())).StatusCode);

        var taken = await RenameAsync(superAdmin, name, other.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Equal([RoleMessages.NameTaken], (await SettingsApi.ErrorsAsync(taken))["name"]);

        var toBuiltIn = await RenameAsync(superAdmin, name, "owner");
        Assert.Equal(HttpStatusCode.BadRequest, toBuiltIn.StatusCode);

        var blank = await RenameAsync(superAdmin, name, " ");
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(["Role name is required."], (await SettingsApi.ErrorsAsync(blank))["name"]);
    }

    [Fact]
    public async Task Renaming_to_the_same_name_changes_nothing_and_a_case_change_is_allowed()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = await factory.CreateCustomRoleAsync(null, "products");
        var (member, _) = await SignedInUserAsync(name);

        Assert.Equal(HttpStatusCode.OK, (await RenameAsync(superAdmin, name, name)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/auth/me")).StatusCode); // not signed out

        var upper = name.ToUpperInvariant();
        var response = await RenameAsync(superAdmin, name, upper);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["products"], RolesApi.Of(await response.ReadAsAsync<RolesResponse>(), upper));
    }

    // ---- delete ----

    [Fact]
    public async Task Delete_removes_the_role_and_its_grants()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = await factory.CreateCustomRoleAsync(null, "products", "inquiries");

        var response = await DeleteAsync(superAdmin, name);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(name, (await response.ReadAsAsync<RolesResponse>()).Roles.Select(r => r.Name));
        Assert.Equal(0, await factory.WithDbAsync(db => db.RolePermissions.CountAsync(r => r.RoleName == name)));

        // A role created again under the same name starts empty: nothing of the old grants survives, not even in the cache.
        var again = await CreateAsync(superAdmin, name);
        Assert.Empty(RolesApi.Of(await again.ReadAsAsync<RolesResponse>(), name));
    }

    [Fact]
    public async Task Delete_is_refused_while_accounts_hold_the_role()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var name = await factory.CreateCustomRoleAsync();
        await factory.CreateUserAsync(name);

        var one = await DeleteAsync(superAdmin, name);
        Assert.Equal(HttpStatusCode.Conflict, one.StatusCode);
        Assert.Equal("1 account still has this role. Move it first.", await TitleAsync(one));

        await factory.CreateUserAsync(name);
        var two = await DeleteAsync(superAdmin, name);
        Assert.Equal(HttpStatusCode.Conflict, two.StatusCode);
        Assert.Equal("2 accounts still have this role. Move them first.", await TitleAsync(two));
        Assert.Contains(name, (await RolesApi.GetAsync(superAdmin)).Roles.Select(r => r.Name));
    }

    [Fact]
    public async Task Delete_refuses_a_built_in_role_and_an_unknown_role()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var builtIn = await DeleteAsync(superAdmin, Roles.Investor);
        Assert.Equal(HttpStatusCode.BadRequest, builtIn.StatusCode);
        Assert.Equal([RoleMessages.BuiltInDelete], (await SettingsApi.ErrorsAsync(builtIn))["name"]);

        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(superAdmin, NewName())).StatusCode);
        Assert.Contains(Roles.Investor, (await RolesApi.GetAsync(superAdmin)).Roles.Select(r => r.Name));
    }
}
```

In `RolesTests.cs` delete the test `There_are_no_create_or_delete_routes` (lines 70 to 80), including its `// ---- list ----` neighbour spacing left intact.

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~RoleManagementTests"`
Expected: FAIL (404/405 for the new routes).

- [ ] **Step 3: Implement**

`backend/src/MedicalDepot.Application/Rbac/CreateRole.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Rbac;

public record CreateRoleRequest(string? Name);

/// <summary>Creates a custom role with no modules. The name is checked against every existing role, ignoring case.</summary>
public sealed class CreateRole(IAppDbContext db, IIdentityService identity)
{
    public async Task<Result<RolesResponse>> ExecuteAsync(CreateRoleRequest request)
    {
        var errors = new ValidationErrors();
        var name = RoleNameRules.Validate(request.Name, "name", errors);
        if (name is null) return errors;

        var existing = await identity.ListRoleNamesAsync();
        if (existing.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase)))
            return errors.Add("name", RoleMessages.NameTaken);

        try
        {
            if (await identity.CreateRoleAsync(name) == RoleWrite.NameTaken)
                return errors.Add("name", RoleMessages.NameTaken);
        }
        catch (Exception ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<RolesResponse>.Conflict(RoleMessages.Conflict);
        }

        return await GetRoleMatrix.LoadAsync(db, identity);
    }
}
```

`backend/src/MedicalDepot.Application/Rbac/RenameRole.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Rbac;

public record RenameRoleRequest(string? Name);

/// <summary>
/// Renames a custom role. The role, its grants and the end of its members' sessions are saved together or not at all: the
/// login token carries the role name, so without ending the sessions a renamed role's members would silently lose all access.
/// </summary>
public sealed class RenameRole(IAppDbContext db, IIdentityService identity, IPermissionStore permissions, ILogger<RenameRole> logger)
{
    public async Task<Result<RolesResponse>> ExecuteAsync(string name, RenameRoleRequest request)
    {
        var existing = await identity.ListRoleNamesAsync();
        var current = existing.FirstOrDefault(r => string.Equals(r, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (current is null) return Result<RolesResponse>.NotFound();

        var errors = new ValidationErrors();
        if (Roles.IsBuiltIn(current)) return errors.Add("name", RoleMessages.BuiltInRename);

        var newName = RoleNameRules.Validate(request.Name, "name", errors);
        if (newName is null) return errors;
        if (newName == current) return await GetRoleMatrix.LoadAsync(db, identity); // nothing to change, nobody is signed out

        var taken = existing.Any(r =>
            string.Equals(r, newName, StringComparison.OrdinalIgnoreCase) && !string.Equals(r, current, StringComparison.OrdinalIgnoreCase));
        if (taken) return errors.Add("name", RoleMessages.NameTaken);

        try
        {
            await using var transaction = await db.BeginTransactionAsync();
            switch (await identity.RenameRoleAsync(current, newName))
            {
                case RoleWrite.NotFound:
                    return Result<RolesResponse>.NotFound();
                case RoleWrite.NameTaken:
                    return errors.Add("name", RoleMessages.NameTaken);
            }

            // The grants are keyed by role name, so a rename replaces each row.
            var grants = await db.RolePermissions.Where(r => r.RoleName == current).ToListAsync();
            db.RolePermissions.RemoveRange(grants);
            db.RolePermissions.AddRange(grants.Select(g => new RolePermission { RoleName = newName, Permission = g.Permission }));
            await db.SaveChangesAsync();

            await identity.EndSessionsInRoleAsync(newName);
            await transaction.CommitAsync();
        }
        catch (Exception ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<RolesResponse>.Conflict(RoleMessages.Conflict);
        }

        await permissions.RefreshAfterWriteAsync(db, logger);
        return await GetRoleMatrix.LoadAsync(db, identity);
    }
}
```

`backend/src/MedicalDepot.Application/Rbac/DeleteRole.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicalDepot.Application.Rbac;

/// <summary>
/// Deletes a custom role and its grants, only when no account holds it (accounts are never moved implicitly). With tens of
/// accounts, a person given the role in the instant between the count and the delete is an accepted limit.
/// </summary>
public sealed class DeleteRole(IAppDbContext db, IIdentityService identity, IPermissionStore permissions, ILogger<DeleteRole> logger)
{
    public async Task<Result<RolesResponse>> ExecuteAsync(string name)
    {
        var existing = await identity.ListRoleNamesAsync();
        var current = existing.FirstOrDefault(r => string.Equals(r, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (current is null) return Result<RolesResponse>.NotFound();

        if (Roles.IsBuiltIn(current)) return new ValidationErrors().Add("name", RoleMessages.BuiltInDelete);

        var counts = await identity.CountUsersByRoleAsync();
        if (counts.TryGetValue(current, out var accounts) && accounts > 0)
            return Result<RolesResponse>.Conflict(RoleMessages.InUse(accounts));

        try
        {
            await using var transaction = await db.BeginTransactionAsync();
            if (await identity.DeleteRoleAsync(current) == RoleWrite.NotFound) return Result<RolesResponse>.NotFound();

            db.RolePermissions.RemoveRange(await db.RolePermissions.Where(r => r.RoleName == current).ToListAsync());
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception ex) when (DbErrors.IsLostRace(ex))
        {
            return Result<RolesResponse>.Conflict(RoleMessages.Conflict);
        }

        await permissions.RefreshAfterWriteAsync(db, logger);
        return await GetRoleMatrix.LoadAsync(db, identity);
    }
}
```

`DependencyInjection.cs` (Application), in the `// Roles` block:

```csharp
        services.AddScoped<CreateRole>();
        services.AddScoped<RenameRole>();
        services.AddScoped<DeleteRole>();
```

`RoleEndpoints.cs`: replace the comment above `MapRoles` and the group body, and add handlers:

```csharp
    public static IEndpointRouteBuilder MapRoles(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/roles").RequirePermission(Permissions.Roles);
        group.MapGet("/", List);
        group.MapPut("/", Update);
        group.MapPost("/", Create);
        group.MapPut("/{name}", Rename);
        group.MapDelete("/{name}", Delete);
        return app;
    }

    private static async Task<IResult> Create(CreateRoleRequest request, CreateRole createRole) =>
        (await createRole.ExecuteAsync(request)).ToOk();

    private static async Task<IResult> Rename(string name, RenameRoleRequest request, RenameRole renameRole) =>
        (await renameRole.ExecuteAsync(name, request)).ToOk();

    private static async Task<IResult> Delete(string name, DeleteRole deleteRole) =>
        (await deleteRole.ExecuteAsync(name)).ToOk();
```

(drop the old "There are deliberately no create/delete routes" comment; keep `List`, `Update` and `IsLostRace` as they are).

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(roles): create, rename and delete custom roles

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 5: The escalation limit on managing accounts

**Files:**
- Modify: `backend/src/MedicalDepot.Application/Users/UserPolicy.cs`
- Modify: `backend/src/MedicalDepot.Application/Users/ListUsers.cs`, `UpdateUser.cs`, `ResetUserPassword.cs`, `UnlockUser.cs`
- Modify: `backend/tests/MedicalDepot.Application.Tests/UseCases/Fakes.cs`, `UserManagementUseCaseTests.cs`, `AuthAndUserUseCaseTests.cs` (constructor changes only in this task)
- Test: `backend/tests/MedicalDepot.Application.Tests/UseCases/UserEscalationTests.cs`, `backend/tests/MedicalDepot.Api.Tests/UserEscalationApiTests.cs`

**Interfaces:**
- Consumes: `IPermissionStore.For(IEnumerable<string> roles) : string[]`, `Roles.IsBuiltIn` (existing / Task 1).
- Produces:
  - `UserPolicy.WithinAccess(CurrentUser caller, string role, IPermissionStore permissions) : bool` (true for a SuperAdmin caller, otherwise true when every module the role holds is one the caller holds; an empty role always qualifies)
  - `UserPolicy.CanManage(CurrentUser caller, UserAccount target, IPermissionStore permissions) : bool` (replaces the 2-argument version)
  - `UserPolicy.RefusalReason(CurrentUser caller, UserAccount target) : string` (unchanged signature; gains the text `That account has more access than you.` as the last case)
  - `UserDto.From(UserAccount user, CurrentUser caller, IPermissionStore permissions)`
  - constructors: `ListUsers(IIdentityService, IPermissionStore)`, `UpdateUser(IIdentityService, IPermissionStore)`, `ResetUserPassword(IIdentityService, IPermissionStore)`, `UnlockUser(IIdentityService, IPermissionStore)`
  - test helper `TestGrants.Defaults(Dictionary<string, string[]>? extra = null) : FakePermissionStore` in `Fakes.cs`

- [ ] **Step 1: Write the failing tests**

Add to `Fakes.cs`:

```csharp
/// <summary>The default grants of the editable built-in roles, plus any extra roles a test needs.</summary>
internal static class TestGrants
{
    public static FakePermissionStore Defaults(Dictionary<string, string[]>? extra = null)
    {
        var grants = new Dictionary<string, string[]>
        {
            [Roles.Owner] = [Permissions.Dashboard, Permissions.Products, Permissions.Inquiries, Permissions.Reports, Permissions.Users],
            [Roles.Staff] = [Permissions.Products, Permissions.Inquiries],
            [Roles.Investor] = [Permissions.Dashboard, Permissions.Reports],
        };
        if (extra is not null)
            foreach (var (role, held) in extra) grants[role] = held;
        return new FakePermissionStore(grants);
    }
}
```

`backend/tests/MedicalDepot.Application.Tests/UseCases/UserEscalationTests.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Tests.UseCases;

/// <summary>A Users-module holder manages an account on a custom role only within their own access.</summary>
public class UserEscalationTests
{
    private static readonly CurrentUser Clerk = new("clerk-id", "clerk", "Clerk", ["Clerk"]);
    private static readonly CurrentUser Owner = new("owner-id", "owner", "Owner", [Roles.Owner]);
    private static readonly CurrentUser Root = new("root-id", "root", "Root", [Roles.SuperAdmin]);

    private readonly FakeIdentityService _identity = new();
    private readonly FakePermissionStore _permissions = TestGrants.Defaults(new()
    {
        ["Clerk"] = [Permissions.Products, Permissions.Users],
        ["Helper"] = [Permissions.Products],
        ["Boss"] = [Permissions.Products, Permissions.Reports],
        ["Nobody"] = [],
    });

    public UserEscalationTests()
    {
        _identity.RoleNames.AddRange(["Clerk", "Helper", "Boss", "Nobody"]);
        _identity.Users.Add((new UserAccount("clerk-id", "clerk", "Clerk", ["Clerk"]), "x"));
        _identity.Users.Add((new UserAccount("owner-id", "owner", "Owner", [Roles.Owner]), "x"));
        _identity.Users.Add((new UserAccount("root-id", "root", "Root", [Roles.SuperAdmin]), "x"));
        _identity.Users.Add((new UserAccount("helper-id", "helen", "Helen Helper", ["Helper"]), "x"));
        _identity.Users.Add((new UserAccount("boss-id", "bob", "Bob Boss", ["Boss"]), "x"));
        _identity.Users.Add((new UserAccount("nobody-id", "nia", "Nia Nobody", ["Nobody"]), "x"));
        _identity.Users.Add((new UserAccount("staff-id", "sam", "Sam Staff", [Roles.Staff]), "x"));
        _identity.Users.Add((new UserAccount("investor-id", "ivy", "Ivy Investor", [Roles.Investor]), "x"));
    }

    private async Task<Dictionary<string, bool>> CanManageAsync(CurrentUser caller) =>
        (await new ListUsers(_identity, _permissions).ExecuteAsync(caller)).Value.ToDictionary(u => u.Username, u => u.CanManage);

    [Fact]
    public async Task A_users_holder_manages_custom_roles_inside_their_own_access_only()
    {
        var asClerk = await CanManageAsync(Clerk);

        Assert.True(asClerk["helen"]);   // products is one of the clerk's modules
        Assert.True(asClerk["nia"]);     // a role with no modules is always inside
        Assert.False(asClerk["bob"]);    // reports is not a clerk module
        Assert.True(asClerk["sam"]);     // built-in Staff and Investor are unchanged
        Assert.True(asClerk["ivy"]);
        Assert.False(asClerk["owner"]);  // Owner stays SuperAdmin-only
        Assert.False(asClerk["clerk"]);  // yourself
    }

    [Fact]
    public async Task The_owner_holds_every_module_those_roles_use_and_a_superadmin_is_unrestricted()
    {
        var asOwner = await CanManageAsync(Owner);
        var asRoot = await CanManageAsync(Root);

        Assert.True(asOwner["bob"]);
        Assert.True(asOwner["helen"]);
        Assert.True(asRoot["bob"]);
    }

    [Fact]
    public async Task Editing_or_resetting_an_account_beyond_your_access_is_forbidden_with_a_reason()
    {
        var update = await new UpdateUser(_identity, _permissions).ExecuteAsync("boss-id", new UpdateUserRequest("Bob", "Boss", false), Clerk);
        var reset = await new ResetUserPassword(_identity, _permissions).ExecuteAsync("boss-id", new ResetUserPasswordRequest("Passw0rd!"), Clerk);

        Assert.Equal(ResultKind.Forbidden, update.Kind);
        Assert.Equal("That account has more access than you.", update.Message);
        Assert.Equal(ResultKind.Forbidden, reset.Kind);
        Assert.Empty(_identity.PasswordResets);
    }

    [Fact]
    public async Task The_account_beyond_your_access_stays_visible_in_the_list()
    {
        var users = (await new ListUsers(_identity, _permissions).ExecuteAsync(Clerk)).Value;

        Assert.Contains(users, u => u.Username == "bob");
    }
}
```

`backend/tests/MedicalDepot.Api.Tests/UserEscalationApiTests.cs`:

```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class UserEscalationApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<UserDto> FindAsync(HttpClient client, string username) =>
        (await (await client.GetAsync("/api/admin/users")).ReadAsAsync<List<UserDto>>()).Single(u => u.Username == username);

    [Fact]
    public async Task An_account_on_a_role_with_more_access_than_the_caller_cannot_be_managed()
    {
        var clerkRole = await factory.CreateCustomRoleAsync(null, "users", "products");
        var bossRole = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var helperRole = await factory.CreateCustomRoleAsync(null, "products");
        var clerk = await factory.ClientAsync(clerkRole);
        var boss = await factory.CreateUserAsync(bossRole);
        var helper = await factory.CreateUserAsync(helperRole);

        var bossAccount = await FindAsync(clerk, boss);
        var helperAccount = await FindAsync(clerk, helper);

        Assert.False(bossAccount.CanManage);
        Assert.True(helperAccount.CanManage);

        var update = await clerk.PutJsonAsync($"/api/admin/users/{bossAccount.Id}", new UpdateUserRequest("Bob", bossRole, false));
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal("That account has more access than you.", (await update.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden,
            (await clerk.PostJsonAsync($"/api/admin/users/{bossAccount.Id}/password", new ResetUserPasswordRequest("Brand-new-1!"))).StatusCode);

        var owner = await factory.ClientAsync(Roles.Owner);
        Assert.True((await FindAsync(owner, boss)).CanManage); // the owner holds every module the boss role uses
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~Escalation"`
Expected: build FAIL (constructors take one argument).

- [ ] **Step 3: Implement**

`UserPolicy.cs`: replace `AssignableRoles`, `CanManage` and `RefusalReason`:

```csharp
    public const string BeyondAccessReason = "That account has more access than you.";

    /// <summary>
    /// True for a SuperAdmin caller, and otherwise when every module <paramref name="role"/> holds is a module the caller
    /// holds (a role with no modules always qualifies). This is what stops someone with the Users module from handing out,
    /// or taking over accounts with, more access than their own.
    /// </summary>
    public static bool WithinAccess(CurrentUser caller, string role, IPermissionStore permissions)
    {
        if (caller.Roles.Contains(Roles.SuperAdmin)) return true;
        var mine = permissions.For(caller.Roles);
        return permissions.For([role]).All(mine.Contains);
    }

    /// <summary>
    /// Anyone with the Users module manages Staff and Investor accounts, and accounts on a custom role that is within their own
    /// access. Owner accounts are managed by a SuperAdmin only. SuperAdmin accounts are never changed through the API, and
    /// nobody manages their own account here (it could lock them out).
    /// </summary>
    public static bool CanManage(CurrentUser caller, UserAccount target, IPermissionStore permissions)
    {
        if (target.Id == caller.Id) return false;
        if (target.Roles.Contains(Roles.SuperAdmin)) return false;
        if (target.Roles.Contains(Roles.Owner)) return caller.Roles.Contains(Roles.SuperAdmin);
        return target.Roles.All(role => Roles.IsBuiltIn(role) || WithinAccess(caller, role, permissions));
    }

    /// <summary>The reason <see cref="CanManage"/> is false, for the 403 message.</summary>
    public static string RefusalReason(CurrentUser caller, UserAccount target) =>
        target.Id == caller.Id ? "You cannot change your own account here."
        : target.Roles.Contains(Roles.SuperAdmin) ? "SuperAdmin accounts cannot be changed here."
        : target.Roles.Contains(Roles.Owner) ? "Only a SuperAdmin can manage Owner accounts."
        : BeyondAccessReason;
```

Delete the old `AssignableRoles` array (Task 6 re-adds a computed version) and temporarily make `UpdateUser` use `[Roles.Staff, Roles.Investor]` where it referenced `UserPolicy.AssignableRoles` so the build holds until Task 6:

```csharp
        else if (!new[] { Roles.Staff, Roles.Investor }.Contains(request.Role))
```

`ListUsers.cs`: `UserDto.From(UserAccount user, CurrentUser caller, IPermissionStore permissions)` calls `UserPolicy.CanManage(caller, user, permissions)`; `public sealed class ListUsers(IIdentityService identity, IPermissionStore permissions)` passes `permissions` to `From`.

`UpdateUser`, `ResetUserPassword`, `UnlockUser`: add `IPermissionStore permissions` as the second constructor parameter; pass it to `UserPolicy.CanManage(caller, target, permissions)` and `UserDto.From(updated, caller, permissions)` (UnlockUser only calls `From`).

Existing tests: in `UserManagementUseCaseTests.cs` and `AuthAndUserUseCaseTests.cs` (`UserUseCaseTests`) add `private readonly FakePermissionStore _permissions = TestGrants.Defaults();` and change every `new ListUsers(_identity)`, `new UpdateUser(_identity)`, `new ResetUserPassword(_identity)`, `new UnlockUser(_identity)` to pass `_permissions` as the second argument. `CreateUser` is untouched in this task.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(users): limit managing custom-role accounts to the caller's own access

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 6: Assignable roles for the Users forms

**Files:**
- Create: `backend/src/MedicalDepot.Application/Users/GetAssignableRoles.cs`
- Modify: `backend/src/MedicalDepot.Application/Users/UserPolicy.cs`, `CreateUser.cs`, `UpdateUser.cs`
- Modify: `backend/src/MedicalDepot.Application/DependencyInjection.cs`, `backend/src/MedicalDepot.Api/Endpoints/UserEndpoints.cs`
- Modify (message and constructor changes): `backend/tests/MedicalDepot.Application.Tests/UseCases/AuthAndUserUseCaseTests.cs`, `UserManagementUseCaseTests.cs`
- Test: `backend/tests/MedicalDepot.Application.Tests/UseCases/AssignableRolesTests.cs`, `backend/tests/MedicalDepot.Api.Tests/UserRolesApiTests.cs`

**Interfaces:**
- Consumes: `UserPolicy.WithinAccess`, `IIdentityService.ListRoleNamesAsync` (Tasks 2 and 5).
- Produces:
  - `UserPolicy.AssignableRoles(CurrentUser caller, IEnumerable<string> roleNames, IPermissionStore permissions) : string[]` (Staff, Investor, then every custom role in `roleNames` that is within the caller's access, by name ignoring case)
  - `UserPolicy.RoleUnavailableMessage = "That role is not available to you."`
  - `GetAssignableRoles.ExecuteAsync(CurrentUser caller) : Task<Result<string[]>>`
  - route `GET /api/admin/users/roles` (guarded by the Users module) answering a JSON array of role names
  - `CreateUser(IIdentityService, IPermissionStore)` with `ExecuteAsync(CreateUserRequest request, CurrentUser caller)`; `UpdateUser` validates the role against the assignable list

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Application.Tests/UseCases/AssignableRolesTests.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Application.Tests.UseCases;

public class AssignableRolesTests
{
    private static readonly CurrentUser Clerk = new("clerk-id", "clerk", "Clerk", ["Clerk"]);
    private static readonly CurrentUser Owner = new("owner-id", "owner", "Owner", [Roles.Owner]);
    private static readonly CurrentUser Root = new("root-id", "root", "Root", [Roles.SuperAdmin]);

    private readonly FakeIdentityService _identity = new();
    private readonly FakePermissionStore _permissions = TestGrants.Defaults(new()
    {
        ["Clerk"] = [Permissions.Products, Permissions.Users],
        ["Helper"] = [Permissions.Products],
        ["Boss"] = [Permissions.Products, Permissions.Reports],
        ["Nobody"] = [],
    });

    public AssignableRolesTests()
    {
        _identity.RoleNames.AddRange(["Clerk", "Helper", "Boss", "Nobody"]);
        _identity.Users.Add((new UserAccount("staff-id", "sam", "Sam Staff", [Roles.Staff]), "x"));
    }

    private async Task<string[]> ListAsync(CurrentUser caller) =>
        (await new GetAssignableRoles(_identity, _permissions).ExecuteAsync(caller)).Value;

    [Fact]
    public async Task A_clerk_may_give_staff_investor_and_the_custom_roles_inside_their_access()
    {
        Assert.Equal([Roles.Staff, Roles.Investor, "Clerk", "Helper", "Nobody"], await ListAsync(Clerk));
    }

    [Fact]
    public async Task The_owner_may_give_every_custom_role_those_modules_allow_and_a_superadmin_every_one()
    {
        Assert.Equal([Roles.Staff, Roles.Investor, "Boss", "Clerk", "Helper", "Nobody"], await ListAsync(Owner));
        Assert.Equal([Roles.Staff, Roles.Investor, "Boss", "Clerk", "Helper", "Nobody"], await ListAsync(Root));
    }

    [Theory]
    [InlineData("Boss")]
    [InlineData("Owner")]
    [InlineData("SuperAdmin")]
    [InlineData("NoSuchRole")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Creating_an_account_with_a_role_outside_the_list_is_refused(string? role)
    {
        var result = await new CreateUser(_identity, _permissions)
            .ExecuteAsync(new CreateUserRequest("new", "New User", "Passw0rd!", role!), Clerk);

        Assert.Equal(["That role is not available to you."], result.Errors.ToDictionary()["role"]);
        Assert.Single(_identity.Users); // only Sam
    }

    [Fact]
    public async Task Creating_an_account_with_a_custom_role_inside_the_access_works()
    {
        var result = await new CreateUser(_identity, _permissions)
            .ExecuteAsync(new CreateUserRequest("hal", "Hal Helper", "Passw0rd!", "Helper"), Clerk);

        Assert.True(result.IsSuccess);
        Assert.Equal(["Helper"], result.Value.Roles);
    }

    [Fact]
    public async Task Moving_an_account_to_a_role_outside_the_list_is_refused_and_inside_it_works()
    {
        var refused = await new UpdateUser(_identity, _permissions).ExecuteAsync("staff-id", new UpdateUserRequest("Sam", "Boss", true), Clerk);
        var allowed = await new UpdateUser(_identity, _permissions).ExecuteAsync("staff-id", new UpdateUserRequest("Sam", "Helper", true), Clerk);

        Assert.Equal(ResultKind.Invalid, refused.Kind);
        Assert.Equal(["That role is not available to you."], refused.Errors.ToDictionary()["role"]);
        Assert.True(allowed.IsSuccess);
        Assert.Equal(["Helper"], allowed.Value.Roles);
    }
}
```

`backend/tests/MedicalDepot.Api.Tests/UserRolesApiTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Application.Users;
using MedicalDepot.Domain.Auth;

namespace MedicalDepot.Api.Tests;

public class UserRolesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/users/roles";

    private static async Task<string[]> NamesAsync(HttpClient client) => await (await client.GetAsync(Url)).ReadAsAsync<string[]>();

    [Fact]
    public async Task The_list_needs_the_users_module()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task The_owner_is_offered_staff_investor_and_every_custom_role_within_their_modules()
    {
        var inside = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var outside = await factory.CreateCustomRoleAsync(null, "products", "system_config"); // a stale grant: it grants nothing, so it never counts
        var owner = await factory.ClientAsync(Roles.Owner);

        var names = await NamesAsync(owner);

        Assert.Equal([Roles.Staff, Roles.Investor], names.Take(2));
        Assert.Contains(inside, names);
        Assert.Contains(outside, names);
        Assert.DoesNotContain(Roles.Owner, names);
        Assert.DoesNotContain(Roles.SuperAdmin, names);
    }

    [Fact]
    public async Task A_role_beyond_the_callers_modules_is_not_offered_and_cannot_be_given()
    {
        var clerkRole = await factory.CreateCustomRoleAsync(null, "users", "products");
        var bossRole = await factory.CreateCustomRoleAsync(null, "products", "reports");
        var clerk = await factory.ClientAsync(clerkRole);

        var names = await NamesAsync(clerk);

        Assert.Contains(clerkRole, names);
        Assert.DoesNotContain(bossRole, names);
        var refused = await clerk.PostJsonAsync("/api/admin/users",
            new CreateUserRequest("boss" + Guid.NewGuid().ToString("N")[..8], "Bob Boss", "Passw0rd!test", bossRole));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(["That role is not available to you."], (await SettingsApi.ErrorsAsync(refused))["role"]);

        var owner = await factory.ClientAsync(Roles.Owner);
        var created = await owner.PostJsonAsync("/api/admin/users",
            new CreateUserRequest("boss" + Guid.NewGuid().ToString("N")[..8], "Bob Boss", "Passw0rd!test", bossRole));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/MedicalDepot.slnx --filter "FullyQualifiedName~AssignableRoles|FullyQualifiedName~UserRolesApi"`
Expected: build FAIL (`GetAssignableRoles` not defined, `CreateUser` takes one argument).

- [ ] **Step 3: Implement**

`UserPolicy.cs`: add

```csharp
    public const string RoleUnavailableMessage = "That role is not available to you.";

    /// <summary>
    /// The roles the caller may give to an account: Staff and Investor (every Users-module holder, as always), then each custom
    /// role within the caller's own access, by name. Owner and SuperAdmin are never assignable through the API.
    /// </summary>
    public static string[] AssignableRoles(CurrentUser caller, IEnumerable<string> roleNames, IPermissionStore permissions) =>
        new[] { Roles.Staff, Roles.Investor }
            .Concat(roleNames
                .Where(name => !Roles.IsBuiltIn(name) && WithinAccess(caller, name, permissions))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
            .ToArray();
```

`GetAssignableRoles.cs`:

```csharp
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Users;

/// <summary>The role names the Add and Edit user forms offer this caller.</summary>
public sealed class GetAssignableRoles(IIdentityService identity, IPermissionStore permissions)
{
    public async Task<Result<string[]>> ExecuteAsync(CurrentUser caller) =>
        UserPolicy.AssignableRoles(caller, await identity.ListRoleNamesAsync(), permissions);
}
```

`CreateUser.cs`: constructor `CreateUser(IIdentityService identity, IPermissionStore permissions)`; delete the private `AssignableRoles` array; `ExecuteAsync(CreateUserRequest request, CurrentUser caller)`; replace the role check with:

```csharp
        var assignable = UserPolicy.AssignableRoles(caller, await identity.ListRoleNamesAsync(), permissions);
        if (request.Role is null || !assignable.Contains(request.Role)) errors.Add("role", UserPolicy.RoleUnavailableMessage);
```

and update the summary to "Creates an account with a role the caller may assign (Staff, Investor, or a custom role within their own access)."

`UpdateUser.cs`: change the non-Owner branch to

```csharp
        else
        {
            var assignable = UserPolicy.AssignableRoles(caller, await identity.ListRoleNamesAsync(), permissions);
            if (!assignable.Contains(request.Role)) errors.Add("role", UserPolicy.RoleUnavailableMessage);
        }
```

and the summary to "Changes an account's name, role (to one the caller may assign) and whether it can sign in."

`DependencyInjection.cs` (Application) `// Users` block: `services.AddScoped<GetAssignableRoles>();`.

`UserEndpoints.cs`: add `group.MapGet("/roles", AssignableRoles);` and

```csharp
    private static async Task<IResult> AssignableRoles(ClaimsPrincipal caller, GetAssignableRoles getAssignableRoles) =>
        (await getAssignableRoles.ExecuteAsync(caller.ToCurrentUser())).ToOk();
```

and make `Create` take the caller:

```csharp
    private static async Task<IResult> Create(CreateUserRequest request, ClaimsPrincipal caller, CreateUser createUser) =>
        (await createUser.ExecuteAsync(request, caller.ToCurrentUser())).ToCreated(user => $"/api/admin/users/{user.Id}");
```

Existing tests to update in `AuthAndUserUseCaseTests.cs` (`UserUseCaseTests`): add `_permissions` (`TestGrants.Defaults()`), a field `private static readonly CurrentUser Owner = new("owner-id", "owner", "Owner", [Roles.Owner]);`, build `new CreateUser(_identity, _permissions)` and call `.ExecuteAsync(request, Owner)`; the theory `Only_staff_and_investor_accounts_can_be_created` now expects `["That role is not available to you."]`. In `UserManagementUseCaseTests.cs` the `An_update_is_validated` theory still expects key `role`.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(users): offer and enforce the roles a caller may assign

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 7: Roles page: types, API and the Add role dialog

**Files:**
- Modify: `frontend/src/features/auth/types.ts`, `frontend/src/features/roles/types.ts`, `frontend/src/features/roles/api.ts`, `frontend/src/shared/test/fixtures.ts`, `frontend/src/features/roles/RolesPage.tsx`, `frontend/src/shared/styles/global.css`
- Create: `frontend/src/features/roles/RoleNameModal.tsx`
- Test: `frontend/src/features/roles/RolesPage.test.tsx`

**Interfaces:**
- Consumes: backend routes from Task 4 (`POST /api/admin/roles` answering the matrix).
- Produces: `Role` becomes `string`; `RoleAccess.builtIn: boolean`; `rolesApi.createRole(name) / renameRole(name, newName) / deleteRole(name)` (all answer `RolesMatrix`); `customRole(name, overrides?)` fixture builder in `shared/test/fixtures.ts`; `RoleNameModal` props `{ title: string; submitLabel: string; initialName: string; notice?: string; returnFocusTo: RefObject<HTMLElement | null>; onClose: () => void; save: (name: string) => Promise<RolesMatrix>; onSaved: (matrix: RolesMatrix) => void }`; RolesPage state `dialog`, `canChangeRoles`, `onRolesChanged(matrix, message)`, and `LayoutProps` fields `canChange`, `onRename`, `onDelete` (used by Task 8).

- [ ] **Step 1: Write the failing tests**

In `RolesPage.test.tsx` add the import `import { customRole, rolesMatrix } from '@/shared/test/fixtures'` (replacing the `rolesMatrix` import) and these tests at the end of the file:

```tsx
const CREATE = 'POST /api/admin/roles'

describe('RolesPage add role', () => {
  it('adds a role and shows it as a new column with nothing ticked', async () => {
    const server = rolesServer()
    mockApi({
      ...server.routes,
      [CREATE]: (request: MockRequest) => {
        server.matrix.roles.push(customRole((request.body as { name: string }).name))
        return server.matrix
      },
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Add role' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.type(within(dialog).getByLabelText('Role name'), '  Cashier ')
    await user.click(within(dialog).getByRole('button', { name: 'Add role' }))

    expect(await screen.findByText('Role added.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(box('Cashier', 'Products')).not.toBeChecked()
    expect(box('Cashier', 'Products')).toBeEnabled()
    expect(box('Cashier', 'System Config')).toBeDisabled() // reserved, like every non-SuperAdmin role
  })

  it('shows the name error under the field and keeps the dialog open', async () => {
    mockApi({
      ...rolesServer().routes,
      [CREATE]: () => jsonResponse(400, { errors: { name: ['A role with this name already exists.'] } }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Add role' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.type(within(dialog).getByLabelText('Role name'), 'Staff')
    await user.click(within(dialog).getByRole('button', { name: 'Add role' }))

    expect(await within(dialog).findByText('A role with this name already exists.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Role name')).toBeInvalid()
  })

  it('shows a server message that is not about the name at the top of the dialog', async () => {
    mockApi({
      ...rolesServer().routes,
      [CREATE]: () => jsonResponse(409, { title: 'These roles were changed by someone else. Reload and try again.' }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Add role' }))
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.type(within(dialog).getByLabelText('Role name'), 'Cashier')
    await user.click(within(dialog).getByRole('button', { name: 'Add role' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('These roles were changed by someone else. Reload and try again.')
  })

  it('returns focus to the Add role button on Cancel', async () => {
    mockApi(rolesServer().routes)
    const user = userEvent.setup()
    await openPage()
    const button = screen.getByRole('button', { name: 'Add role' })

    await user.click(button)
    const dialog = await screen.findByRole('dialog', { name: 'Add a role' })
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(button).toHaveFocus()
  })

  it('disables Add role while the matrix has unsaved ticks and says why', async () => {
    mockApi(rolesServer().routes)
    const user = userEvent.setup()
    await openPage()
    expect(screen.getByRole('button', { name: 'Add role' })).toBeEnabled()

    await user.click(box('Staff', 'Dashboard'))

    expect(screen.getByRole('button', { name: 'Add role' })).toBeDisabled()
    expect(screen.getByText('Save or discard your changes before adding, renaming or deleting roles.')).toBeInTheDocument()

    await user.click(discard())
    expect(screen.getByRole('button', { name: 'Add role' })).toBeEnabled()
  })

  it('marks the four built-in roles', async () => {
    mockApi(rolesServer().routes)
    await openPage()

    const table = screen.getByRole('table', { name: 'Role access matrix' })
    expect(within(table).getAllByText('Built-in')).toHaveLength(4)
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run (from `frontend/`): `npm test -- src/features/roles/RolesPage.test.tsx`
Expected: FAIL (`customRole` not exported; no "Add role" button).

- [ ] **Step 3: Implement**

`frontend/src/features/auth/types.ts` line 1:

```ts
/** A role name. The four built-in roles are SuperAdmin, Owner, Staff and Investor; a SuperAdmin can add others. */
export type Role = string
```

`frontend/src/features/roles/types.ts`: add to `RoleAccess` after `locked`:

```ts
  /** SuperAdmin, Owner, Staff and Investor: cannot be renamed or deleted. Every other role is custom. */
  builtIn: boolean
```

`frontend/src/features/roles/api.ts`:

```ts
import { api } from '@/shared/api/client'
import type { RoleUpdate, RolesMatrix } from './types'

const role = (name: string) => `/admin/roles/${encodeURIComponent(name)}`

export const rolesApi = {
  roles: () => api<RolesMatrix>('/admin/roles'),
  updateRoles: (roles: RoleUpdate[]) => api<RolesMatrix>('/admin/roles', { method: 'PUT', body: { roles } }),
  createRole: (name: string) => api<RolesMatrix>('/admin/roles', { method: 'POST', body: { name } }),
  renameRole: (name: string, newName: string) => api<RolesMatrix>(role(name), { method: 'PUT', body: { name: newName } }),
  deleteRole: (name: string) => api<RolesMatrix>(role(name), { method: 'DELETE' }),
}
```

`frontend/src/shared/test/fixtures.ts`: add `builtIn: true` to each of the four roles in `rolesMatrix()` and add below it:

```ts
/** A custom role as the API lists it: no modules ticked unless given. */
export function customRole(name: string, overrides: Partial<RolesMatrix['roles'][number]> = {}): RolesMatrix['roles'][number] {
  return { name, locked: false, builtIn: false, permissions: [], userCount: 0, ...overrides }
}
```

`frontend/src/features/roles/RoleNameModal.tsx`:

```tsx
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent, RefObject } from 'react'
import type { RolesMatrix } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'

interface RoleNameModalProps {
  /** The dialog's heading and accessible name, e.g. "Add a role". */
  title: string
  submitLabel: string
  initialName: string
  /** A warning above the field, e.g. that renaming signs people out. */
  notice?: string
  returnFocusTo: RefObject<HTMLElement | null>
  onClose: () => void
  /** The request: create or rename. It answers the new matrix. */
  save: (name: string) => Promise<RolesMatrix>
  onSaved: (matrix: RolesMatrix) => void
}

const fallbackMessage = 'Could not save the role. Please try again.'

/** One field dialog shared by "Add a role" and "Rename": a name, validated by the server. */
export function RoleNameModal({ title, submitLabel, initialName, notice, returnFocusTo, onClose, save, onSaved }: RoleNameModalProps) {
  const [name, setName] = useState(initialName)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)

  const mutation = useMutation({
    mutationFn: (value: string) => save(value),
    onSuccess: onSaved,
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400 && firstError(error.errors, 'name')) {
        setErrors(error.errors)
        setFormError(null)
        return
      }
      setErrors({})
      setFormError(error instanceof ApiError && error.message ? error.message : fallbackMessage)
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setErrors({})
    setFormError(null)
    mutation.mutate(name.trim())
  }

  return (
    <Modal labelledBy="role-name-heading" returnFocusTo={returnFocusTo} onClose={() => !mutation.isPending && onClose()}>
      <form className="stack" onSubmit={onSubmit} noValidate>
        <h2 id="role-name-heading">{title}</h2>
        {notice && <p className="muted">{notice}</p>}
        {formError && (
          <div role="alert" className="alert alert--error">
            {formError}
          </div>
        )}
        <Field
          id="roleName"
          label="Role name"
          hint="2 to 40 characters: letters, digits, spaces and hyphens."
          error={firstError(errors, 'name')}
        >
          <input id="roleName" autoComplete="off" spellCheck={false} value={name} onChange={(event) => setName(event.target.value)} />
        </Field>
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={mutation.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={mutation.isPending}>
            {submitLabel}
          </button>
        </div>
      </form>
    </Modal>
  )
}
```

`RolesPage.tsx` changes:

1. Imports: add `useRef` to the react import, `import { RoleNameModal } from './RoleNameModal'`.
2. After the existing `status` state add:

```tsx
  type Dialog = { kind: 'add' } | { kind: 'rename'; role: RoleAccess } | { kind: 'delete'; role: RoleAccess }
  const [dialog, setDialog] = useState<Dialog | null>(null)
  const opener = useRef<HTMLElement | null>(null)
```

(declare the `Dialog` type at module level, above `RolesPage`, instead: `type Dialog = ...`).

3. After `const data = matrix.data` add:

```tsx
  /** Add, rename and delete apply at once and drafts are keyed by role name, so they wait until nothing is unsaved. */
  const canChangeRoles = !dirty && !saving

  function openDialog(next: Dialog, event: { currentTarget: HTMLElement }) {
    opener.current = event.currentTarget
    setStatus(null)
    setDialog(next)
  }

  function onRolesChanged(updated: RolesMatrix, message: string) {
    queryClient.setQueryData<RolesMatrix>(ROLES_KEY, updated)
    setDialog(null)
    setStatus(message)
    // The Users forms offer the roles this page lists.
    void queryClient.invalidateQueries({ queryKey: ['admin', 'users'] })
  }
```

4. In the toolbar, before Discard:

```tsx
            <button type="button" className="btn" onClick={(event) => openDialog({ kind: 'add' }, event)} disabled={!canChangeRoles}>
              Add role
            </button>
```

and after the toolbar `div`:

```tsx
          {dirty && (
            <p className="muted" id="roles-actions-hint">
              Save or discard your changes before adding, renaming or deleting roles.
            </p>
          )}
```

5. After the closing `</form>)}` block, still inside the outer `div.stack`, render:

```tsx
      {dialog?.kind === 'add' && (
        <RoleNameModal
          title="Add a role"
          submitLabel="Add role"
          initialName=""
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          save={rolesApi.createRole}
          onSaved={(updated) => onRolesChanged(updated, 'Role added.')}
        />
      )}
```

6. Header badge: in `MatrixTable`'s `<th>` and `RoleCards`'s `<legend>`, add `{role.builtIn && <span className="roles-badge roles-badge--builtin">Built-in</span>}` after the `Locked` badge line.

`global.css` (next to `.roles-badge--locked`):

```css
.roles-badge--builtin { border: 1px solid var(--color-muted); background: transparent; color: var(--color-muted); }
```

Run `npm run typecheck` and fix any place the narrower `Role` union was relied on (the compiler will point at them).

- [ ] **Step 4: Run the tests to verify they pass**

Run (from `frontend/`): `npm test`, `npm run typecheck`, `npm run lint`
Expected: PASS, no type errors, 0 lint errors.

- [ ] **Step 5: Commit**

```bash
git add frontend
git commit -m "feat(roles): add roles from the Roles screen

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 8: Roles page: Rename and Delete

**Files:**
- Create: `frontend/src/features/roles/DeleteRoleModal.tsx`
- Modify: `frontend/src/features/roles/RolesPage.tsx`, `frontend/src/shared/styles/global.css`
- Test: `frontend/src/features/roles/RolesPage.test.tsx`

**Interfaces:**
- Consumes: `rolesApi.renameRole / deleteRole`, `RoleNameModal`, `canChangeRoles`, `openDialog`, `onRolesChanged` (Task 7); routes `PUT /api/admin/roles/{name}` and `DELETE /api/admin/roles/{name}` answering the matrix.
- Produces: `DeleteRoleModal` props `{ role: RoleAccess; returnFocusTo: RefObject<HTMLElement | null>; onClose: () => void; onDeleted: (matrix: RolesMatrix) => void }`; a `RoleActions` component rendering `Rename <name>` and `Delete <name>` buttons for custom roles only (same markup in the wide table header and the narrow card legend).

- [ ] **Step 1: Write the failing tests**

Append to `RolesPage.test.tsx` (the `rolesServer` helper stays as is; these tests add the routes they need):

```tsx
const RENAME = 'PUT /api/admin/roles/Cashier'
const DELETE = 'DELETE /api/admin/roles/Cashier'

function withCashier(userCount = 0) {
  const server = rolesServer()
  server.matrix.roles.push(customRole('Cashier', { permissions: ['products'], userCount }))
  return server
}

describe('RolesPage rename and delete', () => {
  it('offers Rename and Delete on a custom role only', async () => {
    mockApi(withCashier().routes)
    await openPage()

    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeEnabled()
    for (const builtIn of ['SuperAdmin', 'Owner', 'Staff', 'Investor']) {
      expect(screen.queryByRole('button', { name: `Rename ${builtIn}` })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: `Delete ${builtIn}` })).not.toBeInTheDocument()
    }
  })

  it('renames a role, warning that its accounts are signed out', async () => {
    const server = withCashier(2)
    const calls = mockApi({
      ...server.routes,
      [RENAME]: (request: MockRequest) => {
        server.matrix.roles.find((r) => r.name === 'Cashier')!.name = (request.body as { name: string }).name
        return server.matrix
      },
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Rename Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Rename Cashier' })
    expect(within(dialog).getByText('Everyone with this role (2 accounts) will be signed out once.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Role name')).toHaveValue('Cashier')
    await user.clear(within(dialog).getByLabelText('Role name'))
    await user.type(within(dialog).getByLabelText('Role name'), 'Teller')
    await user.click(within(dialog).getByRole('button', { name: 'Rename role' }))

    expect(await screen.findByText('Role renamed.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(box('Teller', 'Products')).toBeChecked()
    expect(screen.queryByRole('checkbox', { name: 'Cashier can access Products' })).not.toBeInTheDocument()
    expect(calls.callsTo(RENAME)[0].body).toEqual({ name: 'Teller' })
  })

  it('shows a rename error under the field', async () => {
    mockApi({
      ...withCashier().routes,
      [RENAME]: () => jsonResponse(400, { errors: { name: ['A role with this name already exists.'] } }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Rename Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Rename Cashier' })
    await user.click(within(dialog).getByRole('button', { name: 'Rename role' }))

    expect(await within(dialog).findByText('A role with this name already exists.')).toBeInTheDocument()
  })

  it('deletes an empty role after a confirmation', async () => {
    const server = withCashier(0)
    mockApi({
      ...server.routes,
      [DELETE]: () => {
        server.matrix.roles = server.matrix.roles.filter((r) => r.name !== 'Cashier')
        return server.matrix
      },
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete role' }))

    expect(await screen.findByText('Role deleted.')).toBeInTheDocument()
    expect(screen.queryByRole('checkbox', { name: 'Cashier can access Products' })).not.toBeInTheDocument()
  })

  it('does not allow deleting a role that still has accounts, and says how many', async () => {
    const calls = mockApi(withCashier(3).routes)
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })

    expect(within(dialog).getByText('3 accounts still have this role. Move them first.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Delete role' })).toBeDisabled()
    expect(calls.callsTo(DELETE)).toHaveLength(0)
  })

  it('uses the singular for one account', async () => {
    mockApi(withCashier(1).routes)
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })

    expect(within(dialog).getByText('1 account still has this role. Move it first.')).toBeInTheDocument()
  })

  it('shows the server refusal when the count was stale', async () => {
    mockApi({
      ...withCashier(0).routes,
      [DELETE]: () => jsonResponse(409, { title: '1 account still has this role. Move it first.' }),
    })
    const user = userEvent.setup()
    await openPage()

    await user.click(screen.getByRole('button', { name: 'Delete Cashier' }))
    const dialog = await screen.findByRole('dialog', { name: 'Delete Cashier?' })
    await user.click(within(dialog).getByRole('button', { name: 'Delete role' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('1 account still has this role. Move it first.')
  })

  it('disables Rename and Delete while the matrix has unsaved ticks', async () => {
    mockApi(withCashier().routes)
    const user = userEvent.setup()
    await openPage()

    await user.click(box('Staff', 'Dashboard'))

    expect(screen.getByRole('button', { name: 'Rename Cashier' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeDisabled()
  })

  it('offers the same actions on the cards of a narrow screen', async () => {
    stubViewport(500)
    mockApi(withCashier().routes)
    renderApp('/admin/roles')

    expect(await screen.findByRole('button', { name: 'Rename Cashier' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete Cashier' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Rename Staff' })).not.toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run (from `frontend/`): `npm test -- src/features/roles/RolesPage.test.tsx`
Expected: FAIL (no Rename or Delete buttons).

- [ ] **Step 3: Implement**

`frontend/src/features/roles/DeleteRoleModal.tsx`:

```tsx
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import type { RefObject } from 'react'
import { rolesApi } from './api'
import type { RoleAccess, RolesMatrix } from './types'
import { ApiError } from '@/shared/api/client'
import { Modal } from '@/shared/components/Modal'

interface DeleteRoleModalProps {
  role: RoleAccess
  returnFocusTo: RefObject<HTMLElement | null>
  onClose: () => void
  onDeleted: (matrix: RolesMatrix) => void
}

/** Same wording as the server's refusal, so the dialog and a stale-count 409 read alike. */
const inUseMessage = (accounts: number) =>
  accounts === 1 ? '1 account still has this role. Move it first.' : `${accounts} accounts still have this role. Move them first.`

/** Confirms deleting a custom role. A role that still has accounts cannot be deleted. */
export function DeleteRoleModal({ role, returnFocusTo, onClose, onDeleted }: DeleteRoleModalProps) {
  const inUse = role.userCount > 0
  const [error, setError] = useState<string | null>(null)

  const remove = useMutation({
    mutationFn: () => rolesApi.deleteRole(role.name),
    onSuccess: onDeleted,
    onError: (failure) =>
      setError(failure instanceof ApiError && failure.message ? failure.message : 'Could not delete the role. Please try again.'),
  })

  return (
    <Modal labelledBy="delete-role-heading" returnFocusTo={returnFocusTo} onClose={() => !remove.isPending && onClose()}>
      <div className="stack">
        <h2 id="delete-role-heading">Delete {role.name}?</h2>
        {inUse ? (
          <p>{inUseMessage(role.userCount)}</p>
        ) : (
          <p>This removes the role and the modules it holds. It cannot be undone.</p>
        )}
        {error && (
          <div role="alert" className="alert alert--error">
            {error}
          </div>
        )}
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={remove.isPending}>
            Cancel
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => {
              setError(null)
              remove.mutate()
            }}
            disabled={inUse || remove.isPending}
          >
            Delete role
          </button>
        </div>
      </div>
    </Modal>
  )
}
```

`RolesPage.tsx`:

1. Import `DeleteRoleModal` and `type { MouseEvent }` from react.
2. Extend `LayoutProps`:

```tsx
  /** Add, rename and delete are enabled only when nothing is unsaved. */
  canChange: boolean
  onRename: (role: RoleAccess, event: MouseEvent<HTMLElement>) => void
  onDelete: (role: RoleAccess, event: MouseEvent<HTMLElement>) => void
```

3. Add a component below `invalidProps`:

```tsx
/** Rename and Delete for a custom role; built-in roles have neither. */
function RoleActions({ role, canChange, onRename, onDelete }: Pick<LayoutProps, 'canChange' | 'onRename' | 'onDelete'> & { role: RoleAccess }) {
  if (role.builtIn) return null
  return (
    <span className="roles-role-actions">
      <button type="button" className="btn" aria-label={`Rename ${role.name}`} disabled={!canChange} onClick={(event) => onRename(role, event)}>
        Rename
      </button>
      <button type="button" className="btn" aria-label={`Delete ${role.name}`} disabled={!canChange} onClick={(event) => onDelete(role, event)}>
        Delete
      </button>
    </span>
  )
}
```

4. In `MatrixTable` and `RoleCards`, destructure the new props and render `<RoleActions role={role} canChange={canChange} onRename={onRename} onDelete={onDelete} />` after the `Modified` badge line inside the `<th>` and the `<legend>`.
5. In `RolesPage`, pass `canChange={canChangeRoles}`, `onRename={(role, event) => openDialog({ kind: 'rename', role }, event)}` and `onDelete={(role, event) => openDialog({ kind: 'delete', role }, event)}` to both layouts, and render below the add dialog:

```tsx
      {dialog?.kind === 'rename' && (
        <RoleNameModal
          key={dialog.role.name}
          title={`Rename ${dialog.role.name}`}
          submitLabel="Rename role"
          initialName={dialog.role.name}
          notice={`Everyone with this role (${plural(dialog.role.userCount, 'account', 'accounts')}) will be signed out once.`}
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          save={(name) => rolesApi.renameRole(dialog.role.name, name)}
          onSaved={(updated) => onRolesChanged(updated, 'Role renamed.')}
        />
      )}
      {dialog?.kind === 'delete' && (
        <DeleteRoleModal
          key={dialog.role.name}
          role={dialog.role}
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          onDeleted={(updated) => onRolesChanged(updated, 'Role deleted.')}
        />
      )}
```

`global.css`:

```css
.roles-role-actions { display: flex; flex-wrap: wrap; gap: 0.25rem; margin-top: 0.35rem; }
.roles-role-actions .btn { padding: 0.15rem 0.5rem; font-size: 0.8rem; font-weight: 500; }
```

A rename or delete never affects the signed-in SuperAdmin's own role (a SuperAdmin account cannot hold a custom role), so `refreshUser()` is not called here.

- [ ] **Step 4: Run the tests to verify they pass**

Run (from `frontend/`): `npm test`, `npm run typecheck`, `npm run lint`
Expected: PASS, no type errors, 0 lint errors.

- [ ] **Step 5: Commit**

```bash
git add frontend
git commit -m "feat(roles): rename and delete custom roles from the Roles screen

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 9: Users forms offer the roles the API lists

**Files:**
- Modify: `frontend/src/features/users/types.ts`, `api.ts`, `AddUserModal.tsx`, `EditUserModal.tsx`
- Modify (add the new route to every mock that opens a dialog): `frontend/src/features/users/UsersPage.test.tsx`, `frontend/src/features/users/EditUser.test.tsx`
- Test: the same two test files

**Interfaces:**
- Consumes: `GET /api/admin/users/roles` answering `string[]` (Task 6), `Role = string` (Task 7).
- Produces: `usersApi.assignableRoles(): Promise<string[]>`; query key `['admin', 'users', 'roles']`; `CreateUserInput.role: string`.

- [ ] **Step 1: Write the failing tests**

In `UsersPage.test.tsx` add `const ROLES = 'GET /api/admin/users/roles'` and, in every existing `mockApi({...})` that opens the Add user dialog, add `[ROLES]: () => ['Staff', 'Investor']` (run the file once and add the route wherever the failure says `Unmocked request: GET /api/admin/users/roles`). Change the existing assertion `expect(within(dialog).getByLabelText('Role')).toHaveValue('Staff')` to `await waitFor(() => expect(within(dialog).getByLabelText('Role')).toHaveValue('Staff'))`. Add these tests:

```tsx
  it('offers the roles the server lists, custom ones included, and sends the chosen one', async () => {
    const user = userEvent.setup()
    const calls = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      [ROLES]: () => ['Staff', 'Investor', 'Cashier'],
      [CREATE]: () => created({ roles: ['Cashier'] }),
    })
    renderApp('/admin/users')

    const dialog = await openAdd(user)
    await waitFor(() => expect(within(dialog).getByRole('option', { name: 'Cashier' })).toBeInTheDocument())
    expect(within(dialog).getAllByRole('option').map((o) => o.textContent)).toEqual(['Staff', 'Investor', 'Cashier'])
    await fillForm(user, dialog)
    await user.selectOptions(within(dialog).getByLabelText('Role'), 'Cashier')
    await submit(user, dialog)

    await waitFor(() => expect(calls.callsTo(CREATE)).toHaveLength(1))
    expect(calls.callsTo(CREATE)[0].body).toMatchObject({ role: 'Cashier' })
  })

  it('cannot be submitted until the role list has loaded, and says when it could not load', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner], [ROLES]: () => jsonResponse(500, { title: 'boom' }) })
    renderApp('/admin/users')

    const dialog = await openAdd(user)

    expect(await within(dialog).findByText('Could not load the roles.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Add user' })).toBeDisabled()
  })
```

In `EditUser.test.tsx` add `const ROLES = 'GET /api/admin/users/roles'` next to `USERS`, add `[ROLES]: () => ['Staff', 'Investor']` the same way to every test that opens the edit dialog, and add (the file already defines `person`, `openEditor`, `USERS` and `UPDATE`):

```tsx
  it('lists the assignable roles, shows a custom role as the current one, and saves a change to another', async () => {
    const user = userEvent.setup()
    const calls = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [person({ roles: ['Cashier'] })],
      [ROLES]: () => ['Staff', 'Investor', 'Cashier'],
      [UPDATE]: () => person({ roles: ['Investor'] }),
    })
    renderApp('/admin/users')

    const dialog = await openEditor(user)
    const select = within(dialog).getByLabelText('Role')
    await waitFor(() => expect(within(select).getAllByRole('option').map((o) => o.textContent)).toEqual(['Staff', 'Investor', 'Cashier']))
    expect(select).toHaveValue('Cashier')
    await user.selectOptions(select, 'Investor')
    await user.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(calls.callsTo(UPDATE)).toHaveLength(1))
    expect(calls.callsTo(UPDATE)[0].body).toMatchObject({ role: 'Investor' })
  })
```

- [ ] **Step 2: Run the tests to verify they fail**

Run (from `frontend/`): `npm test -- src/features/users`
Expected: FAIL (the dropdown is still the fixed two options).

- [ ] **Step 3: Implement**

`types.ts`: `role: string` in `CreateUserInput`.

`api.ts`: add `assignableRoles: () => api<string[]>('/admin/users/roles'),`.

`AddUserModal.tsx`:

```tsx
import { useMutation, useQuery } from '@tanstack/react-query'
...
const emptyForm: CreateUserInput = { username: '', fullName: '', password: '', role: '' }
...
  const roles = useQuery({ queryKey: ['admin', 'users', 'roles'], queryFn: usersApi.assignableRoles })
  // Until the person picks one, the first role the server offers (Staff) is the default.
  const role = form.role || roles.data?.[0] || ''
```

submit: `create.mutate({ ...form, role, username: form.username.trim(), fullName: form.fullName.trim() })`. Replace the Role field:

```tsx
        <Field id="userRole" label="Role" error={firstError(errors, 'role') ?? (roles.isError ? 'Could not load the roles.' : undefined)}>
          <select id="userRole" value={role} onChange={set('role')} disabled={!roles.data}>
            {(roles.data ?? []).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </Field>
```

and the submit button `disabled={create.isPending || !role}`.

`EditUserModal.tsx`: add `useQuery` to the react-query import; `const roles = useQuery({ queryKey: ['admin', 'users', 'roles'], queryFn: usersApi.assignableRoles })`; initial role state `isOwner ? 'Owner' : (user.roles[0] ?? 'Staff')`; the non-Owner Field becomes

```tsx
            <Field id="editUserRole" label="Role" error={firstError(errors, 'role')}>
              <select id="editUserRole" value={role} onChange={(event) => setRole(event.target.value)}>
                {(roles.data?.includes(role) ? roles.data : [role, ...(roles.data ?? [])]).map((name) => (
                  <option key={name} value={name}>
                    {name}
                  </option>
                ))}
              </select>
            </Field>
```

(the account's current role is always shown, even before the list loads).

- [ ] **Step 4: Run the tests to verify they pass**

Run (from `frontend/`): `npm test`, `npm run typecheck`, `npm run lint`, `npm run build`
Expected: PASS, 0 type errors, 0 lint errors (3 pre-existing warnings), build OK.

- [ ] **Step 5: Commit**

```bash
git add frontend
git commit -m "feat(users): role dropdowns follow the roles the API offers

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 10: Docs, manual test cases and final verification

**Files:**
- Modify: `README.md` (the "Roles & access (RBAC)" section, lines 97 to 128), `docs/architecture/backend.md` (lines 41, 61, 87, 102), `docs/architecture/frontend.md` (line 29), `docs/testing/phase1-manual-test-plan.md`

**Interfaces:**
- Consumes: everything above. Produces: documentation only.

- [ ] **Step 1: Update the docs**

`README.md`:
- Line 123 (`- **Roles are fixed** ...`) is replaced by a **Custom roles** bullet: the four built-in roles cannot be renamed or deleted; the SuperAdmin adds, renames and deletes others on the Roles page (**Add role**; **Rename** and **Delete** appear on a custom role's column or card and are disabled while the matrix has unsaved ticks); a new role starts with no modules; names are 2 to 40 characters (letters, digits, spaces, hyphens), unique ignoring case; renaming signs everyone on that role out once (the login token carries the role name); a role with accounts cannot be deleted ("N accounts still have this role. Move them first.").
- A new bullet **Assigning roles**: the Users forms offer Staff, Investor and each custom role whose modules are all modules the signed-in person holds (a SuperAdmin sees every custom role); an account on a custom role beyond the caller's modules is listed but cannot be edited, reset or unlocked by them ("That account has more access than you."); Owner and SuperAdmin accounts behave as before.
- In the **API** bullet (line 127) add the new routes: `POST /api/admin/roles` (`{ "name" }`), `PUT /api/admin/roles/{name}` (`{ "name" }`, rename), `DELETE /api/admin/roles/{name}`, each answering the same payload as `GET /api/admin/roles` (which now also returns `builtIn` per role), and `GET /api/admin/users/roles` (the role names the caller may assign).
- Line 99 and line 120 wording that implies a fixed role list: keep the facts, drop "fixed".
- State plainly that there is **no new migration**.

`docs/architecture/backend.md`: line 41 `Roles` becomes "(`BuiltIn`, the four built-in role names, and `IsBuiltIn`)"; line 61 `Rbac/` lists `GetRoleMatrix`, `UpdateRoleMatrix`, `CreateRole`, `RenameRole`, `DeleteRole`, `RoleNameRules`, `RoleMessages`; line 87 `IIdentityService` row adds "list, create, rename and delete roles, end the sessions of a role's accounts"; line 102 `IdentitySeeder` "(the built-in roles and the first Owner and SuperAdmin accounts; custom roles are never touched)". Add one short paragraph (after the `Users/` row's description or in the RBAC section) on `UserPolicy.WithinAccess` and the escalation limit.

`docs/architecture/frontend.md` line 29: `roles/  RolesPage, RoleNameModal, DeleteRoleModal, api, types`.

`docs/testing/phase1-manual-test-plan.md`: after section 2.6c add `### 2.6d Custom roles (SuperAdmin, then Owner) — S11` using the same table format as 2.6c, with cases (ids CR1 to CR8):
- CR1 Add a role "Cashier" on the Roles page: a new column with nothing ticked; Add role is disabled while ticks are unsaved.
- CR2 Tick Products and Inquiries for Cashier and Save; the Users form (as Owner) now offers Cashier; create `cashier1`; sign in as `cashier1`: only Products and Inquiries in the menu.
- CR3 Name errors: blank, 1 character, `Cash_ier`, `owner`, and a repeat of `cashier` in lower case are each refused with the message under the field.
- CR4 Rename Cashier to Teller while `cashier1` is signed in: the dialog warns about the sign-out; afterwards `cashier1` is signed out, signs in again and has the same two modules.
- CR5 Delete Teller while `cashier1` has it: refused with "1 account still has this role. Move it first."; the Delete button is disabled in the dialog.
- CR6 Move `cashier1` to Staff (Users, Edit), then delete Teller: it disappears from the Roles page and from the Users dropdown.
- CR7 Built-in roles show a Built-in badge and have no Rename or Delete.
- CR8 Escalation limit: give Staff the Users module (Roles page); create custom roles "Boss" (Products, Reports) and "Helper" (Products); sign in as a Staff account: the Users dropdown offers Staff, Investor and Helper but not Boss; an account on Boss is listed without an Edit button. Put Staff back to Products and Inquiries afterwards.

Also update the "Known limits" section if it says roles are fixed (grep `fixed` and `four roles` in the file).

- [ ] **Step 2: Full verification (all of these must pass; paste the summary lines in the report)**

Run: `dotnet test backend/MedicalDepot.slnx` (dev API stopped).
Run (from `frontend/`): `npm run lint`, `npm run typecheck`, `npm test`, `npm run build`.
Expected: 0 failures; lint 0 errors (3 pre-existing warnings); build OK.

- [ ] **Step 3: Commit**

```bash
git add README.md docs
git commit -m "docs(roles): custom roles in the README, architecture notes and manual test plan

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```
