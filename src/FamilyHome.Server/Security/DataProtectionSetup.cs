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

    /// <summary>Directory of the key ring. Required in production, where it is a volume of its own.</summary>
    public const string KeysPathSetting = "Security:DataProtectionKeysPath";

    public static WebApplicationBuilder AddFamilyHomeDataProtection(this WebApplicationBuilder builder)
    {
        var path = builder.Configuration[KeysPathSetting];
        if (string.IsNullOrWhiteSpace(path))
        {
            if (builder.Environment.IsProduction())
                throw new InvalidOperationException($"{KeysPathSetting} is missing: name the directory of the Data Protection key ring.");
            path = DefaultKeysPath();
        }

        builder.Services.AddFamilyHomeDataProtection(path);
        return builder;
    }

    /// <summary>Registers Data Protection with the pinned application name and the given key directory.</summary>
    public static IDataProtectionBuilder AddFamilyHomeDataProtection(this IServiceCollection services, string keysPath) =>
        services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath));

    /// <summary>The directory ASP.NET Core uses without configuration; the dev container keeps it in a volume.</summary>
    private static string DefaultKeysPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspnet", "DataProtection-Keys");
}
