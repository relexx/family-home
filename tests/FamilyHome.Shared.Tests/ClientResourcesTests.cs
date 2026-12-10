using System.Xml.Linq;

namespace FamilyHome.Shared.Tests;

/// <summary>The app is German and English: every UI text exists in both resource files (copied as XML, see csproj).</summary>
public class ClientResourcesTests
{
    private static Dictionary<string, string?> Load(string file) =>
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ClientResources", file)).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value"), StringComparer.Ordinal);

    [Fact]
    public void GermanAndEnglish_HaveTheSameKeys()
    {
        var german = Load("Strings.resx").Keys.ToHashSet(StringComparer.Ordinal);
        var english = Load("Strings.en.resx").Keys.ToHashSet(StringComparer.Ordinal);

        Assert.Empty(german.Except(english, StringComparer.Ordinal));
        Assert.Empty(english.Except(german, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.en.resx")]
    public void EveryText_IsNotEmpty(string file)
    {
        var empty = Load(file).Where(kv => string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key);

        Assert.Empty(empty);
    }
}
