using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Dashboard;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Inquiries;
using MedicalDepot.Api.Inventory;
using MedicalDepot.Api.Users;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The connection string is read lazily so test hosts can override configuration after Program starts.
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddMedicalDepotAuth();

// Problem-details bodies for 4xx/5xx, and a handler that maps binding failures to field-keyed validation errors.
// ThrowOnBadRequest is switched on in every environment so those failures reach the handler (it defaults to Development only).
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

// Only applied when ForwardedHeaders:Enabled is true (see below). The proxy lists are cleared because the reverse proxy
// is not necessarily on loopback; only enable this when the API is reachable exclusively through that proxy.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(InquiryEndpoints.RateLimitPolicy, context => PerClientFixedWindow(context, "RateLimiting:InquiriesPerMinute", 10));
    options.AddPolicy(AuthEndpoints.LoginRateLimitPolicy, context => PerClientFixedWindow(context, "RateLimiting:LoginPerMinute", 10));
});

static RateLimitPartition<string> PerClientFixedWindow(HttpContext context, string configKey, int defaultLimit)
{
    // Read per request so the limit can be changed through configuration (and overridden in tests).
    var permitLimit = Math.Max(1, context.RequestServices.GetRequiredService<IConfiguration>().GetValue(configKey, defaultLimit));
    return RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
}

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

// Opt-in: trust X-Forwarded-For/-Proto from the reverse proxy so rate limiting sees real client IPs.
// Must run before the rate limiter.
if (app.Configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
    app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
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
