using FamilyHome.Server.Sync;
using FamilyHome.Shared.Features.Lists;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;
using FamilyHome.Shared.Sync;

namespace FamilyHome.Server.Features.Lists;

/// <summary>
/// Pushed changes to <c>todoItem</c>. An item whose list the actor cannot see, or that does not exist, is always
/// rejected as <c>forbidden</c>, so the answer never reveals whether it exists.
/// </summary>
public sealed class TodoItemChangeHandler : IEntityChangeHandler
{
    public string EntityType => EntityTypes.TodoItem;

    public async Task<ChangeOutcome> ApplyAsync(ChangeContext context, ClientChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(change);
        var item = await context.Db.TodoItems.FindAsync([change.EntityId], ct);

        // Visibility before parsing: a validation error on a hidden item would reveal that it exists
        if (item is not null && await VisibleListAsync(context, item.ListId, ct) is null)
            return ChangeOutcome.Reject(ChangeOutcome.Forbidden);

        return change.Operation == ChangeOperation.Delete
            ? await DeleteAsync(context, item, ct)
            : await UpsertAsync(context, change, item, ct);
    }

    private async Task<ChangeOutcome> DeleteAsync(ChangeContext context, TodoItem? item, CancellationToken ct)
    {
        if (item is null) return ChangeOutcome.Reject(ChangeOutcome.Forbidden);
        var list = (await VisibleListAsync(context, item.ListId, ct))!;
        if (!PermissionRules.CanAddItem(context.Actor, list)) return ChangeOutcome.Reject(ChangeOutcome.Forbidden);
        if (item.IsDeleted) return ChangeOutcome.Unchanged(item.Seq);

        item.DeletedAt = context.Now;
        return ChangeOutcome.Applied([new ChangedEntity(EntityType, item)]);
    }

    private async Task<ChangeOutcome> UpsertAsync(ChangeContext context, ClientChange change, TodoItem? item, CancellationToken ct)
    {
        if (!TodoItemPatch.TryParse(change.Patch, isCreate: item is null, out var patch, out var error))
            return ChangeOutcome.Reject(error);

        var list = await VisibleListAsync(context, item?.ListId ?? patch.ListId, ct);
        if (list is null) return ChangeOutcome.Reject(ChangeOutcome.Forbidden);

        var allowed = item is not null && patch.OnlyChangesIsDone
            ? PermissionRules.CanCheckItem(context.Actor, list)
            : PermissionRules.CanAddItem(context.Actor, list);
        if (!allowed) return ChangeOutcome.Reject(ChangeOutcome.Forbidden);
        if (item is { IsDeleted: true }) return ChangeOutcome.Reject(ChangeOutcome.Deleted);

        if (item is null)
        {
            item = new TodoItem { Id = change.EntityId, CreatedAt = context.Now, CreatedBy = context.Actor.AccountId };
            context.Db.TodoItems.Add(item);
        }

        var wasDone = item.IsDone;
        patch.ApplyTo(item);
        if (item.IsDone != wasDone)
        {
            item.DoneAt = item.IsDone ? context.Now : null;
            item.DoneBy = item.IsDone ? context.Actor.AccountId : null;
        }

        return ChangeOutcome.Applied([new ChangedEntity(EntityType, item)]);
    }

    /// <summary>The list, if it exists, is not deleted and the actor may see it; otherwise <c>null</c>.</summary>
    private static async Task<TodoList?> VisibleListAsync(ChangeContext context, Guid listId, CancellationToken ct)
    {
        var list = await context.Db.TodoLists.FindAsync([listId], ct);
        return list is { IsDeleted: false } && PermissionRules.CanSeeList(context.Actor, list) ? list : null;
    }
}
