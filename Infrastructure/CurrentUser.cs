using Netzwerk.Model;

namespace Netzwerk.Infrastructure;

/// <summary>Der angemeldete Aufrufer, gelesen aus den Token-Claims (uid, role).</summary>
public interface ICurrentUser
{
    /// <summary>Null bei Gästen und anonymen Aufrufen.</summary>
    int? Id { get; }
    string? Role { get; }
    bool IsAdmin { get; }

    /// <summary>Darf eine Ressource ändern, die <paramref name="ownerId"/> gehört (Besitzer oder Admin).</summary>
    bool CanModify(int? ownerId);
}

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public int? Id => int.TryParse(Principal?.FindFirst("uid")?.Value, out var id) ? id : null;
    public string? Role => Principal?.FindFirst("role")?.Value;
    public bool IsAdmin => Role == Roles.Admin;
    public bool CanModify(int? ownerId) => IsAdmin || (Id is not null && ownerId == Id);
}
