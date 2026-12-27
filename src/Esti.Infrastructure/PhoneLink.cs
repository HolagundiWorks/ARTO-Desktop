using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Esti.Application;
using Esti.Domain;
using Microsoft.Data.Sqlite;

namespace Esti.Infrastructure;

/// <summary>A phone this company syncs with. Its key is protected for this Windows user.</summary>
/// <param name="Address">Its address and port on the network, as the phone last showed them.</param>
public sealed record Phone(string Id, string Name, string Address, string Key, DateTimeOffset? Synced);

/// <summary>A client as both apps keep it. <paramref name="Registration"/> is a GSTIN or a PAN.</summary>
/// <param name="New">Never exchanged before. A client that was, and is gone on one side, was deleted there.</param>
public sealed record PhoneClient(string Name, string Contact, string Registration, string Phone, string Email, string Address, bool New = false);

/// <summary>A project made on the phone that has none here yet.</summary>
public sealed record PhoneProject(string Id, string Code, string Name, string Number, string Client, string Location, string Site);

public sealed record PhoneSynced(int Projects, int Clients, int Bills)
{
    public bool Changed => Projects + Clients + Bills > 0;
}

/// <summary>
/// Syncs the company with the COBIT phone app at the address the phone shows for a PC's browser. This PC asks and the phone
/// answers, so the PC needs no open port. The phone's code is entered once; from then on both prove a shared key, and the
/// phone may change its address and certificate.
/// </summary>
public sealed class PhoneLink(CompanyWorkspace company, IProjectWorkbook workbook, Action<string, Exception>? log = null)
{
    public const string FileName = "phones.json";
    public const int DefaultPort = 8080;
    private const int LargestAnswer = 24 * 1024 * 1024;
    private const int MostItems = 5000;
    private static readonly SemaphoreSlim One = new(1, 1);

    private sealed record Phones(string Id, Phone[] List);
    private sealed record Paired(string Id, string Name, string Key);
    private sealed record Greeting(string Name, string Proof, bool Waiting);
    private sealed record Offer(long Since, string[] Linked, PhoneProject[] Projects, PhoneClient[] Clients);

    private string StorePath => Path.Combine(company.Folder, FileName);

    public IReadOnlyList<Phone> List() => Read().List;

    /// <summary>The address in the form the phone expects, from what was typed or copied out of a browser.</summary>
    public static string Address(string typed)
    {
        var text = typed.Trim();
        var scheme = text.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) text = text[(scheme + 3)..];
        text = text.Split('/')[0];
        var parts = text.Split(':');
        var port = DefaultPort;
        if (parts.Length > 2 || parts[0].Split('.').Length != 4 || !IPAddress.TryParse(parts[0], out _)
            || parts.Length == 2 && !(int.TryParse(parts[1], out port) && port is > 0 and <= 65535))
            throw new ArgumentException("Enter the address the phone shows under Use on PC, such as 192.168.1.10:8080.");
        return $"{parts[0]}:{port}";
    }

    /// <summary>The certificate fingerprint of the phone at an address, as the phone shows it. Nothing else is sent.</summary>
    public static async Task<string> ReadFingerprint(string address, CancellationToken cancel = default)
    {
        var (_, seen) = await Send(address, null, "", "/api/sync/none", "{}", cancel);
        return seen;
    }

    /// <summary>The phone at this address if it proves the key of one paired before; its new address is kept. Null if it is not one.</summary>
    public async Task<Phone?> Recognise(string address, CancellationToken cancel = default)
    {
        foreach (var phone in List())
            if (await Greet(phone with { Address = address }, true, cancel) is not null)
            {
                var found = phone with { Address = address };
                Keep(found);
                return found;
            }
        return null;
    }

    /// <summary>Pairs with a phone whose fingerprint was compared.</summary>
    public async Task<Phone> Pair(string address, string fingerprint, string code, CancellationToken cancel = default)
    {
        code = new string(code.Where(char.IsDigit).ToArray());
        if (code.Length != 6) throw new ArgumentException("Enter the six-digit code on the phone.");
        var id = Identify();
        var made = Read<Paired>((await Send(address, fingerprint, "", "/api/sync/pair",
            JsonSerializer.Serialize(new { Code = code, Pc = id, Name = Environment.MachineName }), cancel)).Text);
        if (string.IsNullOrWhiteSpace(made.Id) || string.IsNullOrWhiteSpace(made.Name) || made.Key is not { Length: 64 } || !made.Key.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("The phone gave an answer that cannot be used. Update the app on the phone.");
        var phone = new Phone(made.Id, made.Name, address, Convert.ToBase64String(ProtectedFile.Transform(Encoding.ASCII.GetBytes(made.Key), true)), null);
        Keep(phone);
        return phone;
    }

    /// <summary>Forgets a phone. What came from it stays.</summary>
    public void Remove(Phone phone) => Write(Read() is var held ? held with { List = held.List.Where(item => item.Id != phone.Id).ToArray() } : held);

    /// <summary>Whether the phone answers and has something to send. False when it is out of reach, which is usual.</summary>
    public async Task<bool> Waiting(Phone phone, CancellationToken cancel = default)
    {
        try { return (await Greet(phone, true, cancel))?.Greeting.Waiting ?? false; }
        catch (InvalidOperationException) { return false; }
    }

    /// <param name="automatic">Not asked for by a person. It does not keep the phone's page open.</param>
    public async Task<PhoneSynced> Sync(Phone phone, string user, bool automatic = false, CancellationToken cancel = default)
    {
        await One.WaitAsync(cancel);
        try
        {
            var (_, fingerprint) = await Greet(phone, automatic, cancel)
                ?? throw new InvalidOperationException("The phone does not know this PC any more. Enter the code it shows to connect again.");
            var key = Key(phone);
            var done = await Task.Run(() => Exchange(async (step, body) => (await Send(phone.Address, fingerprint, key, "/api/sync/" + step, body, cancel)).Text,
                user.Length > 0 ? user : phone.Name), cancel);
            Keep(phone with { Synced = DateTimeOffset.Now });
            if (done.Changed) new OfficeLog(company.Folder).Add(user.Length > 0 ? user : phone.Name, "Synced with the phone", "", phone.Name);
            return done;
        }
        finally { One.Release(); }
    }

    /// <summary>One sync: the phone says what is new there, gets what is here, and hands over its bills.</summary>
    internal async Task<PhoneSynced> Exchange(Func<string, string, Task<string>> ask, string user)
    {
        var offer = Read<Offer>(await ask("begin", "{}"));
        if (offer.Projects is null || offer.Clients is null || offer.Linked is null || offer.Projects.Length > MostItems || offer.Clients.Length > MostItems)
            throw new InvalidDataException("The phone gave an answer that cannot be used.");
        var records = new SiteRecords(company.Folder);
        var directory = new OfficeDirectory(Path.Combine(company.Folder, "office.json"));
        var clients = AddClients(directory, offer.Clients);
        var here = Projects();
        var links = new Dictionary<string, string>();
        var made = AddProjects(offer, here, links, directory.Read().Company.Name);
        var ids = here.Select(project => project.Id).ToHashSet();
        var profile = directory.Read();
        var took = Read<SiteExchange>(await ask("take", JsonSerializer.Serialize(new
        {
            Company = profile.Company.Name, Exchange = records.Exchange(new(offer.Since, []), user, ids), Projects = here, Links = links,
            Clients = profile.Clients.Select(client => new PhoneClient(client.Name, client.Contact, client.Gstin.Length > 0 ? client.Gstin : client.Pan,
                client.Phone, client.Email, client.Address))
        })));
        if (took.Records is null) throw new InvalidDataException("The phone gave an answer that cannot be used.");
        if (took.Records.Length > 0) await ask("answer", JsonSerializer.Serialize(records.Exchange(took, user, ids)));
        return new(made, clients, took.Records.Length);
    }

    private List<SiteProject> Projects()
    {
        var all = new List<SiteProject>();
        foreach (var path in company.Projects().Where(File.Exists))
            try { all.Add(SiteProjects.Read(workbook, path)); }
            catch (Exception error) when (error is SqliteException or InvalidDataException or JsonException or InvalidOperationException
                or ArgumentException or IOException)
            {
                log?.Invoke("phone projects", error);
            }
        return all;
    }

    // One of the same name and client is the same project. The rest are made here, without an estimate.
    private int AddProjects(Offer offer, List<SiteProject> here, Dictionary<string, string> links, string builder)
    {
        var made = 0;
        var used = offer.Linked.ToHashSet();
        foreach (var project in offer.Projects)
        {
            if (string.IsNullOrWhiteSpace(project?.Id) || string.IsNullOrWhiteSpace(project.Name) || project.Name.Length > 300) continue;
            var same = here.FirstOrDefault(item => !used.Contains(item.Id) && Same(item.Name, project.Name) && Same(item.Client, project.Client));
            if (same is null)
            {
                var path = company.NewProjectPath(project.Code ?? "", project.Name);
                workbook.Create(path, new(project.Number ?? "", project.Name, project.Location ?? "", project.Client ?? "")
                    { Profile = new() { BuilderCode = project.Code ?? "", SiteAddress = project.Site ?? "", Contractor = builder } });
                here.Add(same = SiteProjects.Read(workbook, path));
                made++;
            }
            used.Add(same.Id);
            links[project.Id] = same.Id;
        }
        return made;
    }

    private int AddClients(OfficeDirectory directory, PhoneClient[] sent)
    {
        // Records that follow an office server are changed there.
        if (OfficeRecords.Link(company.Folder) is not null) return 0;
        var count = 0;
        OfficeProfile Merge(OfficeProfile profile)
        {
            count = 0;
            var all = profile.Clients.ToList();
            foreach (var client in sent)
            {
                if (string.IsNullOrWhiteSpace(client?.Name) || client.Name.Length > 300) continue;
                var at = all.FindIndex(item => Same(item.Name, client.Name));
                if (at < 0 && !client.New) continue;
                var held = at < 0 ? new OfficeContact(client.Name.Trim()) { Id = Guid.NewGuid().ToString("N") } : all[at];
                string Or(string value, string? other) => value.Length > 0 ? value : other?.Trim() ?? "";
                var filled = held with { Contact = Or(held.Contact, client.Contact), Phone = Or(held.Phone, client.Phone),
                    Email = Or(held.Email, client.Email), Address = Or(held.Address, client.Address) };
                filled = Registered(filled, client.Registration?.Trim().ToUpperInvariant() ?? "");
                if (at >= 0 && filled == held) continue;
                if (at < 0) all.Add(filled); else all[at] = filled;
                count++;
            }
            return profile with { Clients = [.. all] };
        }
        Merge(directory.Read());
        if (count > 0) directory.Update(Merge);
        return count;
    }

    // The phone takes any text there; only a valid number is kept here.
    private static OfficeContact Registered(OfficeContact contact, string number)
    {
        if (number.Length == 0 || contact.Gstin.Length > 0 || contact.Pan.Length > 0) return contact;
        var with = number.Length == 15 ? contact with { Gstin = number } : contact with { Pan = number };
        try
        {
            with.Validated();
            return with;
        }
        catch (ArgumentException) { return contact; }
    }

    private static bool Same(string? one, string? other) => string.Equals(one?.Trim(), other?.Trim(), StringComparison.OrdinalIgnoreCase);

    // The phone proves the key for the very certificate it answers with, so nothing between the two can pass for it.
    private async Task<(Greeting Greeting, string Fingerprint)?> Greet(Phone phone, bool automatic, CancellationToken cancel)
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var (text, fingerprint) = await Send(phone.Address, null, "", "/api/sync/hello",
            JsonSerializer.Serialize(new { Pc = Identify(), Nonce = nonce, Auto = automatic }), cancel);
        var greeting = Read<Greeting>(text);
        var proof = HMACSHA256.HashData(Convert.FromHexString(Key(phone)), Encoding.UTF8.GetBytes($"cobit-sync\n{nonce}\n{fingerprint}"));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Convert.ToHexString(proof)), Encoding.ASCII.GetBytes(greeting.Proof ?? ""))
            ? (greeting, fingerprint) : null;
    }

    private static string Key(Phone phone)
    {
        try { return Encoding.ASCII.GetString(ProtectedFile.Transform(Convert.FromBase64String(phone.Key), false)); }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            throw new InvalidOperationException("This phone was connected by another Windows user or PC. Connect it again here.", error);
        }
    }

    private static T Read<T>(string text) where T : class => SiteJson.Read<T>(text, "answer of the phone");

    /// <param name="fingerprint">The only certificate to accept, or null to accept any and report it.</param>
    private static async Task<(string Text, string Fingerprint)> Send(string address, string? fingerprint, string key, string path, string body,
        CancellationToken cancel)
    {
        var seen = "";
        using var handler = new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(6),
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                {
                    if (certificate is null) return false;
                    seen = Fingerprint(certificate);
                    return fingerprint is null || seen == fingerprint;
                }
            }
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = LargestAnswer };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{address}{path}")
            { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (key.Length > 0) request.Headers.Authorization = new("Bearer", key);
        try
        {
            using var response = await client.SendAsync(request, cancel);
            var text = await response.Content.ReadAsStringAsync(cancel);
            // An app that does not know the path has still shown its certificate.
            if (response.IsSuccessStatusCode || path == "/api/sync/none") return (text, seen);
            throw new InvalidOperationException(Refusal(text));
        }
        catch (HttpRequestException error) when (error.InnerException is System.Security.Authentication.AuthenticationException && fingerprint is not null && seen != fingerprint)
        {
            throw new InvalidOperationException("Another device answers at that address now. Check the address on the phone.", error);
        }
        catch (Exception error) when (error is HttpRequestException || error is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            throw new InvalidOperationException($"No answer from {address}. Open Use on PC on the phone and check that both are on the same Wi-Fi.", error);
        }
    }

    private static string Refusal(string text)
    {
        try
        {
            using var said = JsonDocument.Parse(text);
            if (said.RootElement.TryGetProperty("error", out var error) && error.GetString() is { Length: > 0 } message) return message;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException) { }
        return "The phone gave an answer that cannot be used. Update the app on the phone.";
    }

    private static string Fingerprint(X509Certificate certificate) =>
        string.Join(':', SHA256.HashData(certificate.GetRawCertData()).Select(value => value.ToString("X2")));

    private Phones Read()
    {
        if (!File.Exists(StorePath)) return new("", []);
        var held = JsonData.Read<Phones>(StorePath, "list of phones");
        return held is { Id: not null, List: not null } ? held : throw new InvalidDataException("The list of phones is damaged.");
    }

    private string Identify()
    {
        var held = Read();
        if (held.Id.Length > 0) return held.Id;
        held = held with { Id = Guid.NewGuid().ToString("N") };
        Write(held);
        return held.Id;
    }

    private void Keep(Phone phone)
    {
        var held = Read();
        var at = Array.FindIndex(held.List, item => item.Id == phone.Id);
        Write(held with { List = at < 0 ? [.. held.List, phone] : held.List.Select((item, i) => i == at ? phone : item).ToArray() });
    }

    private void Write(Phones phones)
    {
        var temporary = StorePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(phones));
        File.Move(temporary, StorePath, true);
    }
}
