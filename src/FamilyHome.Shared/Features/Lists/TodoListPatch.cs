using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using FamilyHome.Shared.Model;

namespace FamilyHome.Shared.Features.Lists;

/// <summary>The fields of a <see cref="TodoList"/> a client may set through the sync, validated.</summary>
public sealed class TodoListPatch
{
    public const string NameField = "name";
    public const string KindField = "kind";
    public const string SortOrderField = "sortOrder";
    public const int MaxNameLength = 200;

    private static readonly HashSet<string> AllowedFields = new(StringComparer.Ordinal) { NameField, KindField, SortOrderField };

    private TodoListPatch(IReadOnlySet<string> fields) => Fields = fields;

    /// <summary>The fields present in the patch.</summary>
    public IReadOnlySet<string> Fields { get; }
    public string? Name { get; private init; }
    public TodoListKind Kind { get; private init; }
    public int SortOrder { get; private init; }

    /// <summary>Validates <paramref name="json"/>; <paramref name="isCreate"/> makes <c>name</c> required.</summary>
    /// <param name="error">The rejection reason, e.g. <c>field-not-allowed:seq</c> or <c>invalid-field:name</c>.</param>
    public static bool TryParse(JsonElement? json, bool isCreate, [NotNullWhen(true)] out TodoListPatch? patch, out string error)
    {
        patch = null;
        if (!PatchReader.TryGetFields(json, AllowedFields, out var fields, out error)) return false;
        var obj = json!.Value;

        string? name = null;
        if (fields.Contains(NameField) && !PatchReader.TryReadText(obj.GetProperty(NameField), MaxNameLength, out name)
            || isCreate && name is null)
        {
            error = PatchReader.InvalidField(NameField);
            return false;
        }

        var kind = TodoListKind.General;
        if (fields.Contains(KindField) && !PatchReader.TryReadEnum(obj.GetProperty(KindField), out kind))
        {
            error = PatchReader.InvalidField(KindField);
            return false;
        }

        var sortOrder = 0;
        if (fields.Contains(SortOrderField) && !PatchReader.TryReadInt(obj.GetProperty(SortOrderField), out sortOrder))
        {
            error = PatchReader.InvalidField(SortOrderField);
            return false;
        }

        patch = new TodoListPatch(fields) { Name = name, Kind = kind, SortOrder = sortOrder };
        return true;
    }

    /// <summary>Sets the fields present in the patch; on a new list the absent ones keep their defaults.</summary>
    public void ApplyTo(TodoList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (Fields.Contains(NameField)) list.Name = Name!;
        if (Fields.Contains(KindField)) list.Kind = Kind;
        if (Fields.Contains(SortOrderField)) list.SortOrder = SortOrder;
    }
}
