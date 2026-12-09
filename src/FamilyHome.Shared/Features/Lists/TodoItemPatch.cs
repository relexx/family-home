using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Features.Lists;

/// <summary>The fields of a <see cref="TodoItem"/> a client may set through the sync, validated.</summary>
public sealed class TodoItemPatch
{
    public const string ListIdField = "listId";
    public const string TitleField = "title";
    public const string QuantityField = "quantity";
    public const string UnitField = "unit";
    public const string NoteField = "note";
    public const string IsDoneField = "isDone";
    public const string SortOrderField = "sortOrder";
    public const int MaxTitleLength = 200;
    public const int MaxUnitLength = 20;
    public const int MaxNoteLength = 2000;
    public const decimal MaxQuantity = 10000;

    private static readonly HashSet<string> UpdateFields =
        new(StringComparer.Ordinal) { TitleField, QuantityField, UnitField, NoteField, IsDoneField, SortOrderField };

    private static readonly HashSet<string> CreateFields = new(UpdateFields, StringComparer.Ordinal) { ListIdField };

    private TodoItemPatch(IReadOnlySet<string> fields) => Fields = fields;

    /// <summary>The fields present in the patch.</summary>
    public IReadOnlySet<string> Fields { get; }
    public Guid ListId { get; private init; }
    public string? Title { get; private init; }
    public decimal? Quantity { get; private init; }
    public string? Unit { get; private init; }
    public string? Note { get; private init; }
    public bool IsDone { get; private init; }
    public int SortOrder { get; private init; }

    /// <summary>True if the patch changes nothing but <c>isDone</c> (ticking needs fewer rights than editing).</summary>
    public bool OnlyChangesIsDone => Fields.Count == 1 && Fields.Contains(IsDoneField);

    /// <summary>Validates <paramref name="json"/>. On create <c>listId</c> and <c>title</c> are required; afterwards
    /// <c>listId</c> is not allowed (an item never moves to another list).</summary>
    /// <param name="error">The rejection reason, e.g. <c>field-not-allowed:listId</c> or <c>invalid-field:quantity</c>.</param>
    public static bool TryParse(JsonElement? json, bool isCreate, [NotNullWhen(true)] out TodoItemPatch? patch, out string error)
    {
        patch = null;
        if (!PatchReader.TryGetFields(json, isCreate ? CreateFields : UpdateFields, out var fields, out error)) return false;
        var obj = json!.Value;
        bool Has(string field) => fields.Contains(field);
        JsonElement Get(string field) => obj.GetProperty(field);

        var listId = Guid.Empty;
        string? title = null, unit = null, note = null;
        decimal? quantity = null;
        bool isDone = false;
        int sortOrder = 0;

        string? invalid = null;
        if (isCreate && (!Has(ListIdField) || !PatchReader.TryReadGuid(Get(ListIdField), out listId))) invalid = ListIdField;
        else if ((isCreate || Has(TitleField)) && (!Has(TitleField) || !PatchReader.TryReadText(Get(TitleField), MaxTitleLength, out title))) invalid = TitleField;
        else if (Has(QuantityField) && !TryReadQuantity(Get(QuantityField), out quantity)) invalid = QuantityField;
        else if (Has(UnitField) && !PatchReader.TryReadOptionalText(Get(UnitField), MaxUnitLength, out unit)) invalid = UnitField;
        else if (Has(NoteField) && !PatchReader.TryReadOptionalText(Get(NoteField), MaxNoteLength, out note)) invalid = NoteField;
        else if (Has(IsDoneField) && !PatchReader.TryReadBool(Get(IsDoneField), out isDone)) invalid = IsDoneField;
        else if (Has(SortOrderField) && !PatchReader.TryReadInt(Get(SortOrderField), out sortOrder)) invalid = SortOrderField;

        if (invalid is not null)
        {
            error = PatchReader.InvalidField(invalid);
            return false;
        }

        patch = new TodoItemPatch(fields)
        {
            ListId = listId,
            Title = title,
            Quantity = quantity,
            Unit = unit,
            Note = note,
            IsDone = isDone,
            SortOrder = sortOrder,
        };
        return true;
    }

    /// <summary>Sets the fields present in the patch. <c>doneAt</c> and <c>doneBy</c> are set by the server.</summary>
    public void ApplyTo(TodoItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Fields.Contains(ListIdField)) item.ListId = ListId;
        if (Fields.Contains(TitleField)) item.Title = Title!;
        if (Fields.Contains(QuantityField)) item.Quantity = Quantity;
        if (Fields.Contains(UnitField)) item.Unit = Unit;
        if (Fields.Contains(NoteField)) item.Note = Note;
        if (Fields.Contains(IsDoneField)) item.IsDone = IsDone;
        if (Fields.Contains(SortOrderField)) item.SortOrder = SortOrder;
    }

    /// <summary><c>null</c> clears the quantity; otherwise greater than 0 and at most <see cref="MaxQuantity"/>.</summary>
    private static bool TryReadQuantity(JsonElement value, out decimal? quantity)
    {
        quantity = null;
        if (value.ValueKind == JsonValueKind.Null) return true;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number)) return false;
        quantity = number;
        return number is > 0 and <= MaxQuantity;
    }
}
