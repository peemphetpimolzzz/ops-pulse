using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace OpsPulse.Api.Security;

public static class CsvSanitizer
{
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        var safe = value;
        if (safe[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            safe = "'" + safe;
        }
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
}

public sealed class SessionTokenService
{
    public const string CookieName = "opspulse_session";
    private readonly byte[] _key;
    private readonly byte[] _ipSalt;

    public SessionTokenService(IConfiguration configuration)
    {
        var secret = configuration["OPSPULSE_SESSION_SECRET"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            _key = RandomNumberGenerator.GetBytes(32);
        }
        else
        {
            _key = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        }
        var ipSaltRaw = configuration["OPSPULSE_IP_SALT"] ?? "opspulse-demo-salt";
        _ipSalt = Encoding.UTF8.GetBytes(ipSaltRaw);
    }

    public string CreateToken(string userId, string displayName, string role, string department, TimeSpan? ttl = null)
    {
        var exp = DateTimeOffset.UtcNow.Add(ttl ?? TimeSpan.FromHours(12)).ToUnixTimeSeconds();
        var payload = new SessionPayload(userId, displayName, role, department, exp);
        var json = JsonSerializer.SerializeToUtf8Bytes(payload);
        var b64Payload = Base64UrlEncode(json);
        var sig = ComputeHmac(b64Payload);
        return $"{b64Payload}.{sig}";
    }

    public SessionPayload? ValidateToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var dot = token.IndexOf('.');
        if (dot <= 0 || dot >= token.Length - 1) return null;

        var payloadPart = token[..dot];
        var sigPart = token[(dot + 1)..];
        var expectedSig = ComputeHmac(payloadPart);

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(sigPart),
                Encoding.UTF8.GetBytes(expectedSig)))
        {
            return null;
        }

        try
        {
            var jsonBytes = Base64UrlDecode(payloadPart);
            var payload = JsonSerializer.Deserialize<SessionPayload>(jsonBytes);
            if (payload is null) return null;
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > payload.Exp) return null;
            return payload;
        }
        catch
        {
            return null;
        }
    }

    public string HashIp(string? remoteIp)
    {
        var raw = string.IsNullOrWhiteSpace(remoteIp) ? "unknown" : remoteIp.Trim();
        using var hmac = new HMACSHA256(_ipSalt);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexStringLower(hash)[..16];
    }

    private string ComputeHmac(string data)
    {
        using var hmac = new HMACSHA256(_key);
        return Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            _ => ""
        };
        return Convert.FromBase64String(padded);
    }

    public sealed record SessionPayload(string UserId, string DisplayName, string Role, string Department, long Exp);
}

public sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionTokenService tokenService)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "OpsPulseSession";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? token = null;

        var authHeader = Request.Headers.Authorization.ToString();
        if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            token = authHeader["Bearer ".Length..].Trim();
        }
        else if (Request.Cookies.TryGetValue(SessionTokenService.CookieName, out var cookieVal))
        {
            token = cookieVal;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var payload = tokenService.ValidateToken(token);
        if (payload is null)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid or expired session token."));
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, payload.UserId),
            new Claim(ClaimTypes.Name, payload.DisplayName),
            new Claim(ClaimTypes.Role, payload.Role),
            new Claim("department", payload.Department)
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
