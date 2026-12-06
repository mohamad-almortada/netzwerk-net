using System.ComponentModel.DataAnnotations;

namespace Netzwerk.DTOs;

public class RegisterRequest
{
    [Required, RegularExpression("^[A-Za-z0-9_.-]{3,32}$",
         ErrorMessage = "Benutzername: 3-32 Zeichen (Buchstaben, Ziffern, _ . -).")]
    public string Username { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    // bcrypt verarbeitet maximal 72 Bytes.
    [Required, StringLength(72, MinimumLength = 8, ErrorMessage = "Passwort: 8-72 Zeichen.")]
    public string Password { get; set; } = string.Empty;
}

public class LoginRequest
{
    /// <summary>Benutzername oder E-Mail.</summary>
    [Required, StringLength(256)] public string Username { get; set; } = string.Empty;
    [Required, StringLength(128)] public string Password { get; set; } = string.Empty;
}

public class RefreshRequest
{
    [Required, StringLength(256)] public string RefreshToken { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    [Required, StringLength(128)] public string CurrentPassword { get; set; } = string.Empty;

    [Required, StringLength(72, MinimumLength = 8, ErrorMessage = "Passwort: 8-72 Zeichen.")]
    public string NewPassword { get; set; } = string.Empty;
}

public class AuthResponse
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public string? RefreshToken { get; set; }
    public UserDto? User { get; set; }
}
