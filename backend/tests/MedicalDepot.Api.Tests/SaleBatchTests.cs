using System.Net;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class SaleBatchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    [Fact]
    public async Task A_sale_takes_the_soonest_expiring_batch_first_and_spills_into_the_next()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "LATE", Today.AddDays(200));
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "SOON", Today.AddDays(20));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 6);

        var response = await BatchSupport.SellAsync(staff, inquiryId, itemId, 6);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal(0, balances["SOON"]);
        Assert.Equal(8, balances["LATE"]);
    }

    [Fact]
    public async Task A_batch_with_no_expiry_date_is_sold_last()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 5);
        var request = new MedicalDepot.Application.Catalog.ProductRequest(
            product.Sku, product.Name, product.GenericName, product.Manufacturer, product.Description, product.CategoryId, product.ProductType,
            product.Price, product.CostPrice, product.IsPrescriptionOnly, product.IsPublished, product.ImageUrl, product.ReorderLevel, true);
        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request); // creates the OPENING batch (5, no expiry)
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "DATED", Today.AddDays(300));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 3);

        await BatchSupport.SellAsync(staff, inquiryId, itemId, 3);

        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal(2, balances["DATED"]);
        Assert.Equal(5, balances["OPENING"]);
    }

    [Fact]
    public async Task An_expired_batch_is_never_sold_and_the_sale_fails_when_unexpired_stock_is_short()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "OLD", Today.AddDays(5));
        await BatchSupport.ReceiveAsync(staff, product.Id, 2, "NEW", Today.AddDays(100));
        var old = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, Today.AddDays(-1));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 3);

        var response = await BatchSupport.SellAsync(staff, inquiryId, itemId, 3);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains($"Not enough unexpired stock for {product.Name}. Available: 2.", await response.Content.ReadAsStringAsync());
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal((10, 2), (balances["OLD"], balances["NEW"])); // nothing was written
    }

    [Fact]
    public async Task A_batch_is_still_sellable_on_its_expiry_date()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 3, "TODAY", Today);
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 2);

        var response = await BatchSupport.SellAsync(staff, inquiryId, itemId, 2);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Voiding_a_sale_returns_the_units_to_the_batches_they_came_from()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "LATE", Today.AddDays(200));
        await BatchSupport.ReceiveAsync(staff, product.Id, 4, "SOON", Today.AddDays(20));
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 6);
        var sale = await (await BatchSupport.SellAsync(staff, inquiryId, itemId, 6)).ReadAsAsync<SaleDto>();

        var voided = await owner.PostJsonAsync($"/api/admin/sales/{sale.Id}/void", new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
        var balances = await BatchSupport.BalancesAsync(factory, product.Id);
        Assert.Equal((4, 10), (balances["SOON"], balances["LATE"]));
    }

    [Fact]
    public async Task Voiding_an_old_sale_of_a_product_that_is_tracked_now_returns_the_units_to_the_opening_batch()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 10);
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 4);
        var sale = await (await BatchSupport.SellAsync(staff, inquiryId, itemId, 4)).ReadAsAsync<SaleDto>(); // 6 left, no batches
        var request = new MedicalDepot.Application.Catalog.ProductRequest(
            product.Sku, product.Name, product.GenericName, product.Manufacturer, product.Description, product.CategoryId, product.ProductType,
            product.Price, product.CostPrice, product.IsPrescriptionOnly, product.IsPublished, product.ImageUrl, product.ReorderLevel, true);
        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request); // OPENING holds 6

        await owner.PostJsonAsync($"/api/admin/sales/{sale.Id}/void", new VoidSaleRequest("Mistake"));

        Assert.Equal(10, (await BatchSupport.BalancesAsync(factory, product.Id))["OPENING"]);
    }

    [Fact]
    public async Task Voiding_a_sale_of_everything_sold_before_tracking_creates_the_opening_batch_for_the_returned_units()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 4);
        var (inquiryId, itemId) = await BatchSupport.InquiryForAsync(factory, product.Id, 4);
        var sale = await (await BatchSupport.SellAsync(staff, inquiryId, itemId, 4)).ReadAsAsync<SaleDto>(); // 0 left
        var request = new MedicalDepot.Application.Catalog.ProductRequest(
            product.Sku, product.Name, product.GenericName, product.Manufacturer, product.Description, product.CategoryId, product.ProductType,
            product.Price, product.CostPrice, product.IsPrescriptionOnly, product.IsPublished, product.ImageUrl, product.ReorderLevel, true);
        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request); // no stock, so no OPENING batch yet
        Assert.Empty(await BatchSupport.BalancesAsync(factory, product.Id));

        var voided = await owner.PostJsonAsync($"/api/admin/sales/{sale.Id}/void", new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
        Assert.Equal(new Dictionary<string, int> { ["OPENING"] = 4 }, await BatchSupport.BalancesAsync(factory, product.Id));
        Assert.Equal(4, await SalesSupport.OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task Voiding_a_sale_with_two_lines_of_one_untracked_era_product_adds_the_opening_batch_once()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var owner = await factory.ClientAsync(Roles.Owner);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);
        await TestData.AddStockAsync(factory, product.Id, 5);
        // The public API merges repeated products, so two lines of one product only exist when inserted directly.
        var inquiry = new Inquiry { CustomerName = "Maria Santos", Phone = "0917 123 4567", CreatedAt = DateTimeOffset.UtcNow };
        inquiry.Items.Add(new InquiryItem { ProductId = product.Id, ProductName = product.Name, Quantity = 2 });
        inquiry.Items.Add(new InquiryItem { ProductId = product.Id, ProductName = product.Name, Quantity = 3 });
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });
        var items = inquiry.Items;
        var sold = await staff.PostJsonAsync($"/api/admin/inquiries/{inquiry.Id}/sale",
            new RecordSaleRequest(items.Select(i => new SaleLineRequest(i.Id, i.Quantity, 6.00m)).ToList()));
        Assert.Equal(HttpStatusCode.Created, sold.StatusCode);
        var sale = await sold.ReadAsAsync<SaleDto>(); // 0 left, two lines, no allocations
        var request = new MedicalDepot.Application.Catalog.ProductRequest(
            product.Sku, product.Name, product.GenericName, product.Manufacturer, product.Description, product.CategoryId, product.ProductType,
            product.Price, product.CostPrice, product.IsPrescriptionOnly, product.IsPublished, product.ImageUrl, product.ReorderLevel, true);
        await staff.PutJsonAsync($"/api/admin/products/{product.Id}", request);

        var voided = await owner.PostJsonAsync($"/api/admin/sales/{sale.Id}/void", new VoidSaleRequest("Mistake"));

        Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
        Assert.Equal(new Dictionary<string, int> { ["OPENING"] = 5 }, await BatchSupport.BalancesAsync(factory, product.Id));
    }

    [Fact]
    public async Task A_product_that_does_not_track_expiry_sells_as_before()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 2, Stock: 5));

        var response = await BatchSupport.SellAsync(staff, inquiryId, lines[0].ItemId, 2);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(3, await SalesSupport.OnHandAsync(staff, lines[0].Product.Id));
    }
}
