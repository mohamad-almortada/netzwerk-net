using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Netzwerk.DTOs;
using Netzwerk.Interfaces;
using Netzwerk.Model;

namespace Netzwerk.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UserController(IUserService users) : ControllerBase
{
    /// <summary>Alle Nutzer inkl. E-Mail - nur Admins.</summary>
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<IEnumerable<UserDto>>> GetUsers() => Ok(await users.GetUsersAsync());

    /// <summary>Eigenes Profil oder (Admin) beliebiges Profil.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<ActionResult<UserDto>> GetUser(int id) => await users.GetUserAsync(id);

    /// <summary>Öffentliche Sicht (nur Id + Benutzername), für alle Angemeldeten.</summary>
    [HttpGet("{id:int}/public")]
    public async Task<ActionResult<PublicUserDto>> GetPublicUser(int id) => await users.GetPublicUserAsync(id);

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<ActionResult<UserDto>> PutUser(int id, UpdateUserRequest request) =>
        await users.UpdateUserAsync(id, request);

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Writers)]
    public async Task<IActionResult> DeleteUser(int id)
    {
        await users.DeleteUserAsync(id);
        return NoContent();
    }
}
