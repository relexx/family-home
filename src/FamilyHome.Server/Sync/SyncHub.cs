using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FamilyHome.Server.Sync;

/// <summary>
/// The live channel: it carries no data, only the signal "there is something new" (specification 4.2, step 3).
/// The client fetches the data itself with a pull, so that permission filter and cursor stay in one place.
/// A server belongs to exactly one family, so signals go to every connected device.
/// </summary>
[Authorize]
public class SyncHub : Hub;
