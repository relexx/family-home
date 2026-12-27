namespace FamilyHome.Shared.Api;

/// <summary>
/// Version and capability negotiation between the app and the self-hosted server (docs/SECURITY-CONCEPT.md chapter 5.1).
/// </summary>
public sealed record ServerInfo(string ServerVersion, int ApiVersion, string MinAppVersion, IReadOnlyList<string> Capabilities);

public static class ApiVersions
{
    public const int Current = 1;
    public const string Prefix = "/api/v1";
}
