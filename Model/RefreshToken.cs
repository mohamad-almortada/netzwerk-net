using System.ComponentModel.DataAnnotations;

namespace Netzwerk.Model;

/// <summary>Serverseitig gespeichert wird nur der SHA-256-Hash des Tokens.</summary>
public class RefreshToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    [MaxLength(64)] public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public User User { get; set; } = null!;
}
