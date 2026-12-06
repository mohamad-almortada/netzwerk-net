using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Netzwerk.Model;

namespace Netzwerk.Services;

/// <summary>
/// Einheitliche Claims für alle Tokens: sub, uid (nur echte Nutzer), name, role, jti.
/// </summary>
public class JwtTokenService(IOptions<JwtOptions> options)
{
    private readonly JwtOptions _o = options.Value;

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user) =>
        Create(user.Id.ToString(), user.Id, user.Username, user.Role, TimeSpan.FromHours(_o.ExpiresHours));

    public (string Token, DateTime ExpiresAt) CreateGuestToken() =>
        Create($"guest_{Guid.NewGuid():N}", null, "guest", Roles.Guest, TimeSpan.FromHours(1));

    private (string, DateTime) Create(string sub, int? uid, string name, string role, TimeSpan validFor)
    {
        var claims = new List<Claim>
        {
            new("sub", sub), new("name", name), new("role", role), new("jti", Guid.NewGuid().ToString("N"))
        };
        if (uid is not null) claims.Add(new Claim("uid", uid.Value.ToString()));

        var expires = DateTime.UtcNow.Add(validFor);
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expires,
            Issuer = _o.Issuer,
            Audience = _o.Audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_o.Key)), SecurityAlgorithms.HmacSha256)
        };
        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
