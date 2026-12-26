using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellySignup.Model;
using Jellyfin.Plugin.JellySignup.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellySignup.Api;

public sealed class RegisterDto
{
    public string? Code { get; set; }
    public string? Username { get; set; }
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string? DisplayName { get; set; }
    public string? Message { get; set; }
}

public sealed class ConfirmDto
{
    public string? Token { get; set; }
}

public sealed record PublicResult(string Message);

/// <summary>Die einzigen Endpunkte, die ohne Anmeldung erreichbar sind.</summary>
[ApiController]
[Route("JellySignup")]
[AllowAnonymous]
public class SignupPublicController : ControllerBase
{
    private static readonly Regex UsernamePattern = new(@"^(?!\s)[\w\ \-'._@+]{3,32}(?<!\s)$", RegexOptions.Compiled);
    private static readonly Regex EmailPattern = new("^[^@\\s<>,;\"]+@[^@\\s<>,;\"]+\\.[^@\\s<>,;\"]+$", RegexOptions.Compiled);

    private readonly SignupStore _store;
    private readonly RateLimiter _limiter;
    private readonly MailService _mail;
    private readonly IUserManager _users;
    private readonly ICryptoProvider _crypto;
    private readonly ILogger<SignupPublicController> _logger;

    public SignupPublicController(
        SignupStore store,
        RateLimiter limiter,
        MailService mail,
        IUserManager users,
        ICryptoProvider crypto,
        ILogger<SignupPublicController> logger)
    {
        _store = store;
        _limiter = limiter;
        _mail = mail;
        _users = users;
        _crypto = crypto;
        _logger = logger;
    }

    private string Ip => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    [HttpGet("Signup")]
    public ActionResult SignupPage() => Asset("signup.html", "text/html");

    [HttpGet("Confirm")]
    public ActionResult ConfirmPage() => Asset("confirm.html", "text/html");

    [HttpGet("signup.js")]
    public ActionResult Script() => Asset("signup.js", "text/javascript");

    [HttpGet("signup.css")]
    public ActionResult Style() => Asset("signup.css", "text/css");

    [HttpPost("Register")]
    [RequestSizeLimit(8192)]
    public async Task<ActionResult> Register([FromBody] RegisterDto dto, CancellationToken ct)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || !cfg.RegistrationEnabled || !MailService.IsConfigured(cfg) || string.IsNullOrWhiteSpace(cfg.PublicUrl))
        {
            return Reply(StatusCodes.Status503ServiceUnavailable, "Die Registrierung ist derzeit nicht möglich.");
        }

        if (_limiter.IsBlocked("all:" + Ip, 20) || _limiter.IsBlocked("badcode:" + Ip, 5)
            || _limiter.IsBlocked("sent:" + Ip, 3) || _limiter.IsBlocked("sent:total", 30))
        {
            return Reply(StatusCodes.Status429TooManyRequests, "Zu viele Versuche. Bitte später erneut probieren.");
        }

        _limiter.Hit("all:" + Ip);

        var username = dto.Username?.Trim() ?? string.Empty;
        var email = dto.Email?.Trim() ?? string.Empty;
        var password = dto.Password ?? string.Empty;
        var code = dto.Code?.Trim() ?? string.Empty;

        if (!UsernamePattern.IsMatch(username))
        {
            return Reply(StatusCodes.Status400BadRequest, "Benutzername: 3 bis 32 Zeichen, nur Buchstaben, Ziffern, Leerzeichen und - _ . @ + '");
        }

        if (email.Length > 254 || !EmailPattern.IsMatch(email))
        {
            return Reply(StatusCodes.Status400BadRequest, "Bitte eine gültige E-Mail-Adresse eingeben.");
        }

        if (password.Length < 10 || password.Length > 128
            || string.Equals(password, username, StringComparison.OrdinalIgnoreCase)
            || string.Equals(password, email, StringComparison.OrdinalIgnoreCase))
        {
            return Reply(StatusCodes.Status400BadRequest, "Passwort: mindestens 10 Zeichen und nicht gleich Benutzername oder E-Mail.");
        }

        if (!_store.IsCodeUsable(code))
        {
            return BadCode();
        }

        if (_users.GetUserByName(username) is not null)
        {
            return Reply(StatusCodes.Status409Conflict, "Dieser Benutzername ist vergeben.");
        }

        var request = new SignupRequest
        {
            Username = username,
            Email = email,
            DisplayName = Cut(dto.DisplayName, 64),
            Message = Cut(dto.Message, 500),
            PasswordHash = _crypto.CreatePasswordHash(password).ToString()
        };
        var token = Tokens.NewToken();

        switch (_store.Submit(code, request, token))
        {
            case SubmitResult.InvalidCode:
                return BadCode();
            case SubmitResult.UsernameTaken:
                return Reply(StatusCodes.Status409Conflict, "Dieser Benutzername ist vergeben.");
            case SubmitResult.TooManyOpen:
                return Reply(StatusCodes.Status503ServiceUnavailable, "Zurzeit sind zu viele Anfragen offen. Bitte später erneut probieren.");
        }

        _limiter.Hit("sent:" + Ip);
        _limiter.Hit("sent:total");
        try
        {
            // Bewusst ohne Benutzereingaben im Text, damit niemand fremde Postfächer mit eigenen Inhalten belegen kann.
            var text = "Hallo,\n\nfür diese E-Mail-Adresse wurde ein Konto bei " + cfg.ServerDisplayName
                + " angefragt. Bitte bestätige die Adresse innerhalb von 24 Stunden:\n\n"
                + cfg.PublicUrl + "/JellySignup/Confirm#token=" + token
                + "\n\nDanach prüft ein Administrator die Anfrage. Warst du das nicht, ignoriere diese Nachricht.";
            await _mail.SendAsync(email, cfg.ServerDisplayName + ": E-Mail bestätigen", text, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellySignup: Bestätigungsmail konnte nicht verschickt werden");
            _store.DeleteRequest(request.Id);
            return Reply(StatusCodes.Status503ServiceUnavailable, "Die Bestätigungs-E-Mail konnte nicht verschickt werden.");
        }

        return Reply(StatusCodes.Status200OK, "Fast geschafft: Wir haben dir eine E-Mail geschickt. Bitte bestätige deine Adresse.");
    }

    [HttpPost("Confirm")]
    [RequestSizeLimit(1024)]
    public ActionResult Confirm([FromBody] ConfirmDto dto)
    {
        if (_limiter.IsBlocked("confirm:" + Ip, 20))
        {
            return Reply(StatusCodes.Status429TooManyRequests, "Zu viele Versuche. Bitte später erneut probieren.");
        }

        _limiter.Hit("confirm:" + Ip);
        return _store.Confirm(dto.Token ?? string.Empty) switch
        {
            ConfirmResult.Ok => Reply(StatusCodes.Status200OK, "Bestätigt. Ein Administrator prüft jetzt deine Anfrage."),
            ConfirmResult.DuplicateEmail => Reply(StatusCodes.Status409Conflict, "Für diese Adresse liegt bereits eine Anfrage vor."),
            _ => Reply(StatusCodes.Status400BadRequest, "Der Link ist ungültig oder abgelaufen.")
        };
    }

    private static string Cut(string? value, int max)
    {
        var v = value?.Trim() ?? string.Empty;
        return v.Length > max ? v[..max] : v;
    }

    private ActionResult BadCode()
    {
        _limiter.Hit("badcode:" + Ip);
        return Reply(StatusCodes.Status400BadRequest, "Der Einladungscode ist ungültig, abgelaufen oder verbraucht.");
    }

    private ActionResult Reply(int status, string message) => StatusCode(status, new PublicResult(message));

    private ActionResult Asset(string name, string type)
    {
        using var stream = typeof(Plugin).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".Web." + name);
        if (stream is null)
        {
            return NotFound();
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        Response.Headers["X-Frame-Options"] = "DENY";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["Cache-Control"] = "no-store";
        return Content(reader.ReadToEnd(), type + "; charset=utf-8");
    }
}
