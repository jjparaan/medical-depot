using System.Net;
using System.Net.Http.Headers;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

/// <summary>A product's uploaded photo: what is accepted, how it is served, what <c>imageUrl</c> says and what is audited.</summary>
public class ProductPhotoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int MaxBytes = 1_048_576;
    private const string OldLink = "https://example.com/old.png";

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Webp = [.. "RIFF"u8, 4, 0, 0, 0, .. "WEBP"u8, 1, 2];

    private static string AdminUrl(Guid id) => $"/api/admin/products/{id}/photo";
    private static string PublicUrl(Guid id) => $"/api/catalog/products/{id}/photo";

    private static ByteArrayContent Body(byte[] bytes, string declared = "image/jpeg")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(declared);
        return content;
    }

    private async Task<(HttpClient Staff, AdminProductDto Product)> ArrangeAsync()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff,
            TestData.Product(category.Id) with { Name = $"Photo {Guid.NewGuid():N}" });
        return (staff, product);
    }

    private static async Task<AdminProductDto> UploadAsync(HttpClient staff, Guid id, byte[] bytes)
    {
        var response = await staff.PutAsync(AdminUrl(id), Body(bytes));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsAsync<AdminProductDto>();
    }

    private Task SetOldLinkAsync(Guid id) =>
        factory.WithDbAsync(db => db.Products.Where(p => p.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ImageUrl, OldLink)));

    private Task<int> PhotoRowsAsync(Guid id) =>
        factory.WithDbAsync(db => db.ProductPhotos.CountAsync(p => p.ProductId == id));

    private Task<List<AuditEntry>> PhotoEntriesAsync(Guid id)
    {
        var target = id.ToString();
        return factory.WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(a => a.TargetId == target && a.Action.StartsWith("product.photo_")).OrderBy(a => a.At).ToListAsync());
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    public async Task An_uploaded_photo_is_served_anonymously_with_its_detected_type_and_cache_headers(string type)
    {
        var bytes = type switch { "image/png" => Png, "image/webp" => Webp, _ => Jpeg };
        var (staff, product) = await ArrangeAsync();

        var response = await staff.PutAsync(AdminUrl(product.Id), Body(bytes, "application/octet-stream"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<AdminProductDto>();
        Assert.Matches($@"^/api/catalog/products/{product.Id}/photo\?v=\d+$", updated.ImageUrl);
        var photo = await (await factory.ClientAsync()).GetAsync(updated.ImageUrl);
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.Equal(bytes, await photo.Content.ReadAsByteArrayAsync());
        Assert.Equal(type, photo.Content.Headers.ContentType!.MediaType);
        Assert.Equal("public, max-age=31536000, immutable", photo.Headers.GetValues("Cache-Control").Single());
        Assert.Equal("nosniff", photo.Headers.GetValues("X-Content-Type-Options").Single());
    }

    public static TheoryData<byte[]> RefusedBodies() => new()
    {
        "just some text"u8.ToArray(),
        Array.Empty<byte>(),
        JpegOfSize(MaxBytes + 1),
    };

    private static byte[] JpegOfSize(int size)
    {
        var bytes = new byte[size];
        Jpeg.CopyTo(bytes, 0);
        return bytes;
    }

    [Theory]
    [MemberData(nameof(RefusedBodies), DisableDiscoveryEnumeration = true)]
    public async Task A_body_that_is_not_an_acceptable_photo_is_refused_and_stores_nothing(byte[] bytes)
    {
        var (staff, product) = await ArrangeAsync();

        var response = await staff.PutAsync(AdminUrl(product.Id), Body(bytes));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"photo\"", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await PhotoRowsAsync(product.Id));
        Assert.Empty(await PhotoEntriesAsync(product.Id));
        Assert.Null((await (await staff.GetAsync($"/api/admin/products/{product.Id}")).ReadAsAsync<AdminProductDto>()).ImageUrl);
    }

    /// <summary>A body that cannot say how long it is, so it is sent without <c>Content-Length</c>.</summary>
    private sealed class UnsizedContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>Notes the <c>Content-Length</c> the server received with each upload.</summary>
    private sealed class DeclaredLengthFilter(List<long?> seen) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, proceed) =>
            {
                if (HttpMethods.IsPut(context.Request.Method)) seen.Add(context.Request.ContentLength);
                return proceed(context);
            });
            next(app);
        };
    }

    [Fact]
    public async Task A_body_over_one_megabyte_with_no_declared_length_is_refused_and_stores_nothing()
    {
        var (staff, product) = await ArrangeAsync();
        var declared = new List<long?>();
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddSingleton<IStartupFilter>(new DeclaredLengthFilter(declared))));
        // The server's own client: the factory's redirect handler buffers bodies, which would give them a length.
        var client = host.Server.CreateClient();
        client.DefaultRequestHeaders.Authorization = staff.DefaultRequestHeaders.Authorization;

        var response = await client.PutAsync(AdminUrl(product.Id), new UnsizedContent(JpegOfSize(MaxBytes + 4096)));

        Assert.Null(Assert.Single(declared));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"photo\"", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, await PhotoRowsAsync(product.Id));
    }

    [Fact]
    public async Task Two_first_uploads_at_once_both_succeed_and_leave_one_row()
    {
        var (staff, product) = await ArrangeAsync();

        var responses = await Task.WhenAll(new[] { Jpeg, Png }
            .Select(bytes => staff.PutAsync(AdminUrl(product.Id), Body(bytes))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await PhotoRowsAsync(product.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?v=")]
    public async Task An_address_without_a_version_must_not_be_cached(string query)
    {
        var (staff, product) = await ArrangeAsync();
        await UploadAsync(staff, product.Id, Jpeg);

        var photo = await (await factory.ClientAsync()).GetAsync(PublicUrl(product.Id) + query);

        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.Equal("no-cache", photo.Headers.GetValues("Cache-Control").Single());
        Assert.Equal("nosniff", photo.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task A_photo_of_exactly_one_megabyte_is_accepted()
    {
        var (staff, product) = await ArrangeAsync();

        await UploadAsync(staff, product.Id, JpegOfSize(MaxBytes));

        Assert.Equal(MaxBytes, (await (await staff.GetAsync(PublicUrl(product.Id))).Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task A_second_upload_replaces_the_bytes_and_changes_the_version()
    {
        var (staff, product) = await ArrangeAsync();
        var first = await UploadAsync(staff, product.Id, Jpeg);

        var second = await UploadAsync(staff, product.Id, Png);

        Assert.NotEqual(first.ImageUrl, second.ImageUrl);
        Assert.Equal(Png, await (await staff.GetAsync(second.ImageUrl)).Content.ReadAsByteArrayAsync());
        Assert.Equal(1, await PhotoRowsAsync(product.Id));
    }

    [Fact]
    public async Task Removing_clears_the_photo_and_the_old_link_and_a_second_removal_records_nothing()
    {
        var (staff, product) = await ArrangeAsync();
        await SetOldLinkAsync(product.Id);
        await UploadAsync(staff, product.Id, Jpeg);

        var response = await staff.DeleteAsync(AdminUrl(product.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await response.ReadAsAsync<AdminProductDto>()).ImageUrl);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(PublicUrl(product.Id))).StatusCode);
        Assert.Equal(0, await PhotoRowsAsync(product.Id));

        Assert.Equal(HttpStatusCode.OK, (await staff.DeleteAsync(AdminUrl(product.Id))).StatusCode);
        Assert.Single(await PhotoEntriesAsync(product.Id), e => e.Action == "product.photo_removed");
    }

    [Fact]
    public async Task Removing_an_old_link_alone_clears_it()
    {
        var (staff, product) = await ArrangeAsync();
        await SetOldLinkAsync(product.Id);

        var response = await staff.DeleteAsync(AdminUrl(product.Id));

        Assert.Null((await response.ReadAsAsync<AdminProductDto>()).ImageUrl);
        Assert.Single(await PhotoEntriesAsync(product.Id));
    }

    [Fact]
    public async Task An_unknown_product_is_not_found()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await staff.PutAsync(AdminUrl(id), Body(Jpeg))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.DeleteAsync(AdminUrl(id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(PublicUrl(id))).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_product_row_removes_its_photo_row()
    {
        var (staff, product) = await ArrangeAsync();
        await UploadAsync(staff, product.Id, Jpeg);

        await factory.WithDbAsync(db => db.Products.Where(p => p.Id == product.Id).ExecuteDeleteAsync());

        Assert.Equal(0, await PhotoRowsAsync(product.Id));
    }

    [Fact]
    public async Task Upload_and_removal_need_the_products_permission()
    {
        var (_, product) = await ArrangeAsync();
        var anonymous = await factory.ClientAsync();
        // A custom role without any grant.
        var username = await factory.CreateUserAsync(await factory.CreateCustomRoleAsync());
        var outsider = factory.CreateClient();
        var login = await (await outsider.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password }))
            .ReadAsAsync<LoginResponse>();
        outsider.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsync(AdminUrl(product.Id), Body(Jpeg))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync(AdminUrl(product.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.PutAsync(AdminUrl(product.Id), Body(Jpeg))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.DeleteAsync(AdminUrl(product.Id))).StatusCode);
        Assert.Equal(0, await PhotoRowsAsync(product.Id));
    }

    [Fact]
    public async Task The_lists_and_the_product_page_give_the_photo_address_else_the_old_link_else_nothing()
    {
        var (staff, withPhoto) = await ArrangeAsync();
        var (_, withLink) = await ArrangeAsync();
        var (_, bare) = await ArrangeAsync();
        await SetOldLinkAsync(withPhoto.Id);
        var address = (await UploadAsync(staff, withPhoto.Id, Jpeg)).ImageUrl;
        await SetOldLinkAsync(withLink.Id);
        var anonymous = await factory.ClientAsync();

        foreach (var (product, expected) in new[] { (withPhoto, address), (withLink, OldLink), (bare, null) })
        {
            var search = $"?search={Uri.EscapeDataString(product.Name)}";
            var listed = await (await anonymous.GetAsync("/api/catalog/products" + search))
                .ReadAsAsync<PagedResult<CatalogProductDto>>();
            var page = await (await anonymous.GetAsync($"/api/catalog/products/{product.Slug}")).ReadAsAsync<CatalogProductDto>();
            var admin = await (await staff.GetAsync("/api/admin/products" + search)).ReadAsAsync<PagedResult<AdminProductDto>>();

            Assert.Equal(expected, Assert.Single(listed.Items).ImageUrl);
            Assert.Equal(expected, page.ImageUrl);
            Assert.Equal(expected, Assert.Single(admin.Items).ImageUrl);
        }
    }

    [Fact]
    public async Task Editing_a_product_leaves_its_photo_and_old_link_alone()
    {
        var (staff, product) = await ArrangeAsync();
        await SetOldLinkAsync(product.Id);
        var address = (await UploadAsync(staff, product.Id, Jpeg)).ImageUrl;
        var before = await factory.WithDbAsync(db => db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id));

        var response = await staff.PutJsonAsync($"/api/admin/products/{product.Id}",
            TestData.Product(product.CategoryId, product.Sku) with { Name = "Renamed " + product.Name });

        Assert.Equal(address, (await response.ReadAsAsync<AdminProductDto>()).ImageUrl);
        var after = await factory.WithDbAsync(db => db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id));
        Assert.Equal(before.PhotoUpdatedAt, after.PhotoUpdatedAt);
        Assert.Equal(OldLink, after.ImageUrl);
    }

    [Fact]
    public async Task Upload_replacement_and_removal_write_one_audit_entry_each()
    {
        var (staff, product) = await ArrangeAsync();

        await UploadAsync(staff, product.Id, Jpeg);
        await UploadAsync(staff, product.Id, Png);
        (await staff.DeleteAsync(AdminUrl(product.Id))).EnsureSuccessStatusCode();

        var entries = await PhotoEntriesAsync(product.Id);
        Assert.Equal(
            new (string, string)[]
            {
                ("product.photo_uploaded", $"Added a photo to {product.Name}"),
                ("product.photo_uploaded", $"Replaced the photo of {product.Name}"),
                ("product.photo_removed", $"Removed the photo of {product.Name}"),
            },
            entries.Select(e => (e.Action, e.Summary)));
        Assert.All(entries, e =>
        {
            Assert.Equal(AuditAreas.Products, e.Area);
            Assert.Equal(product.Name, e.TargetLabel);
            Assert.Empty(e.Changes);
        });
    }
}
