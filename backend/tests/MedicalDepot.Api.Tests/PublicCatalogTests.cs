using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;

namespace MedicalDepot.Api.Tests;

public class PublicCatalogTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string Token() => Guid.NewGuid().ToString("N")[..8];

    private async Task<(HttpClient Staff, CategoryDto Category)> ArrangeAsync()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        return (staff, await TestData.CreateCategoryAsync(staff));
    }

    private static async Task<PagedResult<CatalogProductDto>> ListAsync(HttpClient client, string query) =>
        await (await client.GetAsync($"/api/catalog/products?{query}")).ReadAsAsync<PagedResult<CatalogProductDto>>();

    [Fact]
    public async Task Only_published_products_are_listed_and_no_login_is_needed()
    {
        var (staff, category) = await ArrangeAsync();
        var visible = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { IsPublished = false });

        var page = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}");

        Assert.Equal(visible.Id, Assert.Single(page.Items).Id);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task Public_json_never_contains_cost_price_sku_or_stock_quantity()
    {
        var (staff, category) = await ArrangeAsync();
        const string sku = "LEAK-7Q3X9";
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id, sku) with
        {
            CostPrice = 3.25m,
            Price = 5.50m,
            ReorderLevel = 7,
        });
        await TestData.AddStockAsync(factory, product.Id, 918273);
        var client = factory.CreateClient();

        var listResponse = await client.GetAsync($"/api/catalog/products?categoryId={category.Id}");
        var detailResponse = await client.GetAsync($"/api/catalog/products/{product.Slug}");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var listJson = await listResponse.Content.ReadAsStringAsync();
        var detailJson = await detailResponse.Content.ReadAsStringAsync();

        foreach (var json in new[] { listJson, detailJson })
        {
            // The product is really in the payload (so the checks below are not vacuous) and reports availability only as a flag.
            Assert.Contains(product.Slug, json);
            Assert.Contains("\"inStock\":true", json);
            Assert.Contains("5.5", json);

            // Key names...
            Assert.DoesNotContain("costPrice", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("stockOnHand", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"sku\"", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("quantity", json, StringComparison.OrdinalIgnoreCase);
            // ...and values: the SKU (in any casing, including inside the slug), the cost, the exact stock and the reorder level.
            Assert.DoesNotContain("LEAK", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("7Q3X9", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("3.25", json);
            Assert.DoesNotContain("918273", json);
            Assert.DoesNotContain("reorder", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task In_stock_reflects_the_stock_ledger()
    {
        var (staff, category) = await ArrangeAsync();
        var stocked = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var empty = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await TestData.AddStockAsync(factory, stocked.Id, 1);

        var page = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}");

        Assert.True(page.Items.Single(p => p.Id == stocked.Id).InStock);
        Assert.False(page.Items.Single(p => p.Id == empty.Id).InStock);
    }

    [Fact]
    public async Task Search_matches_name_generic_name_and_manufacturer_case_insensitively()
    {
        var (staff, category) = await ArrangeAsync();
        var token = Token();
        var byName = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Cough Syrup {token}" });
        var byGeneric = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { GenericName = $"gen-{token}" });
        var byMaker = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Manufacturer = $"Maker {token}" });
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var page = await ListAsync(factory.CreateClient(), $"search={token.ToUpperInvariant()}");

        Assert.Equivalent(new[] { byName.Id, byGeneric.Id, byMaker.Id }, page.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task Search_treats_percent_and_underscore_literally()
    {
        var (staff, category) = await ArrangeAsync();
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var page = await ListAsync(factory.CreateClient(), "search=%25_%25");

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task Search_finds_a_literal_underscore_and_not_a_lookalike()
    {
        var (staff, category) = await ArrangeAsync();
        var token = Token();
        var literal = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Balm {token}_a_b" });
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Balm {token}XaXb" });

        var page = await ListAsync(factory.CreateClient(), $"search={token}_a_b");

        Assert.Equal(literal.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task Filters_by_category_and_product_type()
    {
        var (staff, category) = await ArrangeAsync();
        var medicine = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var device = await TestData.CreateProductAsync(staff,
            TestData.Product(category.Id) with { ProductType = ProductType.MedicalEquipment });

        var devices = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&type=MedicalEquipment");
        var medicines = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&type=Pharmacy");

        Assert.Equal(device.Id, Assert.Single(devices.Items).Id);
        Assert.Equal(medicine.Id, Assert.Single(medicines.Items).Id);
    }

    [Fact]
    public async Task Paging_defaults_and_page_size_is_capped()
    {
        var (staff, category) = await ArrangeAsync();
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"P{i}" });

        var defaults = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}");
        var capped = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&pageSize=1000");
        var second = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&page=2&pageSize=2");

        Assert.Equal(12, defaults.PageSize);
        Assert.Equal(48, capped.PageSize);
        Assert.Equal(3, second.Total);
        Assert.Single(second.Items);
    }

    [Fact]
    public async Task An_absurdly_large_page_number_does_not_overflow_the_offset()
    {
        var response = await factory.CreateClient().GetAsync("/api/catalog/products?page=2147483647");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await response.ReadAsAsync<PagedResult<CatalogProductDto>>()).Items);
    }

    [Fact]
    public async Task Detail_by_slug_returns_the_product_including_the_prescription_flag()
    {
        var (staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with
        {
            IsPrescriptionOnly = true,
            Description = "Take with food.",
        });

        var response = await factory.CreateClient().GetAsync($"/api/catalog/products/{product.Slug}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.ReadAsAsync<CatalogProductDto>();
        Assert.Equal(product.Id, dto.Id);
        Assert.True(dto.IsPrescriptionOnly);
        Assert.Equal("Take with food.", dto.Description);
        Assert.Equal(category.Name, dto.CategoryName);
    }

    [Fact]
    public async Task Detail_returns_404_for_unknown_or_unpublished_products()
    {
        var (staff, category) = await ArrangeAsync();
        var hidden = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { IsPublished = false });
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/catalog/products/{hidden.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/catalog/products/does-not-exist")).StatusCode);
    }

    [Fact]
    public async Task Categories_only_include_those_with_published_products_and_count_them()
    {
        var (staff, withProducts) = await ArrangeAsync();
        var onlyHidden = await TestData.CreateCategoryAsync(staff);
        await TestData.CreateProductAsync(staff, TestData.Product(withProducts.Id));
        await TestData.CreateProductAsync(staff, TestData.Product(withProducts.Id));
        await TestData.CreateProductAsync(staff, TestData.Product(withProducts.Id) with { IsPublished = false });
        await TestData.CreateProductAsync(staff, TestData.Product(onlyHidden.Id) with { IsPublished = false });

        var categories = await (await factory.CreateClient().GetAsync("/api/catalog/categories"))
            .ReadAsAsync<List<CatalogCategoryDto>>();

        Assert.Equal(2, categories.Single(c => c.Id == withProducts.Id).ProductCount);
        Assert.DoesNotContain(categories, c => c.Id == onlyHidden.Id);
    }
}
