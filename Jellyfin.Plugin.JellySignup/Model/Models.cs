namespace Jellyfin.Plugin.JellySignup.Model;

public static class RequestStatus
{
    public const string Unconfirmed = "unconfirmed";
    public const string Pending = "pending";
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
}

public sealed class StoreData
{
    public List<Invite> Invites { get; set; } = new();
    public List<SignupRequest> Requests { get; set; } = new();
}
