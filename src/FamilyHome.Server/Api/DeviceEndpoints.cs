using System.Reflection;
using FamilyHome.Server.Security;
using FamilyHome.Shared.Api;
using Microsoft.Extensions.Options;

namespace FamilyHome.Server.Api;

public static class DeviceEndpoints
{
    /// <summary>
    /// Endpoints without a device certificate. Extending this list is security-relevant and is enforced by the
    /// endpoint inventory test (openspec/specs/contribution-workflow/spec.md).
    /// </summary>
    public static readonly IReadOnlySet<string> PublicRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "/.well-known/assetlinks.json",
        "/health", // only in the internal container network; the proxy does not forward it
    };

    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/.well-known/assetlinks.json", (IOptions<SecurityOptions> options) => Results.Json(new[]
        {
            new
            {
                relation = new[] { "delegate_permission/common.get_login_creds" },
                target = new
                {
                    @namespace = "android_app",
                    package_name = options.Value.AppPackageName,
                    sha256_cert_fingerprints = options.Value.AppSigningCertFingerprints,
                },
            },
        })).AllowAnonymous();

        // Setup, join and certificate renewal come with enrollment (docs/BACKLOG.md, 14aab0cb, 861ffbbc, 04bffcf2); their
        // public routes go through the rate limit policy SecurityExtensions.AuthRateLimitPolicy
        var device = app.MapGroup(ApiVersions.Prefix).RequireAuthorization();

        device.MapGet("/info", (IOptions<SecurityOptions> options) => Results.Ok(new ServerInfo(
            typeof(DeviceEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0",
            ApiVersions.Current,
            options.Value.MinAppVersion,
            ["sync.v1"])));

        return app;
    }
}
