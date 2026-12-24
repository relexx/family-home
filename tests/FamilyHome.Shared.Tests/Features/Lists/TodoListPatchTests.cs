using System.Text.Json;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Tests.Features.Lists;

public sealed class TodoListPatchTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void ValidCreate_AppliesAllFields_Trimmed()
    {
        Assert.True(TodoListPatch.TryParse(Json("""{"name":"  Groceries ","kind":1,"sortOrder":3}"""), isCreate: true, out var patch, out _));
        var list = new TodoList();

        patch.ApplyTo(list);

        Assert.Equal("Groceries", list.Name);
        Assert.Equal(TodoListKind.Shopping, list.Kind);
        Assert.Equal(3, list.SortOrder);
    }

    [Fact]
    public void Update_ChangesOnlyTheFieldsPresent()
    {
        Assert.True(TodoListPatch.TryParse(Json("""{"sortOrder":7}"""), isCreate: false, out var patch, out _));
        var list = new TodoList { Name = "Old", Kind = TodoListKind.Packing };

        patch.ApplyTo(list);

        Assert.Equal(("Old", TodoListKind.Packing, 7), (list.Name, list.Kind, list.SortOrder));
    }

    [Fact]
    public void KindByName_IsAccepted()
    {
        Assert.True(TodoListPatch.TryParse(Json("""{"name":"Trip","kind":"packing"}"""), isCreate: true, out var patch, out _));
        Assert.Equal(TodoListKind.Packing, patch.Kind);
    }

    [Theory]
    [InlineData("""{"kind":1}""", true, "invalid-field:name")]
    [InlineData("""{"name":"   "}""", true, "invalid-field:name")]
    [InlineData("""{"name":null}""", false, "invalid-field:name")]
    [InlineData("""{"name":"x","kind":42}""", true, "invalid-field:kind")]
    [InlineData("""{"name":"x","kind":"wishlist"}""", true, "invalid-field:kind")]
    [InlineData("""{"name":"x","kind":"42"}""", true, "invalid-field:kind")]
    [InlineData("""{"name":"x","sortOrder":1.5}""", true, "invalid-field:sortOrder")]
    [InlineData("""{"name":"x","seq":5}""", true, "field-not-allowed:seq")]
    [InlineData("""{"name":"x","parentsOnly":true}""", true, "field-not-allowed:parentsOnly")]
    [InlineData("""{"name":"x","Name":"y"}""", true, "field-not-allowed:Name")]
    [InlineData("""{"name":"Groceries \ud83d"}""", true, "invalid-field:name")]
    [InlineData("""{"name":"x","kind":"shopping\ud83d"}""", true, "invalid-field:kind")]
    [InlineData("""[]""", true, "invalid-patch")]
    public void InvalidPatch_IsRejected(string json, bool isCreate, string expected)
    {
        Assert.False(TodoListPatch.TryParse(Json(json), isCreate, out _, out var error));
        Assert.Equal(expected, error);
    }

    [Fact]
    public void NameLongerThan200_IsRejected()
    {
        var json = Json($$"""{"name":"{{new string('a', 201)}}"}""");
        Assert.False(TodoListPatch.TryParse(json, isCreate: true, out _, out var error));
        Assert.Equal("invalid-field:name", error);
        Assert.True(TodoListPatch.TryParse(Json($$"""{"name":"{{new string('a', 200)}}"}"""), isCreate: true, out _, out _));
    }

    [Fact]
    public void MissingPatch_IsRejected()
    {
        Assert.False(TodoListPatch.TryParse(null, isCreate: true, out _, out var error));
        Assert.Equal("invalid-patch", error);
    }
}
