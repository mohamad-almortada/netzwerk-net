using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netzwerk.Data;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Mappers;
using Netzwerk.Model;

namespace Netzwerk.Services;

public class AuthService(
    ApiContext db,
    JwtTokenService jwt,
    IOptions<JwtOptions> jwtOptions,
    IConfiguration config) : IAuthService
{
    // Wird gegen unbekannte Nutzer geprüft, damit Antwortzeiten keinen Nutzernamen verraten.
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("dummy-password");

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        var maxUsers = config.GetValue("Registration:MaxUsers", 50);
        if (maxUsers > 0 && await db.Users.CountAsync() >= maxUsers)
            throw new ForbiddenException("Registrierung derzeit geschlossen (Nutzerlimit erreicht).");

        var username = request.Username.Trim().ToLowerInvariant();
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Username == username || u.Email == email))
            throw new ConflictException("Benutzername oder E-Mail ist bereits vergeben.");

        var now = DateTime.UtcNow;
        var user = new User
        {
            Username = username,
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = AdminEmails(config).Contains(email) ? Roles.Admin : Roles.User,
            CreatedAt = now,
            UpdatedAt = now
        };
        // Jeder Nutzer bekommt eine eigene Standard-Karte, auf der er Marker anlegen kann.
        user.Maps.Add(new Map
        {
            Title = "Meine Karte", Description = "Standardkarte", IsPublic = true, CreatedAt = now, UpdatedAt = now
        });
        db.Users.Add(user);
        await db.SaveChangesAsync();

        return await IssueAsync(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        var login = request.Username.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Username == login || u.Email == login);
        var valid = BCrypt.Net.BCrypt.Verify(request.Password, user?.PasswordHash ?? DummyHash);
        if (user is null || !valid) throw new UnauthorizedAppException("Benutzername oder Passwort falsch.");

        return await IssueAsync(user);
    }

    public async Task<AuthResponse> RefreshAsync(string refreshToken)
    {
        var hash = Hash(refreshToken);
        var stored = await db.RefreshTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null) throw new UnauthorizedAppException("Ungültiges Refresh-Token.");

        if (stored.RevokedAt is not null)
        {
            // Wiederverwendung eines bereits rotierten Tokens: Diebstahl möglich -> alle Sitzungen beenden.
            await db.RefreshTokens
                .Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
            throw new UnauthorizedAppException("Refresh-Token wurde bereits verwendet.");
        }

        if (stored.ExpiresAt < DateTime.UtcNow) throw new UnauthorizedAppException("Refresh-Token abgelaufen.");

        stored.RevokedAt = DateTime.UtcNow;
        return await IssueAsync(stored.User);
    }

    public async Task LogoutAsync(string refreshToken)
    {
        var hash = Hash(refreshToken);
        await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
    }

    public AuthResponse CreateGuest()
    {
        var (token, expires) = jwt.CreateGuestToken();
        return new AuthResponse { Token = token, ExpiresAt = expires };
    }

    private async Task<AuthResponse> IssueAsync(User user)
    {
        // Aufräumen: abgelaufene bzw. lange widerrufene Tokens dieses Nutzers entfernen.
        var cutoff = DateTime.UtcNow.AddDays(-7);
        await db.RefreshTokens
            .Where(t => t.UserId == user.Id && (t.ExpiresAt < DateTime.UtcNow || t.RevokedAt < cutoff))
            .ExecuteDeleteAsync();

        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(raw),
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(jwtOptions.Value.RefreshDays)
        });
        await db.SaveChangesAsync();

        var (token, expires) = jwt.CreateAccessToken(user);
        return new AuthResponse { Token = token, ExpiresAt = expires, RefreshToken = raw, User = user.ToDto() };
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    public static HashSet<string> AdminEmails(IConfiguration config) =>
        (config.GetSection("Admin:Emails").Get<string[]>() ?? [])
        .Select(e => e.Trim().ToLowerInvariant()).ToHashSet();
}
