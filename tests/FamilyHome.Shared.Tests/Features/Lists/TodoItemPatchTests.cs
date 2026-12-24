using System.Text.Json;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Tests.Features.Lists;

public sealed class TodoItemPatchTests
{
    private const string ListId = "01938f4e-0000-7000-8000-000000000001";

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void ValidCreate_AppliesAllFields()
    {
        var json = Json($$"""{"listId":"{{ListId}}","title":" Milk ","quantity":1.5,"unit":" l ","note":"organic","isDone":false,"sortOrder":2}""");
        Assert.True(TodoItemPatch.TryParse(json, isCreate: true, out var patch, out _));
        var item = new TodoItem();

        patch.ApplyTo(item);

        Assert.Equal(Guid.Parse(ListId), item.ListId);
        Assert.Equal(("Milk", 1.5m, "l", "organic", 2), (item.Title, item.Quantity, item.Unit, item.Note, item.SortOrder));
    }

    [Fact]
    public void Update_ClearsOptionalFields_WithNull()
    {
        Assert.True(TodoItemPatch.TryParse(Json("""{"quantity":null,"unit":null,"note":""}"""), isCreate: false, out var patch, out _));
        var item = new TodoItem { Title = "Milk", Quantity = 2, Unit = "l", Note = "x" };

        patch.ApplyTo(item);

        Assert.Equal(("Milk", (decimal?)null, (string?)null, (string?)null), (item.Title, item.Quantity, item.Unit, item.Note));
    }

    [Fact]
    public void OnlyIsDone_IsRecognized()
    {
        Assert.True(TodoItemPatch.TryParse(Json("""{"isDone":true}"""), isCreate: false, out var tick, out _));
        Assert.True(TodoItemPatch.TryParse(Json("""{"isDone":true,"title":"x"}"""), isCreate: false, out var edit, out _));

        Assert.True(tick.OnlyChangesIsDone);
        Assert.False(edit.OnlyChangesIsDone);
    }

    [Theory]
    [InlineData($$"""{"listId":"{{ListId}}"}""", true, "invalid-field:title")]
    [InlineData("""{"title":"Milk"}""", true, "invalid-field:listId")]
    [InlineData("""{"listId":"not-a-guid","title":"Milk"}""", true, "invalid-field:listId")]
    [InlineData($$"""{"listId":"{{ListId}}","title":""}""", true, "invalid-field:title")]
    [InlineData("""{"listId":"01938f4e-0000-7000-8000-000000000002"}""", false, "field-not-allowed:listId")]
    [InlineData("""{"quantity":0}""", false, "invalid-field:quantity")]
    [InlineData("""{"quantity":-1}""", false, "invalid-field:quantity")]
    [InlineData("""{"quantity":10000.01}""", false, "invalid-field:quantity")]
    [InlineData("""{"quantity":"2"}""", false, "invalid-field:quantity")]
    [InlineData("""{"unit":"abcdefghijklmnopqrstu"}""", false, "invalid-field:unit")]
    [InlineData("""{"isDone":"yes"}""", false, "invalid-field:isDone")]
    [InlineData("""{"doneBy":"01938f4e-0000-7000-8000-000000000003"}""", false, "field-not-allowed:doneBy")]
    [InlineData("""{"doneAt":null}""", false, "field-not-allowed:doneAt")]
    [InlineData("""{"updatedAt":"2026-01-01T00:00:00Z"}""", false, "field-not-allowed:updatedAt")]
    [InlineData("""{"title":"Milk \ud83d"}""", false, "invalid-field:title")]
    [InlineData("""{"title":"\ude00 Milk"}""", false, "invalid-field:title")]
    [InlineData("""{"unit":"l\ud83d"}""", false, "invalid-field:unit")]
    [InlineData("""{"note":"\ud83d"}""", false, "invalid-field:note")]
    public void InvalidPatch_IsRejected(string json, bool isCreate, string expected)
    {
        Assert.False(TodoItemPatch.TryParse(Json(json), isCreate, out _, out var error));
        Assert.Equal(expected, error);
    }

    [Fact]
    public void EscapedSurrogatePair_IsAccepted()
    {
        Assert.True(TodoItemPatch.TryParse(Json("""{"title":"Milk \ud83e\udd5b"}"""), isCreate: false, out var patch, out _));
        Assert.Equal("Milk \U0001F95B", patch.Title);
    }

    [Fact]
    public void Limits_AreInclusive()
    {
        var json = Json($$"""{"quantity":10000,"unit":"{{new string('u', 20)}}","note":"{{new string('n', 2000)}}","title":"{{new string('t', 200)}}"}""");
        Assert.True(TodoItemPatch.TryParse(json, isCreate: false, out _, out _));

        Assert.False(TodoItemPatch.TryParse(Json($$"""{"note":"{{new string('n', 2001)}}"}"""), isCreate: false, out _, out var error));
        Assert.Equal("invalid-field:note", error);
        Assert.False(TodoItemPatch.TryParse(Json($$"""{"title":"{{new string('t', 201)}}"}"""), isCreate: false, out _, out error));
        Assert.Equal("invalid-field:title", error);
    }
}
