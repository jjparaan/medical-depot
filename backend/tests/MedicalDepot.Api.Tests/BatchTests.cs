using System.Net;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class BatchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static DateOnly Today => BatchSupport.Today;

    private static async Task<string> BodyAsync(HttpResponseMessage r) => await r.Content.ReadAsStringAsync();

    [Fact]
    public async Task Receiving_creates_a_batch_and_a_matching_lot_with_the_same_expiry_tops_it_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        Assert.Equal(HttpStatusCode.Created, (await BatchSupport.ReceiveAsync(staff, product.Id, 10, "A1", Today.AddDays(60))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await BatchSupport.ReceiveAsync(staff, product.Id, 5, " a1 ", Today.AddDays(60))).StatusCode);

        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        Assert.Equal("A1", batch.LotNumber);
        Assert.Equal(15, batch.Quantity);
        Assert.Equal(Today.AddDays(60), batch.ExpiryDate);
    }

    [Fact]
    public async Task The_same_lot_with_a_different_expiry_date_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 10, "A1", Today.AddDays(60));

        var response = await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(90));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await BodyAsync(response);
        Assert.Contains("expiryDate", body);
        Assert.Contains($"Lot A1 already expires on {Today.AddDays(60):yyyy-MM-dd}.", body);
    }

    [Theory]
    [InlineData(null, 30, "lotNumber")]
    [InlineData("  ", 30, "lotNumber")]
    [InlineData("L", -1, "expiryDate")]
    [InlineData("L", 7400, "expiryDate")]
    public async Task Receiving_validates_the_lot_and_the_expiry_date(string? lot, int days, string field)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        var response = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id),
            new StockMovementRequest(5, StockReason.Received, null, LotNumber: lot, ExpiryDate: Today.AddDays(days)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await BodyAsync(response));
    }

    [Fact]
    public async Task Receiving_a_tracked_product_without_a_lot_or_expiry_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);

        var response = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(5, StockReason.Received, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await BodyAsync(response);
        Assert.Contains("lotNumber", body);
        Assert.Contains("expiryDate", body);
    }

    [Fact]
    public async Task Other_movements_of_a_tracked_product_need_a_batch_of_that_product_and_cannot_overdraw_it()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        var other = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(60));
        await BatchSupport.ReceiveAsync(staff, other.Id, 5, "Z9", Today.AddDays(60));
        var batch = Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id));
        var foreign = Assert.Single(await BatchSupport.BatchesAsync(staff, other.Id));

        var none = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-1, StockReason.Damaged, null));
        var wrong = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-1, StockReason.Damaged, null, BatchId: foreign.Id));
        var over = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-6, StockReason.Damaged, null, BatchId: batch.Id));
        var ok = await staff.PostJsonAsync(BatchSupport.StockUrl(product.Id), new StockMovementRequest(-2, StockReason.Damaged, null, BatchId: batch.Id));

        Assert.Contains("Choose a batch.", await BodyAsync(none));
        Assert.Contains("Batch not found for this product.", await BodyAsync(wrong));
        Assert.Contains("Not enough stock in this batch. In batch: 5.", await BodyAsync(over));
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal(3, Assert.Single(await BatchSupport.BatchesAsync(staff, product.Id)).Quantity);
    }

    [Fact]
    public async Task A_product_that_does_not_track_expiry_refuses_a_batch_or_lot()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff, tracks: false);

        var response = await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(30));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("This product does not track expiry.", await BodyAsync(response));
    }

    [Fact]
    public async Task The_movement_history_names_the_lot()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 5, "A1", Today.AddDays(30));

        var history = await (await staff.GetAsync(BatchSupport.StockUrl(product.Id))).ReadAsAsync<List<StockMovementDto>>();

        Assert.Equal("A1", Assert.Single(history).LotNumber);
    }

    [Fact]
    public async Task Batches_are_listed_soonest_expiry_first_with_no_expiry_last_and_a_status()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "LATE", Today.AddDays(400));
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "SOON", Today.AddDays(10));
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "OLD", Today.AddDays(5));
        var old = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "OLD");
        await BatchSupport.SetExpiryAsync(staff, product.Id, old, Today.AddDays(-1));

        var batches = await BatchSupport.BatchesAsync(staff, product.Id);

        Assert.Equal(["OLD", "SOON", "LATE"], batches.Select(b => b.LotNumber));
        Assert.Equal([BatchStatus.Expired, BatchStatus.ExpiringSoon, BatchStatus.Ok], batches.Select(b => b.Status));
    }

    [Fact]
    public async Task A_batch_can_be_edited_and_its_lot_stays_unique_per_product()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var product = await BatchSupport.TrackedProductAsync(staff);
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "A1", Today.AddDays(30));
        await BatchSupport.ReceiveAsync(staff, product.Id, 1, "B2", Today.AddDays(40));
        var a1 = (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "A1");
        var url = $"{BatchSupport.BatchesUrl(product.Id)}/{a1.Id}";

        var clash = await staff.PutJsonAsync(url, new BatchRequest("b2", Today.AddDays(30)));
        var noDate = await staff.PutJsonAsync(url, new BatchRequest("A1", null));
        var ok = await staff.PutJsonAsync(url, new BatchRequest("A1-NEW", Today.AddDays(31)));
        var missing = await staff.PutJsonAsync($"{BatchSupport.BatchesUrl(product.Id)}/{Guid.NewGuid()}", new BatchRequest("X", Today));

        Assert.Equal(HttpStatusCode.BadRequest, clash.StatusCode);
        Assert.Contains("Lot b2 already exists for this product.", await BodyAsync(clash));
        Assert.Contains("expiryDate", await BodyAsync(noDate));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("A1-NEW", (await ok.ReadAsAsync<BatchDto>()).LotNumber);
        Assert.Equal(Today.AddDays(31), (await BatchSupport.BatchesAsync(staff, product.Id)).Single(b => b.LotNumber == "A1-NEW").ExpiryDate);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Listing_batches_of_an_unknown_product_is_a_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(BatchSupport.BatchesUrl(Guid.NewGuid()))).StatusCode);
    }
}
