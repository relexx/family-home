using System.Text.Json;
using FamilyHome.Server.Data;
using FamilyHome.Server.Sync;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Server.Features.Lists;

/// <summary>
/// Pull of <c>todoItem</c>: an item is visible when its list is. The list decides under its last state, so a deleted
/// list still tombstones its items for the actors who could see it.
/// </summary>
public sealed class TodoItemPullReader : IEntityPullReader
{
    public string EntityType => EntityTypes.TodoItem;

    public async Task<IReadOnlyList<ServerChange>> ReadAsync(PullContext context, IReadOnlyList<ChangeLogEntry> entries, CancellationToken ct)
    {
        var ids = entries.Select(e => e.EntityId).Distinct().ToArray();
        var items = (await context.Db.TodoItems.Where(i => ids.Contains(i.Id)).ToListAsync(ct)).ToDictionary(i => i.Id);
        var listIds = items.Values.Select(i => i.ListId).Distinct().ToArray();
        var lists = (await context.Db.TodoLists.Where(l => listIds.Contains(l.Id)).ToListAsync(ct)).ToDictionary(l => l.Id);

        List<ServerChange> changes = [];
        foreach (var entry in entries)
        {
            if (!items.TryGetValue(entry.EntityId, out var item)) continue;
            // Not the list check of the push handler: a deleted list must not hide the tombstones of its items
            if (!lists.TryGetValue(item.ListId, out var list) || !PermissionRules.CanSeeList(context.Actor, list)) continue;
            changes.Add(item.IsDeleted
                ? new ServerChange(entry.Seq, EntityType, item.Id, IsDeleted: true, Entity: null)
                : new ServerChange(entry.Seq, EntityType, item.Id, IsDeleted: false, Entity: JsonSerializer.SerializeToElement(item, context.JsonOptions)));
        }
        return changes;
    }
}
