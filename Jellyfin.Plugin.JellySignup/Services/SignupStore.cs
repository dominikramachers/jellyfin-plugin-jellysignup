using System.Text.Json;
using Jellyfin.Plugin.JellySignup.Model;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.JellySignup.Services;

public enum SubmitResult
{
    Ok,
    InvalidCode,
    UsernameTaken,
    TooManyOpen
}

public enum ConfirmResult
{
    Ok,
    Invalid,
    DuplicateEmail
}

/// <summary>Einladungen und Anfragen als JSON im Datenordner.</summary>
public sealed class SignupStore
{
    private const int MaxOpenRequests = 25;
    private readonly object _lock = new();
    private readonly string _path;

    public SignupStore(IApplicationPaths paths)
    {
        var dir = Path.Combine(paths.DataPath, "jellysignup");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "data.json");
    }

    public List<Invite> GetInvites()
    {
        lock (_lock)
        {
            return Load().Invites.OrderByDescending(i => i.CreatedUtc).ToList();
        }
    }

    public List<SignupRequest> GetRequests()
    {
        lock (_lock)
        {
            return Load().Requests.OrderByDescending(r => r.CreatedUtc).ToList();
        }
    }

    public string CreateInvite(string note, int days, int maxUses)
    {
        var code = Tokens.NewCode();
        lock (_lock)
        {
            var data = Load();
            data.Invites.Add(new Invite
            {
                Id = Guid.NewGuid(),
                CodeHash = Tokens.Hash(Tokens.NormalizeCode(code)),
                Hint = code[^4..],
                Note = note,
                CreatedUtc = DateTime.UtcNow,
                ExpiresUtc = DateTime.UtcNow.AddDays(days),
                MaxUses = maxUses
            });
            Save(data);
        }

        return code;
    }

    public void RevokeInvite(Guid id)
    {
        lock (_lock)
        {
            var data = Load();
            var invite = data.Invites.FirstOrDefault(i => i.Id == id);
            if (invite is null)
            {
                return;
            }

            invite.Revoked = true;
            data.Requests.RemoveAll(r => r.InviteId == id && r.Status == RequestStatus.Unconfirmed);
            Save(data);
        }
    }

    public void DeleteRequest(Guid id)
    {
        lock (_lock)
        {
            var data = Load();
            if (data.Requests.RemoveAll(r => r.Id == id) > 0)
            {
                Save(data);
            }
        }
    }

    public bool IsCodeUsable(string code)
    {
        lock (_lock)
        {
            return FindInvite(Load(), code) is not null;
        }
    }

    /// <summary>Legt eine unbestätigte Anfrage an. Ein erneutes Absenden mit gleichem Code und gleicher Adresse ersetzt die alte.</summary>
    public SubmitResult Submit(string code, SignupRequest request, string token)
    {
        lock (_lock)
        {
            var data = Load();
            var invite = FindInvite(data, code);
            if (invite is null)
            {
                return SubmitResult.InvalidCode;
            }

            data.Requests.RemoveAll(r => r.Status == RequestStatus.Unconfirmed && r.InviteId == invite.Id && Same(r.Email, request.Email));
            var open = data.Requests.Count(r => r.Status == RequestStatus.Unconfirmed && r.InviteId == invite.Id);
            if (invite.Uses + open >= invite.MaxUses)
            {
                return SubmitResult.InvalidCode;
            }

            if (data.Requests.Any(r => Same(r.Username, request.Username)))
            {
                return SubmitResult.UsernameTaken;
            }

            if (data.Requests.Count >= MaxOpenRequests)
            {
                return SubmitResult.TooManyOpen;
            }

            request.Id = Guid.NewGuid();
            request.InviteId = invite.Id;
            request.CreatedUtc = DateTime.UtcNow;
            request.TokenHash = Tokens.Hash(token);
            request.TokenExpiresUtc = DateTime.UtcNow.AddHours(24);
            data.Requests.Add(request);
            Save(data);
            return SubmitResult.Ok;
        }
    }

    public ConfirmResult Confirm(string token)
    {
        var hash = Tokens.Hash(token);
        lock (_lock)
        {
            var data = Load();
            var request = data.Requests.FirstOrDefault(r => r.Status == RequestStatus.Unconfirmed && r.TokenHash == hash);
            var invite = request is null ? null : data.Invites.FirstOrDefault(i => i.Id == request.InviteId);
            if (request is null || invite is null || invite.Revoked || invite.Uses >= invite.MaxUses)
            {
                return ConfirmResult.Invalid;
            }

            if (data.Requests.Any(r => r.Status == RequestStatus.Pending && Same(r.Email, request.Email)))
            {
                data.Requests.Remove(request);
                Save(data);
                return ConfirmResult.DuplicateEmail;
            }

            request.Status = RequestStatus.Pending;
            request.ConfirmedUtc = DateTime.UtcNow;
            request.TokenHash = null;
            request.TokenExpiresUtc = null;
            invite.Uses++;
            Save(data);
            return ConfirmResult.Ok;
        }
    }

    /// <summary>Löscht abgelaufene unbestätigte Anfragen samt Passwort-Hash.</summary>
    public void Purge()
    {
        lock (_lock)
        {
            Load();
        }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static Invite? FindInvite(StoreData data, string code)
    {
        var hash = Tokens.Hash(Tokens.NormalizeCode(code));
        return data.Invites.FirstOrDefault(i => i.CodeHash == hash && !i.Revoked && i.ExpiresUtc > DateTime.UtcNow && i.Uses < i.MaxUses);
    }

    private StoreData Load()
    {
        if (!File.Exists(_path))
        {
            return new StoreData();
        }

        var data = JsonSerializer.Deserialize<StoreData>(File.ReadAllText(_path)) ?? new StoreData();
        if (data.Requests.RemoveAll(r => r.Status == RequestStatus.Unconfirmed && r.TokenExpiresUtc < DateTime.UtcNow) > 0)
        {
            Save(data);
        }

        return data;
    }

    private void Save(StoreData data) =>
        SafeFile.Write(_path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
}
