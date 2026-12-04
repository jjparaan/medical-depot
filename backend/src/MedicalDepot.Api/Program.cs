using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Dashboard;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Inquiries;
using MedicalDepot.Api.Inventory;
using MedicalDepot.Api.Users;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The connection string is read lazily so test hosts can override configuration after Program starts.
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddMedicalDepotAuth();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(InquiryEndpoints.RateLimitPolicy, context =>
    {
        // Read per request so the limit can be changed through configuration (and overridden in tests).
        var permitLimit = context.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:InquiriesPerMinute", 10);
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
    });
});

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

using (var scope = app.Services.CreateScope())
{
    await IdentitySeeder.SeedAsync(scope.ServiceProvider, app.Configuration);
}

if (app.Configuration.GetValue<bool>("Seed:DemoData"))
{
    using var scope = app.Services.CreateScope();
    await DemoDataSeeder.SeedAsync(
        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
        scope.ServiceProvider.GetRequiredService<TimeProvider>());
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapAuth();
app.MapUsers();
app.MapAdminCatalog();
app.MapStock();
app.MapPublicCatalog();
app.MapInquiries();
app.MapDashboard();

app.Run();

public partial class Program;
