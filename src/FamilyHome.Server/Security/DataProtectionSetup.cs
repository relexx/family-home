using Microsoft.AspNetCore.DataProtection;

namespace FamilyHome.Server.Security;

/// <summary>
/// Data Protection encrypts the family CA's private key in the database. Its application name and its key directory are
/// pinned, because the defaults are not stable: the application name defaults to the content root path and the key
/// directory to the user's home. A server started from another directory, or an image with another layout or user, could
/// then no longer decrypt the CA and would not start.
/// </summary>
public static class DataProtectionSetup
{
    /// <summary>Part of every protected payload: changing it makes every payload unreadable.</summary>
    public const string ApplicationName = "FamilyHome";

    /// <summary>
    /// Directory of the key ring, a fully qualified path. Required in production, where it is a volume of its own.
    /// </summary>
    public const string KeysPathSetting = "Security:DataProtectionKeysPath";

    public static WebApplicationBuilder AddFamilyHomeDataProtection(this WebApplicationBuilder builder)
    {
        var path = builder.Configuration[KeysPathSetting];
        if (string.IsNullOrWhiteSpace(path) && builder.Environment.IsProduction())
            throw new InvalidOperationException($"{KeysPathSetting} is missing: name the directory of the Data Protection key ring.");

        builder.Services.AddFamilyHomeDataProtection(path);
        return builder;
    }

    /// <summary>
    /// Registers Data Protection with the pinned application name. Without a key directory the platform's default
    /// repository stays in use (on Linux <c>~/.aspnet/DataProtection-Keys</c>, which the dev container keeps in a volume;
    /// on Windows encrypted with DPAPI).
    /// </summary>
    public static IDataProtectionBuilder AddFamilyHomeDataProtection(this IServiceCollection services, string? keysPath)
    {
        var dataProtection = services.AddDataProtection().SetApplicationName(ApplicationName);
        if (string.IsNullOrWhiteSpace(keysPath)) return dataProtection;

        // A relative path would depend on the working directory, which is what pinning is meant to rule out
        if (!Path.IsPathFullyQualified(keysPath))
            throw new InvalidOperationException($"{KeysPathSetting} must be a fully qualified path, not '{keysPath}'.");
        return dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
    }
}
