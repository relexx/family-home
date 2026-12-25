using FamilyHome.Server.Api;
using FamilyHome.Server.Auth;
using FamilyHome.Server.Data;
using FamilyHome.Server.Dav;
using FamilyHome.Server.Dev;
using FamilyHome.Server.Security;
using FamilyHome.Server.Sync;
using FamilyHome.Shared.Sync;
using Microsoft.EntityFrameworkCore;

// Health check mode for the chiseled image (no curl or shell): docker HEALTHCHECK runs "dotnet FamilyHome.Server.dll --healthcheck"
if (args.Contains("--healthcheck"))
{
    // No DI container in health check mode, hence deliberately without IHttpClientFactory
#pragma warning disable RS0030
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
#pragma warning restore RS0030
    try { return (await http.GetAsync(new Uri("http://localhost:8080/health"))).IsSuccessStatusCode ? 0 : 1; }
    catch (HttpRequestException) { return 1; }
    catch (TaskCanceledException) { return 1; }
}

// One-shot schema creation with the migrator role (deploy/docker-compose.yml, service "migrate"); no web host, no DI
if (args.Contains("migrate"))
{
    var configuration = new ConfigurationBuilder()
        .AddJsonFile("appsettings.json", optional: true)
        .AddEnvironmentVariables()
        .Build();
    return await DatabaseMigrator.RunAsync(configuration.GetConnectionString(DatabaseMigrator.ConnectionStringName) ?? "", CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);
builder.AddFamilyHomeSecurity();
builder.AddDeviceAuthentication();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<FamilyHomeDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("FamilyHome")));
builder.AddFamilyHomeDataProtection();
builder.Services.AddSingleton<CertificateAuthorityProvider>();
builder.Services.AddSignalR();

builder.Services.AddScoped<SyncService>();
builder.Services.AddHostedService<DavSyncWorker>();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // Development: create the schema directly. Switch to EF migrations once the model is stable.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>().Database.EnsureCreatedAsync();
}

await app.Services.GetRequiredService<CertificateAuthorityProvider>().InitializeAsync();

// Development device for the walking skeleton (README); the command refuses outside Development
if (args.Contains(DevDeviceCommand.Verb))
    return await DevDeviceCommand.RunAsync(app.Services, app.Environment, args, Console.Out, CancellationToken.None);

// The order is security-relevant: header filter (checks the real proxy address) → forwarded headers → certificate
app.UseTrustedProxyCertificateHeaderFilter();
app.UseFamilyHomeSecurity();
app.UseDeviceAuthentication();

app.MapHealthChecks("/health");
app.MapDeviceEndpoints();
app.MapSyncEndpoints();
app.MapHub<SyncHub>(SyncHubMethods.HubPath);

await app.RunAsync();
return 0;

public partial class Program;
