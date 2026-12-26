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

/// <summary>Einladungen, Anfragen, Profile und Reset-Tokens als JSON im Datenordner.</summary>
public sealed class SignupStore
{
    private readonly object _lock = new();
    private readonly string _path;

    public SignupStore(IApplicationPaths paths)
    {
        var dir = Path.Combine(paths.DataPath, "jellysignup");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "data.json");
    }

    /// <summary>Liest eine Kopie des Bestands.</summary>
    public T Read<T>(Func<StoreData, T> read)
    {
        lock (_lock)
        {
            return read(Load());
        }
    }

    /// <summary>Ändert den Bestand unter Sperre und speichert.</summary>
    public T Change<T>(Func<StoreData, T> change)
    {
        lock (_lock)
        {
            var data = Load();
            var result = change(data);
            Save(data);
            return result;
        }
    }

    public void Change(Action<StoreData> change) => Change(d =>
    {
        change(d);
        return true;
    });

    public SignupRequest? GetRequest(Guid id) => Read(d => d.Requests.FirstOrDefault(r => r.Id == id));

    public void SetStep(Guid requestId, string step, string state, string message = "") => Change(d =>
    {
        var request = d.Requests.FirstOrDefault(r => r.Id == requestId);
        if (request is not null)
        {
            request.Steps[step] = new Step { State = state, Message = message.Length > 300 ? message[..300] : message };
        }
    });

    public string CreateInvite(string note, int days, int maxUses, Guid? profileId)
    {
        var code = Tokens.NewCode();
        Change(d => d.Invites.Add(new Invite
        {
            Id = Guid.NewGuid(),
            CodeHash = Tokens.Hash(Tokens.NormalizeCode(code)),
            Hint = code[^4..],
            Note = note,
            CreatedUtc = DateTime.UtcNow,
            ExpiresUtc = DateTime.UtcNow.AddDays(days),
            MaxUses = maxUses,
            ProfileId = profileId
        }));
        return code;
    }

    public void RevokeInvite(Guid id) => Change(d =>
    {
        var invite = d.Invites.FirstOrDefault(i => i.Id == id);
        if (invite is not null)
        {
            invite.Revoked = true;
            d.Requests.RemoveAll(r => r.InviteId == id && r.Status == RequestStatus.Unconfirmed);
        }
    });

    public bool IsCodeUsable(string code) => Read(d => FindInvite(d, code) is not null);

    /// <summary>Legt eine unbestätigte Anfrage an. Ein erneutes Absenden mit gleichem Code und gleicher Adresse ersetzt die alte.</summary>
    public SubmitResult Submit(string code, SignupRequest request, string token, int maxOpen) => Change(data =>
    {
        var invite = FindInvite(data, code);
        if (invite is null)
        {
            return SubmitResult.InvalidCode;
        }

        data.Requests.RemoveAll(r => r.Status == RequestStatus.Unconfirmed && r.InviteId == invite.Id && Same(r.Email, request.Email));
        var waiting = data.Requests.Count(r => r.Status == RequestStatus.Unconfirmed && r.InviteId == invite.Id);
        if (invite.Uses + waiting >= invite.MaxUses)
        {
            return SubmitResult.InvalidCode;
        }

        if (data.Requests.Any(r => IsOpen(r) && Same(r.Username, request.Username)))
        {
            return SubmitResult.UsernameTaken;
        }

        if (data.Requests.Count(IsOpen) >= maxOpen)
        {
            return SubmitResult.TooManyOpen;
        }

        request.Id = Guid.NewGuid();
        request.InviteId = invite.Id;
        request.ProfileId = invite.ProfileId;
        request.CreatedUtc = DateTime.UtcNow;
        request.TokenHash = Tokens.Hash(token);
        request.TokenExpiresUtc = DateTime.UtcNow.AddHours(24);
        data.Requests.Add(request);
        return SubmitResult.Ok;
    });

    public (ConfirmResult Result, string Username) Confirm(string token)
    {
        var hash = Tokens.Hash(token);
        return Change(data =>
        {
            var request = data.Requests.FirstOrDefault(r => r.Status == RequestStatus.Unconfirmed && r.TokenHash == hash);
            var invite = request is null ? null : data.Invites.FirstOrDefault(i => i.Id == request.InviteId);
            if (request is null || invite is null || invite.Revoked || invite.Uses >= invite.MaxUses)
            {
                return (ConfirmResult.Invalid, string.Empty);
            }

            if (data.Requests.Any(r => r.Status == RequestStatus.Pending && Same(r.Email, request.Email)))
            {
                data.Requests.Remove(request);
                return (ConfirmResult.DuplicateEmail, string.Empty);
            }

            request.Status = RequestStatus.Pending;
            request.ConfirmedUtc = DateTime.UtcNow;
            request.TokenHash = null;
            request.TokenExpiresUtc = null;
            invite.Uses++;
            return (ConfirmResult.Ok, request.Username);
        });
    }

    /// <summary>Löschfristen: abgelehnte Anfragen nach 30 Tagen, abgelaufene Reset-Tokens sofort.</summary>
    public void Purge() => Change(d =>
    {
        d.Requests.RemoveAll(r => r.Status == RequestStatus.Rejected && r.DecidedUtc < DateTime.UtcNow.AddDays(-30));
        d.Resets.RemoveAll(r => r.ExpiresUtc < DateTime.UtcNow);
    });

    /// <summary>Nach einem Neustart mitten in einer Genehmigung den Zustand wieder eindeutig machen.</summary>
    public void Recover() => Change(d =>
    {
        foreach (var r in d.Requests.Where(r => r.Status == RequestStatus.Approving))
        {
            r.Status = r.UserId is null ? RequestStatus.Pending : RequestStatus.Approved;
        }
    });

    private static bool IsOpen(SignupRequest r) =>
        r.Status is RequestStatus.Unconfirmed or RequestStatus.Pending or RequestStatus.Approving;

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
