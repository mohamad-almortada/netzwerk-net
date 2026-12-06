using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;

namespace Netzwerk.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AuthController(IAuthService auth, IUserService users, ICurrentUser current) : ControllerBase
{
    // Login, Registrierung und Gast: strenges Limit (Policy "auth", siehe Program.cs).
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request) => await auth.LoginAsync(request);

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request) => await auth.RegisterAsync(request);

    [HttpPost("guest")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public ActionResult<AuthResponse> Guest() => auth.CreateGuest();

    /// <summary>Tauscht ein Refresh-Token gegen ein neues Token-Paar (Rotation).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request) =>
        await auth.RefreshAsync(request.RefreshToken);

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(RefreshRequest request)
    {
        await auth.LogoutAsync(request.RefreshToken);
        return NoContent();
    }

    /// <summary>Beendet alle Sitzungen des Nutzers (Refresh-Tokens); ein bereits ausgestelltes Access-Token gilt bis zum Ablauf.</summary>
    [HttpPost("logout-all")]
    [Authorize(Roles = Model.Roles.Writers)]
    public async Task<IActionResult> LogoutAll()
    {
        await auth.LogoutAllAsync(current.Id!.Value);
        return NoContent();
    }

    /// <summary>Ändert das Passwort, meldet alle anderen Geräte ab und liefert ein neues Token-Paar.</summary>
    [HttpPut("password")]
    [Authorize(Roles = Model.Roles.Writers)]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> ChangePassword(ChangePasswordRequest request) =>
        await auth.ChangePasswordAsync(current.Id!.Value, request);

    [HttpGet("me")]
    [Authorize(Roles = Model.Roles.Writers)]
    public async Task<ActionResult<UserDto>> Me() => await users.GetUserAsync(current.Id!.Value);
}
