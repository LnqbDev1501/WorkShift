using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace WorkShiftServer.API.Services;

public enum EmailChangeStage
{
    ConfirmOldEmail,
    ConfirmNewEmail
}

public readonly record struct EmailChangeTokenPayload(
    EmailChangeStage Stage,
    Guid UserId,
    string CurrentEmail,
    string NewEmail,
    string Nonce);

/// <summary>
/// Creates and validates short-lived, tamper-proof email-change verification tokens.
/// No database storage is required; single-use tracking uses in-memory cache.
/// </summary>
public sealed class ProfileEmailChangeTokenService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);

    private const string OldStageCode = "old";
    private const string NewStageCode = "new";

    private readonly ITimeLimitedDataProtector _protector;
    private readonly IMemoryCache _memoryCache;

    public ProfileEmailChangeTokenService(IDataProtectionProvider provider, IMemoryCache memoryCache)
    {
        _protector = provider.CreateProtector("ProfileEmailChange").ToTimeLimitedDataProtector();
        _memoryCache = memoryCache;
    }

    public string CreateToken(EmailChangeStage stage, Guid userId, string currentEmail, string newEmail)
    {
        var stageCode = stage == EmailChangeStage.ConfirmOldEmail ? OldStageCode : NewStageCode;
        var nonce = Guid.NewGuid().ToString("N");
        var payload = $"{stageCode}|{userId}|{currentEmail.Trim().ToLowerInvariant()}|{newEmail.Trim().ToLowerInvariant()}|{nonce}";
        var protectedPayload = _protector.Protect(Encoding.UTF8.GetBytes(payload), TokenLifetime);
        return WebEncoders.Base64UrlEncode(protectedPayload);
    }

    public EmailChangeTokenPayload? ReadToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        try
        {
            var payload = Encoding.UTF8.GetString(_protector.Unprotect(WebEncoders.Base64UrlDecode(token)));
            var parts = payload.Split('|');
            if (parts.Length != 5)
                return null;

            EmailChangeStage stage;
            if (parts[0] == OldStageCode)
                stage = EmailChangeStage.ConfirmOldEmail;
            else if (parts[0] == NewStageCode)
                stage = EmailChangeStage.ConfirmNewEmail;
            else
                return null;

            if (!Guid.TryParse(parts[1], out var userId))
                return null;

            var currentEmail = parts[2].Trim();
            var newEmail = parts[3].Trim();
            var nonce = parts[4].Trim();
            if (string.IsNullOrWhiteSpace(currentEmail) || string.IsNullOrWhiteSpace(newEmail) || string.IsNullOrWhiteSpace(nonce))
                return null;

            return new EmailChangeTokenPayload(stage, userId, currentEmail, newEmail, nonce);
        }
        catch
        {
            // Tampered or expired tokens are treated as invalid.
            return null;
        }
    }

    public bool TryAcquireTokenUse(string nonce)
    {
        var key = GetUsedKey(nonce);
        if (_memoryCache.TryGetValue(key, out _))
            return false;

        _memoryCache.Set(key, true, TokenLifetime);
        return true;
    }

    public void ReleaseTokenUse(string nonce)
    {
        _memoryCache.Remove(GetUsedKey(nonce));
    }

    private static string GetUsedKey(string nonce) => $"profile-email-change:used:{nonce}";
}
