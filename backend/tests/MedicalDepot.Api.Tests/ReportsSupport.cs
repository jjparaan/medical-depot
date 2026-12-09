using System.Net;
using System.Net.Http.Headers;
using MedicalDepot.Application.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// Arranging data and a frozen clock for the report tests. Every report test starts with <see cref="ClearInquiriesAsync"/>,
/// so it sees only its own inquiries in the class's shared database.
/// </summary>
internal static class ReportsSupport
{
    /// <summary>The real time, truncated to the second, so tokens issued under a frozen clock stay valid.</summary>
    public static DateTimeOffset Now() =>
        new(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, TimeSpan.Zero);

    public static Task ClearInquiriesAsync(ApiFactory factory) =>
        factory.WithDbAsync(db => db.Inquiries.ExecuteDeleteAsync());

    /// <summary>A host that shares the factory's database but reads time from <paramref name="clock"/>.</summary>
    public static WebApplicationFactory<Program> HostAt(ApiFactory factory, MutableClock clock) =>
        factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));

    /// <summary>A client signed in as the seeded owner (who holds reports) on <paramref name="host"/>.</summary>
    public static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/login",
            new { username = ApiFactory.OwnerUsername, password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    /// <summary>Writes a product (in its own category) and, unless <paramref name="stock"/> is 0, one stock movement for it.</summary>
    public static async Task<Product> AddProductAsync(ApiFactory factory, string name, int stock = 100, int reorderLevel = 5)
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product
        {
            Sku = TestData.NewSku(),
            Name = name,
            Slug = "p-" + Guid.NewGuid().ToString("N"),
            ProductType = ProductType.Pharmacy,
            Price = 10m,
            CostPrice = 5m,
            ReorderLevel = reorderLevel,
            IsPublished = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await factory.WithDbAsync(async db =>
        {
            var category = new Category { Name = "Cat " + Guid.NewGuid().ToString("N"), Slug = "c-" + Guid.NewGuid().ToString("N") };
            db.Categories.Add(category);
            product.CategoryId = category.Id;
            db.Products.Add(product);
            if (stock != 0)
                db.StockMovements.Add(new StockMovement
                {
                    ProductId = product.Id, QuantityChange = stock, Reason = StockReason.Received, CreatedBy = "test", CreatedAt = now,
                });
            await db.SaveChangesAsync();
        });
        return product;
    }

    /// <summary>Writes an inquiry created at <paramref name="createdAt"/> with one line per (product, quantity) pair.</summary>
    public static Task AddInquiryAsync(
        ApiFactory factory, DateTimeOffset createdAt, InquiryStatus status, params (Product Product, int Quantity)[] lines) =>
        factory.WithDbAsync(async db =>
        {
            var inquiry = new Inquiry
            {
                CustomerName = "Customer " + Guid.NewGuid().ToString("N")[..6],
                Phone = "0917" + Random.Shared.Next(1_000_000, 9_999_999),
                Status = status,
                CreatedAt = createdAt,
            };
            foreach (var (product, quantity) in lines)
                inquiry.Items.Add(new InquiryItem { ProductId = product.Id, ProductName = product.Name, Quantity = quantity });
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

    public static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsAsync<T>();
    }

    /// <summary>The validation errors (field to messages) of a 400 response.</summary>
    public static async Task<Dictionary<string, string[]>> BadRequestErrorsAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await SettingsApi.ErrorsAsync(response);
    }
}
