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
        var previous = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", dataHome);
        try
        {
            var path = LocalDbContext.DefaultDatabasePath();

            Assert.True(Path.IsPathRooted(path), path);
            Assert.Equal(Path.Combine(dataHome, "FamilyHome", "familyhome.db"), path);
            Assert.True(Directory.Exists(dataHome));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", previous);
            Directory.Delete(Path.GetDirectoryName(dataHome)!, recursive: true);
        }
    }
}
