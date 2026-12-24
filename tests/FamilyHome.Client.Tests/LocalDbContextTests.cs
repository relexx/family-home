using FamilyHome.Client.Data;

namespace FamilyHome.Client.Tests;

/// <summary>Where the local database lives.</summary>
public sealed class LocalDbContextTests
{
    [Fact]
    public void DataFolderMissing_DefaultPathIsAbsoluteAndTheFolderIsCreated()
    {
        if (!OperatingSystem.IsLinux()) Assert.Skip("The data folder comes from XDG_DATA_HOME only on Linux.");
        var dataHome = Path.Combine(Path.GetTempPath(), "fh-xdg-" + Guid.NewGuid().ToString("N"), "share");
        // Read first: this runs the static initializer with the real environment, and is restored below
        var previousPath = LocalDbContext.DatabasePath;
        var previous = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", dataHome);
        try
        {
            var path = LocalDbContext.DefaultDatabasePath();

            Assert.True(Path.IsPathRooted(path), path);
            Assert.Equal(Path.Combine(dataHome, "FamilyHome", "familyhome.db"), path);
            Assert.True(Directory.Exists(dataHome));
            Assert.Equal(previousPath, LocalDbContext.DatabasePath); // the static default is untouched
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", previous);
            LocalDbContext.DatabasePath = previousPath;
            Directory.Delete(Path.GetDirectoryName(dataHome)!, recursive: true);
        }
    }
}
