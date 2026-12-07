using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MedicalDepot.Api.Auth;
using MedicalDepot.Application.Auth;
using MedicalDepot.Domain.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MedicalDepot.Api.Tests;

/// <summary>Error responses as a production host serves them (the default test host runs as Development).</summary>
public class ErrorShapeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private WebApplicationFactory<Program> Production() =>
        factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("json", response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").Clone();
    }

    private async Task<HttpClient> StaffClientAsync(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        var username = await factory.CreateUserAsync(Roles.Staff);
        var response = await client.PostJsonAsync("/api/auth/login", new { username, password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    [Fact]
    public async Task A_json_binding_failure_is_a_field_keyed_validation_problem()
    {
        using var host = Production();
        var staff = await StaffClientAsync(host);

        var response = await staff.PostAsync("/api/admin/products",
            Json("""{"sku":"A","name":"B","categoryId":"","productType":"Pharmacy","price":1,"costPrice":1,"reorderLevel":0}"""));

        var errors = await ErrorsAsync(response);
        Assert.True(errors.TryGetProperty("categoryId", out var messages));
        Assert.NotEmpty(messages.EnumerateArray());
    }

    [Fact]
    public async Task Malformed_json_is_a_validation_problem_not_an_empty_400()
    {
        using var host = Production();

        var response = await host.CreateClient().PostAsync("/api/auth/login", Json("{not json"));

        var errors = await ErrorsAsync(response);
        Assert.True(errors.TryGetProperty("request", out _));
    }

    [Fact]
    public async Task An_unparsable_query_value_is_a_validation_problem()
    {
        using var host = Production();

        var response = await host.CreateClient().GetAsync("/api/catalog/products?categoryId=not-a-guid");

        var errors = await ErrorsAsync(response);
        Assert.True(errors.TryGetProperty("request", out _));
    }

    [Fact]
    public async Task Status_codes_without_a_body_get_a_problem_details_body()
    {
        using var host = Production();

        var response = await host.CreateClient().GetAsync("/api/catalog/products/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
