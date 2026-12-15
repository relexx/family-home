using FamilyHome.Server.Auth;
using FamilyHome.Shared.Api;
using FamilyHome.Shared.Sync;

namespace FamilyHome.Server.Sync;

public static class SyncEndpoints
{
    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiVersions.Prefix + "/sync").RequireAuthorization();

        group.MapGet("/pull", async (long since, int? limit, HttpContext http, SyncService sync, CancellationToken ct) =>
        {
            var actor = http.User.GetActor();
            // Admin-only accounts never receive content (docs/SPEZIFIKATION.md ch. 5.1).
            if (!actor.HasFamilyRole) return Results.StatusCode(StatusCodes.Status403Forbidden);
            // Checked before anything is read: a cursor is never negative
            if (since < 0) return Results.BadRequest();
            return Results.Ok(await sync.PullAsync(actor, since, limit ?? SyncService.MaxPullLimit, ct));
        });

        group.MapPost("/push", async (PushRequest request, HttpContext http, SyncService sync, CancellationToken ct) =>
        {
            var actor = http.User.GetActor();
            // Admin-only accounts never receive content (docs/SPEZIFIKATION.md ch. 5.1).
            if (!actor.HasFamilyRole) return Results.StatusCode(StatusCodes.Status403Forbidden);
            // Checked before anything is applied: the whole request is refused
            if (request.Changes is null || request.Changes.Count > SyncService.MaxPushChanges || request.Changes.Any(c => c is null)
                || request.DeviceId != http.User.GetDeviceId())
                return Results.BadRequest();
            return Results.Ok(await sync.PushAsync(actor, request, ct));
        });

        return app;
    }
}
