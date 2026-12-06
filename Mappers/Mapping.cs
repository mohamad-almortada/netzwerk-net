using System.Linq.Expressions;
using Netzwerk.DTOs;
using Netzwerk.Model;

namespace Netzwerk.Mappers;

/// <summary>
/// Explizites Mapping Entity -> DTO (ersetzt AutoMapper: ab v15 kommerziell, 13.x verwundbar).
/// Projektionen sind Expressions, damit EF Core sie direkt in SQL übersetzt.
/// </summary>
public static class Mapping
{
    public static readonly Expression<Func<Marker, MarkerDto>> MarkerProjection = m => new MarkerDto
    {
        Id = m.Id,
        Title = m.Title,
        Description = m.Description,
        Lat = m.Lat,
        Lon = m.Lon,
        Status = m.Status,
        VerifiedBy = m.VerifiedBy,
        VerifiedAt = m.VerifiedAt,
        MapId = m.MapId,
        UserId = m.UserId ?? 0,
        OwnerUsername = m.User.Username,
        Score = m.Votes.Sum(v => (int)v.VoteValue),
        CategoryIds = m.Categories.Select(c => c.Id).ToList(),
        CreatedAt = m.CreatedAt
    };

    public static readonly Expression<Func<Map, MapDto>> MapProjection = m => new MapDto
    {
        Id = m.Id, Title = m.Title, Description = m.Description, IsPublic = m.IsPublic, UserId = m.UserId
    };

    public static readonly Expression<Func<Category, CategoryDto>> CategoryProjection = c =>
        new CategoryDto { Id = c.Id, Name = c.Name };

    public static readonly Expression<Func<Vote, VoteDto>> VoteProjection = v => new VoteDto
    {
        Id = v.Id, MarkerId = v.MarkerId, UserId = v.UserId, VoteValue = v.VoteValue
    };

    public static UserDto ToDto(this User u) => new()
    {
        Id = u.Id, Username = u.Username, Email = u.Email, Role = u.Role, CreatedAt = u.CreatedAt
    };

    public static PublicUserDto ToPublicDto(this User u) => new() { Id = u.Id, Username = u.Username };
}
