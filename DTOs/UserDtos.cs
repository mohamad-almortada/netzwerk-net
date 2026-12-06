using System.ComponentModel.DataAnnotations;

namespace Netzwerk.DTOs;

/// <summary>Eigene Sicht / Admin-Sicht. Enthält nie Passwort oder Hash.</summary>
public class UserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

/// <summary>Was andere Nutzer von einem Nutzer sehen dürfen (keine E-Mail).</summary>
public class PublicUserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
}

public class UpdateUserRequest
{
    [RegularExpression("^[A-Za-z0-9_.-]{3,32}$", ErrorMessage = "Benutzername: 3-32 Zeichen (Buchstaben, Ziffern, _ . -).")]
    public string? Username { get; set; }

    [EmailAddress, StringLength(256)] public string? Email { get; set; }
}
