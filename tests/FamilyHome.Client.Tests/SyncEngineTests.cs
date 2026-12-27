using System.Net;
using System.IO.Pipelines;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FamilyHome.Client.Data;
using FamilyHome.Client.Features.More;
using FamilyHome.Client.Resources;
using FamilyHome.Client.Sync;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace FamilyHome.Client.Tests;

/// <summary>Sync loop against a stub server (client-sync-loop): push rounds, pull pages, failures, coalescing, signal.</summary>
public sealed class SyncEngineTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly Uri Server = new("https://localhost:8443/");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly LocalStore _store;
    private readonly StubServer _server = new();
    private SyncEngine? _engine;

    public SyncEngineTests()
    {
        _connection.Open();
        _store = new LocalStore(() => new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite(_connection).Options));
    }

    private readonly FakeTimeProvider _time = new();

    private SyncEngine Engine(Uri? address = null) =>
        _engine = new SyncEngine(_store, new StubConnection(address ?? Server, _server), _time);

    public async ValueTask DisposeAsync()
    {
        if (_engine is not null) await _engine.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task MoreEntriesThanOneRequest_PushesInRoundsOfOneHundred()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        for (var i = 1; i < 250; i++) await _store.AddItemAsync(listId, "Item " + i);

        Assert.True(await Engine().SyncNowAsync());

        Assert.Equal([100, 100, 50], _server.Pushes.Select(p => p.Changes.Count));
        Assert.All(_server.Pushes, p => Assert.Equal(StubConnection.Device, p.DeviceId));
        Assert.Empty(await _store.GetPendingAsync(10));
    }

    [Fact]
    public async Task PushWithoutResults_StopsPushingAndStillPulls()
    {
        await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        _server.AnswerPushes = false;

        await Engine().SyncNowAsync();

        Assert.Single(_server.Pushes);
        Assert.Single(_server.PullSinces);
        Assert.Single(await _store.GetPendingAsync(10));
    }

    [Fact]
    public async Task ThreePages_EachPullStartsAtThePreviousCursor()
    {
        _server.Pages.Enqueue(Page(10, hasMore: true));
        _server.Pages.Enqueue(Page(20, hasMore: true));
        _server.Pages.Enqueue(Page(30, hasMore: false));

        Assert.True(await Engine().SyncNowAsync());

        Assert.Equal([0L, 10L, 20L], _server.PullSinces);
        Assert.Equal(30, await _store.GetCursorAsync());
    }

    [Fact]
    public async Task ResyncRequired_ErrorAndNothingApplied()
    {
        _server.Pages.Enqueue(Page(40, hasMore: false) with { ResyncRequired = true });

        Assert.False(await Engine().SyncNowAsync());

        Assert.Equal(SyncStatus.Error, _engine!.Status);
        Assert.Equal(0, await _store.GetCursorAsync());
    }

    [Fact]
    public async Task ServerUnreachable_OfflineAndOutboxUnchanged()
    {
        await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        _server.Unreachable = true;

        Assert.False(await Engine().SyncNowAsync());

        Assert.Equal(SyncStatus.Offline, _engine!.Status);
        Assert.Single(await _store.GetPendingAsync(10));
    }

    [Fact]
    public async Task CertificateNotAccepted_ErrorAndNothingDeleted()
    {
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        _server.Status = HttpStatusCode.Unauthorized;

        Assert.False(await Engine().SyncNowAsync());

        Assert.Equal(SyncStatus.Error, _engine!.Status);
        Assert.Single(await _store.GetPendingAsync(10));
        await using var db = new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite(_connection).Options);
        Assert.True(await db.TodoLists.AnyAsync(l => l.Id == listId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PlainHttpAddress_NoRequestAndNotConnected()
    {
        await _store.AddListAsync("Groceries", TodoListKind.Shopping);

        Assert.False(await Engine(new Uri("http://localhost:5080/")).SyncNowAsync());

        Assert.Equal(SyncStatus.NotConnected, _engine!.Status);
        Assert.Equal(0, _server.Requests);
    }

    [Fact]
    public async Task NoConnection_NotConnected()
    {
        _engine = new SyncEngine(_store);

        Assert.False(await _engine.SyncNowAsync());

        Assert.Equal(SyncStatus.NotConnected, _engine.Status);
    }

    [Fact]
    public async Task MoreTab_ShowsTheResultOfASyncItDidNotStart()
    {
        var engine = Engine();
        var more = new MoreViewModel(engine);
        Assert.Equal(Strings.SyncNotConnected, more.SyncStatus);

        Assert.True(await engine.SyncNowAsync());

        Assert.Equal(Strings.SyncSucceeded, more.SyncStatus);
    }

    [Fact]
    public async Task MoreTab_ServerUnreachable_ShowsOffline()
    {
        _server.Unreachable = true;
        var more = new MoreViewModel(Engine());

        await more.SyncNowCommand.ExecuteAsync(null);

        Assert.Equal(Strings.SyncOffline, more.SyncStatus);
    }

    [Fact]
    public async Task MoreTab_CertificateNotAccepted_ShowsFailed()
    {
        _server.Status = HttpStatusCode.Unauthorized;
        var more = new MoreViewModel(Engine());

        await more.SyncNowCommand.ExecuteAsync(null);

        Assert.Equal(Strings.SyncFailed, more.SyncStatus);
    }

    [Fact]
    public async Task SuccessfulSync_SyncingThenSynced()
    {
        var engine = Engine();
        List<SyncStatus> seen = [];
        engine.StatusChanged += (_, _) => seen.Add(engine.Status);

        Assert.True(await engine.SyncNowAsync());

        Assert.Equal([SyncStatus.Syncing, SyncStatus.Synced], seen);
    }

    [Fact]
    public async Task ThreeRequestsDuringARun_ExactlyOneMoreRun()
    {
        var engine = Engine();
        _server.Gate = new TaskCompletionSource();

        var first = engine.SyncNowAsync();
        await _server.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var more = new[] { engine.SyncNowAsync(), engine.SyncNowAsync(), engine.SyncNowAsync() };
        _server.Gate.SetResult();
        await Task.WhenAll([first, .. more]);

        Assert.Equal(2, _server.PullSinces.Count);
    }

    [Fact]
    public async Task SignalAtTheCursor_NoSync()
    {
        _server.Pages.Enqueue(Page(12, hasMore: false));
        var engine = Engine();
        await engine.SyncNowAsync();

        await engine.HandleChangesAvailableAsync(12);

        Assert.Single(_server.PullSinces);
    }

    [Fact]
    public async Task SignalAboveTheCursor_OneSync()
    {
        _server.Pages.Enqueue(Page(12, hasMore: false));
        var engine = Engine();
        await engine.SyncNowAsync();

        await engine.HandleChangesAvailableAsync(13);

        Assert.Equal([0L, 12L], _server.PullSinces);
    }

    [Fact]
    public async Task LocalChangeWhileConnected_IsPushedWithoutRequestingASync()
    {
        Engine();

        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);

        await WaitUntilAsync(async () => (await _store.GetPendingAsync(10)).Count == 0);
        var push = Assert.Single(_server.Pushes);
        Assert.Equal(listId, Assert.Single(push.Changes).EntityId);
    }

    [Fact]
    public async Task PulledPageWithChanges_RequestsNoFurtherSync()
    {
        var listId = Guid.CreateVersion7();
        var state = JsonSerializer.SerializeToElement(new { id = listId, name = "Groceries", kind = TodoListKind.Shopping }, WebJson);
        _server.Pages.Enqueue(new PullResponse([new ServerChange(1, EntityTypes.TodoList, listId, false, state)], 1, 1, false, false));
        var engine = Engine();

        Assert.True(await engine.SyncNowAsync());
        await Task.Delay(200, TestContext.Current.CancellationToken); // room for a wrongly triggered run

        Assert.Single(_server.PullSinces);
        Assert.Empty(_server.Pushes);
    }

    [Fact]
    public async Task LocalChangeWithoutConnection_StaysInTheOutboxAndSendsNothing()
    {
        _engine = new SyncEngine(_store);

        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        await Task.Delay(200, TestContext.Current.CancellationToken); // room for a wrongly triggered run

        Assert.Equal(listId, Assert.Single(await _store.GetPendingAsync(10)).EntityId);
        Assert.Equal(0, _server.Requests);
        Assert.Equal(SyncStatus.NotConnected, _engine.Status);
    }

    [Fact]
    public async Task HubClosedByTheServer_ConnectsAgainAndSyncs()
    {
        var engine = Engine();
        await engine.StartAsync();
        await WaitUntilAsync(() => Task.FromResult(_server.PullSinces.Count == 1));

        // A close without reconnect, as a server that shuts down sends it; the automatic reconnect does not run then
        await _server.CloseHubAsync();

        await WaitUntilAsync(() => Task.FromResult(_server.HubStarts == 2 && _server.PullSinces.Count == 2));
    }

    public static TheoryData<Exception> TransientStartFailures =>
    [
        new HttpRequestException("connection refused"),
        new TimeoutException("handshake timed out"),
        new IOException("connection reset"),
        new OperationCanceledException("handshake cancelled"),
        new AggregateException(new HttpRequestException("all transports failed")),
        new InvalidOperationException("transport failed to start"),
    ];

    [Theory]
    [MemberData(nameof(TransientStartFailures))]
    public void HubStartFailure_IsRetried(Exception failure) =>
        Assert.True(SyncEngine.IsTransientStartFailure(failure));

    public static TheoryData<Exception> StartBugs =>
    [
        new NotSupportedException("unknown transport"),
        new NullReferenceException(),
        new FormatException(),
    ];

    [Theory]
    [MemberData(nameof(StartBugs))]
    public void HubStartBug_IsNotRetried(Exception failure) =>
        Assert.False(SyncEngine.IsTransientStartFailure(failure));

    [Fact]
    public async Task DisposedEngine_DoesNotConnectAgain()
    {
        var engine = Engine();
        await engine.StartAsync();

        await engine.DisposeAsync();
        _engine = null;
        await Task.Delay(300, TestContext.Current.CancellationToken); // room for a wrong reconnect

        Assert.Equal(1, _server.HubStarts);
    }

    [Fact]
    public async Task HubUnreachableAtStart_TriesAgainAfter30Seconds_AndPushesTheWaitingChange()
    {
        _server.Unreachable = true;
        var engine = Engine();
        var start = engine.StartAsync();
        await WaitUntilAsync(() => Task.FromResult(_server.HubAttempts == 1 && engine.Status == SyncStatus.Offline));
        var listId = await _store.AddListAsync("Groceries", TodoListKind.Shopping);
        await WaitUntilAsync(() => Task.FromResult(_server.HubAttempts == 1 && engine.Status == SyncStatus.Offline));
        await Task.Delay(200, TestContext.Current.CancellationToken); // the wait starts after the failed attempt unwound

        _server.Unreachable = false;
        _time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(200, TestContext.Current.CancellationToken); // room for a too early attempt
        Assert.Equal(1, _server.HubAttempts);
        _time.Advance(TimeSpan.FromSeconds(1));

        await start.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        // The stub records the pull before the engine applies it, so wait for the status as well
        await WaitUntilAsync(async () =>
            (await _store.GetPendingAsync(10)).Count == 0 && _server.PullSinces.Count > 0 && engine.Status == SyncStatus.Synced);
        Assert.Equal((2, 1), (_server.HubAttempts, _server.HubStarts));
        Assert.Equal(listId, Assert.Single(Assert.Single(_server.Pushes).Changes).EntityId);
    }

    [Fact]
    public async Task HubClosedAndServerStillDown_TriesEvery30Seconds()
    {
        var engine = Engine();
        await engine.StartAsync();
        // The client pings right after the handshake. A ping that fails because the server is already down starts
        // the automatic reconnect, on real-time delays, instead of the close this test is about
        await WaitUntilAsync(() => Task.FromResult(_server.HubPings == 1));
        _server.Unreachable = true;

        await _server.CloseHubAsync();
        await WaitUntilAsync(() => Task.FromResult(_server.HubAttempts == 2));
        // Advanced on every check: the wait starts only after the failed attempt has unwound
        await WaitUntilAsync(() => Task.FromResult(AdvanceHalfAMinute() && _server.HubAttempts >= 3));
        _server.Unreachable = false;

        await WaitUntilAsync(() => Task.FromResult(AdvanceHalfAMinute() && _server.HubStarts == 2 && engine.Status == SyncStatus.Synced));
    }

    [Fact]
    public async Task DisposedDuringTheRetryWait_StopsTrying()
    {
        _server.Unreachable = true;
        var engine = Engine();
        var start = engine.StartAsync();
        await WaitUntilAsync(() => Task.FromResult(_server.HubAttempts == 1));

        await engine.DisposeAsync();
        _engine = null;
        _server.Unreachable = false;
        _time.Advance(TimeSpan.FromMinutes(5));

        await start.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(1, _server.HubAttempts);
    }

    [Fact]
    public async Task SyncRequestedAfterDisposal_StartsNoRun()
    {
        var engine = Engine();
        await engine.DisposeAsync();
        _engine = null;

        Assert.False(await engine.SyncNowAsync());

        Assert.Equal(0, _server.Requests);
    }

    private bool AdvanceHalfAMinute()
    {
        _time.Advance(TimeSpan.FromSeconds(30));
        return true;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!await condition()) await Task.Delay(20, timeout.Token);
    }

    private static PullResponse Page(long cursor, bool hasMore) => new([], cursor, cursor, hasMore, false);

    private sealed class StubConnection(Uri address, StubServer server) : ISyncConnection
    {
        public static readonly Guid Device = Guid.CreateVersion7();

        public Uri ServerAddress => address;
        public Guid DeviceId => Device;
        public HttpMessageHandler CreateHandler() => server;
    }

    /// <summary>Plays the server: accepts every pushed change, answers pulls from a queue of pages.</summary>
    private sealed class StubServer : HttpMessageHandler
    {
        private long _seq;

        public List<PushRequest> Pushes { get; } = [];
        public List<long> PullSinces { get; } = [];
        public Queue<PullResponse> Pages { get; } = new();
        public int Requests { get; private set; }
        public bool AnswerPushes { get; set; } = true;
        public bool Unreachable { get; set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public TaskCompletionSource? Gate { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (request.RequestUri!.AbsolutePath.EndsWith(SyncHubMethods.HubPath + "/negotiate", StringComparison.Ordinal)) HubAttempts++;
            Entered.TrySetResult();
            if (Gate is { } gate) await gate.Task;
            if (Unreachable) throw new HttpRequestException("Connection refused");
            if (Status != HttpStatusCode.OK) return new HttpResponseMessage(Status);

            var path = request.RequestUri!.AbsolutePath;
            if (path.StartsWith(SyncHubMethods.HubPath, StringComparison.Ordinal)) return await HubAsync(request, path, cancellationToken);
            if (path.EndsWith("/sync/push", StringComparison.Ordinal))
            {
                var push = (await request.Content!.ReadFromJsonAsync<PushRequest>(WebJson, cancellationToken))!;
                Pushes.Add(push);
                var results = AnswerPushes
                    ? push.Changes.Select(c => new ChangeResult(c.ChangeId, ChangeResultStatus.Accepted, ++_seq, null)).ToList()
                    : [];
                return Json(new PushResponse(results, _seq));
            }

            var since = long.Parse(System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["since"]!, System.Globalization.CultureInfo.InvariantCulture);
            PullSinces.Add(since);
            return Json(Pages.TryDequeue(out var page) ? page : new PullResponse([], since, since, false, false));
        }

        /// <summary>Attempts to connect to the hub, failed ones included.</summary>
        public int HubAttempts { get; private set; }

        /// <summary>Pings the client sent over the hub.</summary>
        public int HubPings { get; private set; }

        /// <summary>Connections the hub accepted (negotiations).</summary>
        public int HubStarts { get; private set; }

        private Pipe? _events;

        /// <summary>Closes the current hub connection without allowing a reconnect.</summary>
        public async Task CloseHubAsync()
        {
            var events = _events!;
            await SendEventAsync(events, """{"type":7}""");
            await events.Writer.CompleteAsync();
        }

        // A minimal SignalR hub over server-sent events: negotiate, the event stream, then the client's messages by POST,
        // the first of which is the handshake
        private async Task<HttpResponseMessage> HubAsync(HttpRequestMessage request, string path, CancellationToken cancellationToken)
        {
            if (path.EndsWith("/negotiate", StringComparison.Ordinal))
            {
                HubStarts++;
                _events = new Pipe();
                var token = "t" + HubStarts.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Json(new
                {
                    negotiateVersion = 1,
                    connectionId = token,
                    connectionToken = token,
                    availableTransports = new[] { new { transport = "ServerSentEvents", transferFormats = new[] { "Text" } } },
                });
            }

            var events = _events!;
            if (request.Method == HttpMethod.Get)
            {
                var stream = new StreamContent(events.Reader.AsStream());
                stream.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = stream };
            }

            var message = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (message.Contains("\"protocol\"", StringComparison.Ordinal)) await SendEventAsync(events, "{}");
            if (message.Contains("\"type\":6", StringComparison.Ordinal)) HubPings++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        private static async Task SendEventAsync(Pipe events, string message) =>
            await events.Writer.WriteAsync(Encoding.UTF8.GetBytes($"data: {message}\u001e\n\n"));

        private static HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body, options: WebJson) };
    }
}
