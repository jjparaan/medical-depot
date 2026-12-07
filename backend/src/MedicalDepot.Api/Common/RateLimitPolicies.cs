namespace MedicalDepot.Api.Common;

/// <summary>Names of the rate-limiting policies registered in Program.cs.</summary>
public static class RateLimitPolicies
{
    /// <summary>Per client IP; the limit is the inquiry_max_per_minute_per_visitor system setting.</summary>
    public const string Inquiries = "inquiries";

    /// <summary>Per client IP; the limit is the RateLimiting:LoginPerMinute configuration value (default 10).</summary>
    public const string Login = "login";
}
