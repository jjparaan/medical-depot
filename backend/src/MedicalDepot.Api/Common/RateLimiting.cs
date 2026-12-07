using System.Threading.RateLimiting;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Common;

public static class RateLimiting
{
    /// <summary>Fixed one-minute windows per client IP for the inquiry and login endpoints; a rejected request gets 429.</summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // The inquiry limit is a system setting (read from the in-memory cache per request); the login limit stays on configuration.
            options.AddPolicy(RateLimitPolicies.Inquiries, context => PerClientFixedWindow(
                context,
                context.RequestServices.GetRequiredService<ISystemSettings>().GetInt(SettingNames.InquiryMaxPerMinutePerVisitor)));
            options.AddPolicy(RateLimitPolicies.Login, context => PerClientFixedWindow(
                context,
                context.RequestServices.GetRequiredService<IConfiguration>().GetValue("RateLimiting:LoginPerMinute", 10)));
        });

    // The limit is read per request, but a client's limiter is created on its first request and keeps that limit until it
    // goes idle, so a changed limit applies to new clients and after a quiet minute.
    private static RateLimitPartition<string> PerClientFixedWindow(HttpContext context, int limit)
    {
        // The inquiry limit comes from the settings cache, which already guarantees 1-1000; the clamp still protects the login limit, which is raw configuration.
        var permitLimit = Math.Max(1, limit);
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
    }
}
