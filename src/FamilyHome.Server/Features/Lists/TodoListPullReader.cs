using System.Text.Json;
using FamilyHome.Server.Data;
using FamilyHome.Server.Sync;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Server.Features.Lists;

/// <summary>
/// Pull of <c>todoList</c>: the current state for actors who may see the list. A deleted list is a tombstone; its
/// last state (for example <see cref="TodoList.ParentsOnly"/>) decides who may still see it.
/// </summary>
public sealed class TodoListPullReader : IEntityPullReader
{
    public string EntityType => EntityTypes.TodoList;

    public async Task<IReadOnlyList<ServerChange>> ReadAsync(PullContext context, IReadOnlyList<ChangeLogEntry> entries, CancellationToken ct)
    {
        var ids = entries.Select(e => e.EntityId).Distinct().ToArray();
        var lists = (await context.Db.TodoLists.Where(l => ids.Contains(l.Id)).ToListAsync(ct)).ToDictionary(l => l.Id);

        List<ServerChange> changes = [];
        foreach (var entry in entries)
        {
            if (!lists.TryGetValue(entry.EntityId, out var list)) continue;
            if (!PermissionRules.CanSeeList(context.Actor, list)) continue;
            changes.Add(list.IsDeleted
                ? new ServerChange(entry.Seq, EntityType, list.Id, IsDeleted: true, Entity: null)
                : new ServerChange(entry.Seq, EntityType, list.Id, IsDeleted: false, Entity: JsonSerializer.SerializeToElement(list, context.JsonOptions)));
        }
        return changes;
    }
}
