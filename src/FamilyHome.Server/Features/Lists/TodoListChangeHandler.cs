using FamilyHome.Server.Sync;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Server.Features.Lists;

/// <summary>Pushed changes to <c>todoList</c>: only actors who may manage lists create, change or delete them.</summary>
public sealed class TodoListChangeHandler : IEntityChangeHandler
{
    public string EntityType => EntityTypes.TodoList;

    public async Task<ChangeOutcome> ApplyAsync(ChangeContext context, ClientChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(change);
        if (!PermissionRules.CanManageListsAndCategories(context.Actor)) return ChangeOutcome.Reject(ChangeOutcome.Forbidden);

        var list = await context.Db.TodoLists.FindAsync([change.EntityId], ct);
        if (change.Operation == ChangeOperation.Delete) return await DeleteAsync(context, list, ct);
        if (list is { IsDeleted: true }) return ChangeOutcome.Reject(ChangeOutcome.Deleted);

        if (!TodoListPatch.TryParse(change.Patch, isCreate: list is null, out var patch, out var error))
            return ChangeOutcome.Reject(error);

        if (list is null)
        {
            list = new TodoList { Id = change.EntityId, CreatedAt = context.Now, CreatedBy = context.Actor.AccountId };
            context.Db.TodoLists.Add(list);
        }

        patch.ApplyTo(list);
        return ChangeOutcome.Applied([new ChangedEntity(EntityType, list)]);
    }

    /// <summary>Tombstones the list and every item on it, so that each item reaches the other devices as deleted.</summary>
    private async Task<ChangeOutcome> DeleteAsync(ChangeContext context, TodoList? list, CancellationToken ct)
    {
        if (list is null) return ChangeOutcome.Reject(ChangeOutcome.NotFound);
        if (list.IsDeleted) return ChangeOutcome.Unchanged(list.Seq);

        var items = await context.Db.TodoItems.Where(i => i.ListId == list.Id && i.DeletedAt == null).ToListAsync(ct);
        list.DeletedAt = context.Now;
        List<ChangedEntity> changed = [new(EntityType, list)];
        foreach (var item in items)
        {
            item.DeletedAt = context.Now;
            changed.Add(new ChangedEntity(EntityTypes.TodoItem, item));
        }

        return ChangeOutcome.Applied(changed);
    }
}
