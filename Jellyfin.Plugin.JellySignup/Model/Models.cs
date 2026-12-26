namespace Jellyfin.Plugin.JellySignup.Model;

public static class RequestStatus
{
    public const string Unconfirmed = "unconfirmed";
    public const string Pending = "pending";
    public const string Approving = "approving";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}

public static class StepName
{
    public const string Jellyfin = "jellyfin";
    public const string Seerr = "seerr";
    public const string Payment = "payment";
    public const string Mail = "mail";
}

public static class StepState
{
    public const string Ok = "ok";
    public const string Error = "error";
    public const string Open = "open";
}

public sealed class Step
{
    public string State { get; set; } = StepState.Open;
    public string Message { get; set; } = string.Empty;
}

/// <summary>Rechte-Vorlage, die beim Genehmigen angewendet wird.</summary>
public sealed class Profile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? TemplateUserId { get; set; }
    public bool SeerrCustom { get; set; }
    public int SeerrPermissions { get; set; }
    public int MovieQuotaLimit { get; set; }
    public int MovieQuotaDays { get; set; }
    public int TvQuotaLimit { get; set; }
    public int TvQuotaDays { get; set; }
    public bool PaymentEnabled { get; set; }
    public decimal PaymentAmount { get; set; }
    public int PaymentDueDay { get; set; } = 1;
    public bool PaymentExempt { get; set; }
}

public sealed class Invite
{
    public Guid Id { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public string Hint { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public int MaxUses { get; set; } = 1;
    public int Uses { get; set; }
    public bool Revoked { get; set; }
    public Guid? ProfileId { get; set; }
}

public sealed class SignupRequest
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Status { get; set; } = RequestStatus.Unconfirmed;
    public Guid InviteId { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? ConfirmedUtc { get; set; }
    public string? TokenHash { get; set; }
    public DateTime? TokenExpiresUtc { get; set; }
    public Guid? ProfileId { get; set; }
    public Guid? UserId { get; set; }
    public DateTime? DecidedUtc { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Dictionary<string, Step> Steps { get; set; } = new();
}

public sealed class ResetToken
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public DateTime ExpiresUtc { get; set; }
}

public sealed class StoreData
{
    public List<Invite> Invites { get; set; } = new();
    public List<SignupRequest> Requests { get; set; } = new();
    public List<Profile> Profiles { get; set; } = new();
    public List<ResetToken> Resets { get; set; } = new();
}
