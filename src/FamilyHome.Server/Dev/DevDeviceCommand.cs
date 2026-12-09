using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyHome.Server.Data;
using FamilyHome.Server.Security;
using FamilyHome.Shared.Model;
using FamilyHome.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace FamilyHome.Server.Dev;

/// <summary>
/// Creates a development device without enrollment (walking skeleton): account, person and device, plus a device
/// certificate of the family CA as a PKCS#12 file. Only in the Development environment.
/// </summary>
public static class DevDeviceCommand
{
    public const string Verb = "dev-device";
    public const int Success = 0;
    public const int Refused = 2;

    public static async Task<int> RunAsync(
        IServiceProvider services, IHostEnvironment env, IReadOnlyList<string> args, TextWriter output, CancellationToken ct)
    {
        // Checked before anything else: this command bypasses enrollment and passkeys
        if (!env.IsDevelopment())
        {
            await output.WriteLineAsync("dev-device: only available in the Development environment.");
            return Refused;
        }

        if (!TryParse(args, out var options, out var error))
        {
            await output.WriteLineAsync("dev-device: " + error);
            await output.WriteLineAsync("Usage: dev-device --name <device> --account <display name> [--role parent|child] [--out <dir>]");
            return Refused;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHomeDbContext>();
        var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var ca = scope.ServiceProvider.GetRequiredService<CertificateAuthorityProvider>().Current;

        var account = await FindOrCreateAccountAsync(db, options, time, ct);
        var device = await db.Devices.SingleOrDefaultAsync(d => d.AccountId == account.Id && d.Name == options.Name, ct);
        if (device is null)
        {
            device = new Device { AccountId = account.Id, Name = options.Name, AttestationLevel = "Software" };
            db.Devices.Add(device);
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var csr = new CertificateRequest("CN=" + options.Name, key, HashAlgorithmName.SHA256).CreateSigningRequestPem();
        using var certificate = ca.IssueDeviceCertificate(csr, device.Id);
        device.CertThumbprint = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        device.CertNotAfter = new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero);
        device.IsActive = true;
        await db.SaveChangesAsync(ct);

        var path = Path.GetFullPath(Path.Combine(RepositoryRoot(), options.OutDir, options.Name + ".p12"));
        using (var withKey = certificate.CopyWithPrivateKey(key))
        {
            await WritePrivateFileAsync(path, withKey.Export(X509ContentType.Pkcs12), ct);
        }

        await output.WriteLineAsync($"Account:     {account.DisplayName} ({account.Role}, {account.Id})");
        await output.WriteLineAsync($"Device:      {device.Name} ({device.Id})");
        await output.WriteLineAsync($"Thumbprint:  {device.CertThumbprint}");
        await output.WriteLineAsync($"Valid until: {device.CertNotAfter:u}");
        await output.WriteLineAsync($"File:        {path}");
        return Success;
    }

    private static async Task<Account> FindOrCreateAccountAsync(
        FamilyHomeDbContext db, Options options, TimeProvider time, CancellationToken ct)
    {
        var existing = await db.Accounts.FirstOrDefaultAsync(a => a.IsActive && a.DisplayName == options.Account, ct);
        if (existing is not null) return existing;

        var now = time.GetUtcNow();
        var isAdmin = options.Role == Role.Parent;
        var person = new Person { DisplayName = options.Account, IsFamilyMember = true, CreatedAt = now, UpdatedAt = now };
        if (!AccountInvariants.IsValid(options.Role, isAdmin, person.Id))
            throw new InvalidOperationException("Invalid combination of role, admin privilege and person.");

        var account = new Account
        {
            DisplayName = options.Account,
            Role = options.Role,
            PersonId = person.Id,
            IsAdmin = isAdmin,
            CreatedAt = now,
        };
        person.AccountId = account.Id;
        // People are not synced in the walking skeleton, so the person is written without a change log entry
        db.People.Add(person);
        db.Accounts.Add(account);
        return account;
    }

    // "dotnet run" starts in the project folder; a relative --out is meant from the repository root
    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "FamilyHome.slnx"))) return dir.FullName;
        }

        return Directory.GetCurrentDirectory();
    }

    private static async Task WritePrivateFileAsync(string path, byte[] content, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(path)!;
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(dir);
        else Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        await using (var stream = new FileStream(path, options))
        {
            await stream.WriteAsync(content, ct);
        }

        // UnixCreateMode applies only to new files; an existing file from an earlier run keeps its old mode otherwise
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static bool TryParse(IReadOnlyList<string> args, out Options options, out string error)
    {
        options = new Options();
        error = "";
        string? name = null, account = null;
        var start = args.ToList().IndexOf(Verb) + 1;
        for (var i = start; i < args.Count; i += 2)
        {
            var value = i + 1 < args.Count ? args[i + 1] : null;
            if (value is null) { error = $"missing value for {args[i]}"; return false; }
            switch (args[i])
            {
                case "--name": name = value; break;
                case "--account": account = value.Trim(); break;
                case "--out": options = options with { OutDir = value }; break;
                case "--role" when value is "parent": options = options with { Role = Role.Parent }; break;
                case "--role" when value is "child": options = options with { Role = Role.Child }; break;
                default: error = $"unknown option or value: {args[i]} {value}"; return false;
            }
        }

        if (!IsValidName(name)) { error = "--name must be 1-40 characters of A-Z, a-z, 0-9, _ and -."; return false; }
        if (string.IsNullOrEmpty(account) || account.Length > 60) { error = "--account must be 1-60 characters."; return false; }
        options = options with { Name = name, Account = account };
        return true;
    }

    // The name becomes a file name: no path separators, no dots
    private static bool IsValidName([NotNullWhen(true)] string? name) =>
        name is { Length: >= 1 and <= 40 } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private sealed record Options
    {
        public string Name { get; init; } = "";
        public string Account { get; init; } = "";
        public Role Role { get; init; } = Role.Parent;
        // Outside the repository: the Security Gate scans the working copy for private keys, ignored files included
        public string OutDir { get; init; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".familyhome", "dev-devices");
    }
}
