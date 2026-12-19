using System.Net;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Settings;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// The audit entries that product, category and setting changes write: the exact code, summary, target, actor and changes,
/// and that a refused or failed action leaves nothing behind. The class shares one database, so a test narrows to its own
/// entries by target id, or compares counts of an area before and after (tests in a class run one at a time).
/// </summary>
public class AuditCatalogSettingsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string ProductsUrl = "/api/admin/products";
    private const string CategoriesUrl = "/api/admin/categories";
    private static string ProductUrl(Guid id) => $"{ProductsUrl}/{id}";

    private async Task<List<AuditEntry>> EntriesForAsync(Guid targetId)
    {
        var id = targetId.ToString();
        return await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking().Where(a => a.TargetId == id).OrderBy(a => a.At).ToListAsync());
    }

    private Task<int> CountAsync(string area) =>
        factory.WithDbAsync(db => db.AuditEntries.CountAsync(a => a.Area == area));

    private static async Task<MeResponse> MeAsync(HttpClient client) =>
        await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();

    private static void AssertActor(AuditEntry entry, MeResponse me)
    {
        Assert.Equal(me.Id, entry.ActorId);
        Assert.Equal(me.FullName, entry.ActorName);
    }

    private static void AssertChange(AuditChange change, string field, string? before, string? after) =>
        Assert.Equal((field, before, after), (change.Field, change.Before, change.After));

    private static string NewSettingName() => "audit_setting_" + Guid.NewGuid().ToString("N")[..10];

    private static async Task<SystemSettingDto> CreateSettingAsync(HttpClient client, string? name = null, string value = "v")
    {
        var response = await client.PostJsonAsync(SettingsApi.Url, new { name = name ?? NewSettingName(), value, remarks = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<SystemSettingDto>();
    }

    // ---- products ----

    [Fact]
    public async Task Creating_a_product_writes_one_entry_by_the_signed_in_user()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var me = await MeAsync(staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var name = $"Audit Product {Guid.NewGuid():N}";

        var response = await staff.PostJsonAsync(ProductsUrl, TestData.Product(category.Id) with { Name = name });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = await response.ReadAsAsync<AdminProductDto>();
        var entry = Assert.Single(await EntriesForAsync(product.Id));
        Assert.Equal((AuditAreas.Products, "product.created"), (entry.Area, entry.Action));
        Assert.Equal($"Created product {name}", entry.Summary);
        Assert.Equal(("Product", product.Id.ToString(), name), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
        Assert.True(entry.At > DateTimeOffset.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task Creating_a_product_with_a_duplicate_sku_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var sku = TestData.NewSku();
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id, sku));
        var before = await CountAsync(AuditAreas.Products);

        var response = await staff.PostJsonAsync(ProductsUrl, TestData.Product(category.Id, sku.ToLowerInvariant()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Products));
    }

    [Fact]
    public async Task Editing_the_price_and_published_records_exactly_those_two_changes()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var me = await MeAsync(staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var request = TestData.Product(category.Id);
        var created = await TestData.CreateProductAsync(staff, request);

        var response = await staff.PutJsonAsync(ProductUrl(created.Id), request with { Sku = created.Sku, Price = 6.25m, IsPublished = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = await EntriesForAsync(created.Id);
        Assert.Equal(2, entries.Count);
        var edit = Assert.Single(entries, e => e.Action == "product.updated");
        Assert.Equal(AuditAreas.Products, edit.Area);
        Assert.Equal($"Edited product {created.Name}", edit.Summary);
        Assert.Equal(("Product", created.Id.ToString(), created.Name), (edit.TargetType, edit.TargetId, edit.TargetLabel));
        Assert.Collection(edit.Changes,
            c => AssertChange(c, "Price", "₱5.50", "₱6.25"),
            c => AssertChange(c, "Published", "Yes", "No"));
        AssertActor(edit, me);
    }

    [Fact]
    public async Task Editing_every_audited_field_records_a_change_for_each_with_the_category_by_name()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var oldCategory = await TestData.CreateCategoryAsync(staff);
        var newCategory = await TestData.CreateCategoryAsync(staff);
        var created = await TestData.CreateProductAsync(staff, TestData.Product(oldCategory.Id));
        var sku = TestData.NewSku();
        var request = new ProductRequest(
            Sku: sku.ToLowerInvariant(),
            Name: $"Renamed {Guid.NewGuid():N}",
            GenericName: null,
            Manufacturer: "Other Pharma",
            Description: "New description.",
            CategoryId: newCategory.Id,
            ProductType: ProductType.MedicalEquipment,
            Price: 12m,
            CostPrice: 1234.5m,
            IsPrescriptionOnly: false,
            IsPublished: false,
            ImageUrl: "https://example.com/p.png",
            ReorderLevel: 4);

        var response = await staff.PutJsonAsync(ProductUrl(created.Id), request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var edit = Assert.Single(await EntriesForAsync(created.Id), e => e.Action == "product.updated");
        Assert.Equal($"Edited product {request.Name}", edit.Summary);
        Assert.Equal(request.Name, edit.TargetLabel);
        Assert.Equal(
            new (string, string?, string?)[]
            {
                ("SKU", created.Sku, sku),
                ("Name", created.Name, request.Name),
                ("Generic name", "Paracetamol", null),
                ("Manufacturer", "Acme Pharma", "Other Pharma"),
                ("Description", "Pain reliever and fever reducer.", "New description."),
                ("Category", oldCategory.Name, newCategory.Name),
                ("Product type", "Pharmacy", "MedicalEquipment"),
                ("Price", "₱5.50", "₱12.00"),
                ("Cost price", "₱3.25", "₱1,234.50"),
                ("Published", "Yes", "No"),
                ("Image URL", null, "https://example.com/p.png"),
                ("Reorder level", "10", "4"),
            },
            edit.Changes.Select(c => (c.Field, c.Before, c.After)));
    }

    [Fact]
    public async Task Turning_prescription_only_on_is_recorded()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var request = TestData.Product(category.Id);
        var created = await TestData.CreateProductAsync(staff, request);

        (await staff.PutJsonAsync(ProductUrl(created.Id), request with { Sku = created.Sku, IsPrescriptionOnly = true })).EnsureSuccessStatusCode();

        var edit = Assert.Single(await EntriesForAsync(created.Id), e => e.Action == "product.updated");
        AssertChange(Assert.Single(edit.Changes), "Prescription only", "No", "Yes");
    }

    [Fact]
    public async Task An_edit_that_changes_nothing_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var request = TestData.Product(category.Id);
        var created = await TestData.CreateProductAsync(staff, request);

        // The same values, with the whitespace and casing the API normalises away.
        var response = await staff.PutJsonAsync(ProductUrl(created.Id),
            request with { Sku = $" {created.Sku.ToLowerInvariant()} ", Name = $"  {request.Name} ", Description = $" {request.Description}  " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(created.Id));
        Assert.Equal("product.created", entry.Action);
    }

    [Fact]
    public async Task Editing_a_product_to_another_products_sku_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var first = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var second = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var response = await staff.PutJsonAsync(ProductUrl(second.Id), TestData.Product(category.Id, first.Sku) with { Price = 99m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("product.created", Assert.Single(await EntriesForAsync(second.Id)).Action);
    }

    [Fact]
    public async Task Editing_a_product_with_invalid_values_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var request = TestData.Product(category.Id);
        var created = await TestData.CreateProductAsync(staff, request);

        var response = await staff.PutJsonAsync(ProductUrl(created.Id), request with { Sku = created.Sku, Price = -1m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("product.created", Assert.Single(await EntriesForAsync(created.Id)).Action);
    }

    [Fact]
    public async Task Editing_an_unknown_product_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var before = await CountAsync(AuditAreas.Products);

        var response = await staff.PutJsonAsync(ProductUrl(Guid.NewGuid()), TestData.Product(category.Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Products));
    }

    // ---- categories ----

    [Fact]
    public async Task Creating_a_category_writes_one_entry_by_the_signed_in_user()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var me = await MeAsync(staff);
        var name = $"Audit Category {Guid.NewGuid():N}";

        var response = await staff.PostJsonAsync(CategoriesUrl, new CategoryRequest($"  {name} "));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var category = await response.ReadAsAsync<CategoryDto>();
        var entry = Assert.Single(await EntriesForAsync(category.Id));
        Assert.Equal((AuditAreas.Products, "category.created"), (entry.Area, entry.Action));
        Assert.Equal($"Created category {name}", entry.Summary);
        Assert.Equal(("Category", category.Id.ToString(), name), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
    }

    [Fact]
    public async Task A_refused_category_records_nothing()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var name = $"Audit Dup {Guid.NewGuid():N}";
        await TestData.CreateCategoryAsync(staff, name);
        var before = await CountAsync(AuditAreas.Products);

        var duplicate = await staff.PostJsonAsync(CategoriesUrl, new CategoryRequest(name.ToUpperInvariant()));
        var blank = await staff.PostJsonAsync(CategoriesUrl, new CategoryRequest("   "));

        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Products));
    }

    // ---- settings ----

    [Fact]
    public async Task Creating_a_setting_writes_one_entry_by_the_signed_in_user()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var me = await MeAsync(superAdmin);
        var name = NewSettingName();

        var setting = await CreateSettingAsync(superAdmin, name);

        var entry = Assert.Single(await EntriesForAsync(setting.Id));
        Assert.Equal((AuditAreas.Settings, "setting.created"), (entry.Area, entry.Action));
        Assert.Equal($"Added setting {name}", entry.Summary);
        Assert.Equal(("Setting", setting.Id.ToString(), name), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        Assert.Empty(entry.Changes);
        AssertActor(entry, me);
    }

    [Fact]
    public async Task A_refused_setting_records_nothing()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var existing = await CreateSettingAsync(superAdmin);
        var before = await CountAsync(AuditAreas.Settings);

        var duplicate = await superAdmin.PostJsonAsync(SettingsApi.Url, new { name = existing.Name.ToUpperInvariant(), value = "x" });
        var invalid = await superAdmin.PostJsonAsync(SettingsApi.Url, new { name = "Not Valid!", value = "x" });
        var blankValue = await superAdmin.PostJsonAsync(SettingsApi.Url, new { name = NewSettingName(), value = " " });

        Assert.All(new[] { duplicate, invalid, blankValue }, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Equal(before, await CountAsync(AuditAreas.Settings));
    }

    [Fact]
    public async Task Updating_two_settings_where_one_is_unchanged_writes_one_entry()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var me = await MeAsync(superAdmin);
        var changed = await CreateSettingAsync(superAdmin, value: "old");
        var same = await CreateSettingAsync(superAdmin, value: "same");

        var response = await SettingsApi.PutAsync(superAdmin,
            SettingsApi.Item(changed.Id, " new "), SettingsApi.Item(same.Id, "same"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesForAsync(changed.Id), e => e.Action == "setting.updated");
        Assert.Equal(AuditAreas.Settings, entry.Area);
        Assert.Equal($"Changed setting {changed.Name}", entry.Summary);
        Assert.Equal(("Setting", changed.Id.ToString(), changed.Name), (entry.TargetType, entry.TargetId, entry.TargetLabel));
        AssertChange(Assert.Single(entry.Changes), "Value", "old", "new");
        AssertActor(entry, me);
        Assert.Equal("setting.created", Assert.Single(await EntriesForAsync(same.Id)).Action);
    }

    [Fact]
    public async Task Updating_several_changed_settings_writes_one_entry_for_each()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var first = await CreateSettingAsync(superAdmin, value: "a");
        var second = await CreateSettingAsync(superAdmin, value: "b");

        (await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(first.Id, "a2"), SettingsApi.Item(second.Id, "b2"))).EnsureSuccessStatusCode();

        var firstEdit = Assert.Single(await EntriesForAsync(first.Id), e => e.Action == "setting.updated");
        var secondEdit = Assert.Single(await EntriesForAsync(second.Id), e => e.Action == "setting.updated");
        AssertChange(Assert.Single(firstEdit.Changes), "Value", "a", "a2");
        AssertChange(Assert.Single(secondEdit.Changes), "Value", "b", "b2");
    }

    [Fact]
    public async Task Saving_settings_without_any_change_records_nothing()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var setting = await CreateSettingAsync(superAdmin, value: "keep");

        var response = await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(setting.Id, "keep"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("setting.created", Assert.Single(await EntriesForAsync(setting.Id)).Action);
    }

    [Fact]
    public async Task An_update_with_a_validation_error_records_nothing_even_for_the_valid_rows()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var good = await CreateSettingAsync(superAdmin, value: "old");
        var before = await CountAsync(AuditAreas.Settings);

        var response = await SettingsApi.PutAsync(superAdmin,
            SettingsApi.Item(good.Id, "new"), SettingsApi.Item(Guid.NewGuid(), "x"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before, await CountAsync(AuditAreas.Settings));
        Assert.Equal("old", (await SettingsApi.GetAsync(superAdmin, good.Name)).Value);
    }

    // ---- what is never stored ----

    [Fact]
    public async Task No_entry_holds_a_password_or_a_token()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);
        var category = await TestData.CreateCategoryAsync(staff);
        var request = TestData.Product(category.Id);
        var product = await TestData.CreateProductAsync(staff, request);
        (await staff.PutJsonAsync(ProductUrl(product.Id), request with { Sku = product.Sku, Price = 7m })).EnsureSuccessStatusCode();
        var setting = await CreateSettingAsync(superAdmin, value: "one");
        (await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(setting.Id, "two"))).EnsureSuccessStatusCode();

        var tokens = new[] { staff, superAdmin }.Select(c => c.DefaultRequestHeaders.Authorization!.Parameter!).ToList();
        var entries = await factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.Area == AuditAreas.Products || a.Area == AuditAreas.Settings).ToListAsync());

        Assert.NotEmpty(entries);
        foreach (var entry in entries)
        {
            var text = JsonSerializer.Serialize(entry);
            Assert.DoesNotContain(ApiFactory.Password, text);
            Assert.All(tokens, token => Assert.DoesNotContain(token, text));
        }
    }
}
