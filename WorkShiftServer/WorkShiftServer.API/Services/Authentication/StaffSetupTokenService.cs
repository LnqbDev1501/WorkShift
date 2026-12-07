using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace WorkShiftServer.API.Services;

public readonly record struct StaffSetupTokenPayload(Guid UserId, DateTime IssuedAtUtc);

public sealed class StaffSetupTokenService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(24);

    private readonly ITimeLimitedDataProtector _protector;

    public StaffSetupTokenService(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("StaffSetup").ToTimeLimitedDataProtector();
    }

    public string CreateToken(Guid userId, DateTime? issuedAtUtc = null)
    {
        var issuedTicks = (issuedAtUtc ?? DateTime.UtcNow).ToUniversalTime().Ticks;
        var payload = $"{userId}|{issuedTicks}";
        var protectedPayload = _protector.Protect(Encoding.UTF8.GetBytes(payload), TokenLifetime);
        return WebEncoders.Base64UrlEncode(protectedPayload);
    }

    public Guid? ReadToken(string? token) => ReadTokenPayload(token)?.UserId;

    public StaffSetupTokenPayload? ReadTokenPayload(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        try
        {
            var payload = Encoding.UTF8.GetString(_protector.Unprotect(WebEncoders.Base64UrlDecode(token)));
            var parts = payload.Split('|');
            if (parts.Length == 2
                && Guid.TryParse(parts[0], out var userId)
                && long.TryParse(parts[1], out var issuedTicks))
            {
                return new StaffSetupTokenPayload(userId, new DateTime(issuedTicks, DateTimeKind.Utc));
            }

            if (parts.Length == 1 && Guid.TryParse(parts[0], out var legacyUserId))
            {
                return new StaffSetupTokenPayload(legacyUserId, DateTime.MinValue);
            }
        }
        catch
        {
            // Tampered or expired tokens are treated as invalid.
        }
        return null;
    }
}