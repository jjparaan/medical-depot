using System.Net;
using MedicalDepot.Application.Purchasing;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The suppliers API. The class shares one database, so every test uses its own supplier names.</summary>
public class SupplierTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/admin/suppliers";
    private static string SupplierUrl(Guid id) => $"{Url}/{id}";
    private static string NewName() => "Supplier " + Guid.NewGuid().ToString("N")[..10];

    private static SupplierRequest Request(string? name = null) =>
        new(name ?? NewName(), "Ana Cruz", "0917 123 4567", "ana@example.com", "Delivers on Mondays.", true);

    private static async Task<SupplierDto> CreateAsync(HttpClient client, SupplierRequest request)
    {
        var response = await client.PostJsonAsync(Url, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<SupplierDto>();
    }

    private static async Task<List<SupplierDto>> ListAsync(HttpClient client) =>
        await (await client.GetAsync(Url)).ReadAsAsync<List<SupplierDto>>();

    private static async Task AssertErrorAsync(HttpResponseMessage response, string field, string message)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsAsync<ValidationProblemDetails>();
        Assert.Equal([message], problem.Errors[field]);
    }

    private Task<List<AuditEntry>> EntriesForAsync(Guid id)
    {
        var targetId = id.ToString();
        return factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == targetId).OrderBy(a => a.At).ToListAsync());
    }

    [Fact]
    public async Task A_supplier_is_created_listed_and_updated()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var name = NewName();

        var response = await staff.PostJsonAsync(Url,
            new SupplierRequest($"  {name}  ", " Ana Cruz ", " 0917 ", " ana@example.com ", " Mondays ", true));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsAsync<SupplierDto>();
        Assert.Equal(new SupplierDto(created.Id, name, "Ana Cruz", "0917", "ana@example.com", "Mondays", true), created);
        Assert.Equal($"{Url}/{created.Id}", response.Headers.Location?.ToString());
        Assert.Contains(created, await ListAsync(staff));

        var updated = await staff.PutJsonAsync(SupplierUrl(created.Id),
            new SupplierRequest(name + " Inc", "Ben", "0918", "ben@example.com", "Fridays", true));

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var dto = await updated.ReadAsAsync<SupplierDto>();
        Assert.Equal(new SupplierDto(created.Id, name + " Inc", "Ben", "0918", "ben@example.com", "Fridays", true), dto);
        Assert.Contains(dto, await ListAsync(staff));
    }

    [Fact]
    public async Task Blank_optional_fields_are_stored_as_null()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var created = await CreateAsync(staff, new SupplierRequest(NewName(), "  ", "", " ", null, true));

        Assert.Equal((null, null, null, null), (created.ContactPerson, created.Phone, created.Email, created.Notes));
    }

    [Fact]
    public async Task A_supplier_is_active_when_the_request_does_not_say()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PostJsonAsync(Url, new { name = NewName() });

        Assert.True((await response.ReadAsAsync<SupplierDto>()).IsActive);
    }

    [Fact]
    public async Task The_list_is_ordered_by_name_ignoring_case_and_includes_inactive_suppliers()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var prefix = "Order " + Guid.NewGuid().ToString("N")[..8];
        await CreateAsync(staff, Request(prefix + " charlie"));
        await CreateAsync(staff, Request(prefix + " Alpha") with { IsActive = false });
        await CreateAsync(staff, Request(prefix + " bravo"));

        var names = (await ListAsync(staff)).Select(s => s.Name).Where(n => n.StartsWith(prefix)).ToList();

        Assert.Equal([prefix + " Alpha", prefix + " bravo", prefix + " charlie"], names);
    }

    public static TheoryData<string, string, string> InvalidRequests() => new()
    {
        { "name", "", "Name is required." },
        { "name", "   ", "Name is required." },
        { "name", new string('n', 151), "Name must be 150 characters or fewer." },
        { "contactPerson", new string('c', 101), "Contact person must be 100 characters or fewer." },
        { "phone", new string('1', 31), "Phone number must be 30 characters or fewer." },
        { "email", "not-an-address", "Email address is not valid." },
        { "email", "Ana <ana@example.com>", "Email address is not valid." },
        { "email", new string('e', 243) + "@example.com", "Email address is not valid." },
        { "notes", new string('x', 1001), "Notes must be 1000 characters or fewer." },
    };

    private static SupplierRequest With(SupplierRequest request, string field, string value) => field switch
    {
        "name" => request with { Name = value },
        "contactPerson" => request with { ContactPerson = value },
        "phone" => request with { Phone = value },
        "email" => request with { Email = value },
        "notes" => request with { Notes = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task An_invalid_field_is_refused_on_create_and_update(string field, string value, string message)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var existing = await CreateAsync(staff, Request());

        await AssertErrorAsync(await staff.PostJsonAsync(Url, With(Request(), field, value)), field, message);
        await AssertErrorAsync(await staff.PutJsonAsync(SupplierUrl(existing.Id), With(Request(), field, value)), field, message);
        Assert.Contains(existing, await ListAsync(staff));
    }

    [Fact]
    public async Task Values_at_the_length_limits_are_accepted()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var request = new SupplierRequest(
            NewName().PadRight(150, 'n'), new string('c', 100), new string('1', 30), new string('e', 64) + "@" + new string('d', 185) + ".com",
            new string('x', 1000), true);
        Assert.Equal(254, request.Email!.Length);

        await CreateAsync(staff, request);
    }

    [Fact]
    public async Task A_duplicate_name_is_refused_ignoring_case_and_outer_spaces_on_create_and_rename()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        const string message = "A supplier with this name already exists.";
        var first = await CreateAsync(staff, Request());
        var second = await CreateAsync(staff, Request());
        var variant = $"  {first.Name.ToUpperInvariant()} ";

        await AssertErrorAsync(await staff.PostJsonAsync(Url, Request(variant)), "name", message);
        await AssertErrorAsync(await staff.PutJsonAsync(SupplierUrl(second.Id), Request(variant)), "name", message);
        // A supplier may keep its own name, in another casing too.
        var own = await staff.PutJsonAsync(SupplierUrl(first.Id), Request(variant));
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(first.Name.ToUpperInvariant(), (await own.ReadAsAsync<SupplierDto>()).Name);
    }

    [Fact]
    public async Task A_supplier_can_be_deactivated_and_reactivated()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var request = Request();
        var created = await CreateAsync(staff, request);

        await staff.PutJsonAsync(SupplierUrl(created.Id), request with { IsActive = false });
        Assert.False((await ListAsync(staff)).Single(s => s.Id == created.Id).IsActive);

        await staff.PutJsonAsync(SupplierUrl(created.Id), request with { IsActive = true });
        Assert.True((await ListAsync(staff)).Single(s => s.Id == created.Id).IsActive);
    }

    [Fact]
    public async Task Updating_an_unknown_supplier_is_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        Assert.Equal(HttpStatusCode.NotFound, (await staff.PutJsonAsync(SupplierUrl(Guid.NewGuid()), Request())).StatusCode);
    }

    [Fact]
    public async Task Only_callers_with_purchasing_reach_suppliers()
    {
        var existing = await CreateAsync(await factory.ClientAsync(Roles.Staff), Request());

        async Task AssertStatusAsync(HttpClient client, HttpStatusCode list, HttpStatusCode create, HttpStatusCode update)
        {
            Assert.Equal(list, (await client.GetAsync(Url)).StatusCode);
            Assert.Equal(create, (await client.PostJsonAsync(Url, Request())).StatusCode);
            Assert.Equal(update, (await client.PutJsonAsync(SupplierUrl(existing.Id), Request())).StatusCode);
        }

        const HttpStatusCode no = HttpStatusCode.Forbidden;
        await AssertStatusAsync(factory.CreateClient(), HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized);
        await AssertStatusAsync(await factory.ClientAsync(Roles.Investor), no, no, no);
        var without = await factory.CreateCustomRoleAsync(null, Permissions.Products, Permissions.Inquiries);
        await AssertStatusAsync(await factory.ClientAsync(without), no, no, no);
        var with = await factory.CreateCustomRoleAsync(null, Permissions.Purchasing);
        foreach (var role in new[] { Roles.Staff, Roles.Owner, with })
            await AssertStatusAsync(await factory.ClientAsync(role), HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Creating_and_updating_write_audit_entries_with_the_changed_fields()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = new SupplierRequest(NewName(), "Ana", "0917", null, null, true);
        var created = await CreateAsync(owner, request);

        await owner.PutJsonAsync(SupplierUrl(created.Id), request with { Phone = "0918", Notes = "New", IsActive = false });
        // Saving the same values again records nothing.
        await owner.PutJsonAsync(SupplierUrl(created.Id), request with { Phone = "0918", Notes = "New", IsActive = false });

        var entries = await EntriesForAsync(created.Id);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e =>
        {
            Assert.Equal(AuditAreas.Purchasing, e.Area);
            Assert.Equal(("Supplier", created.Name), (e.TargetType, e.TargetLabel));
            Assert.NotNull(e.ActorId);
        });
        Assert.Equal(("supplier.created", $"Added supplier {created.Name}"), (entries[0].Action, entries[0].Summary));
        Assert.Empty(entries[0].Changes);
        Assert.Equal(("supplier.updated", $"Edited supplier {created.Name}"), (entries[1].Action, entries[1].Summary));
        Assert.Equal(
            [new AuditChange("Phone", "0917", "0918"), new AuditChange("Notes", null, "New"), new AuditChange("Active", "Yes", "No")],
            entries[1].Changes);
    }
}
