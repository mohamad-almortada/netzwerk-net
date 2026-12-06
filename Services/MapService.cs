using Microsoft.EntityFrameworkCore;
using Netzwerk.Data;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Mappers;
using Netzwerk.Model;

namespace Netzwerk.Services;

public class MapService(ApiContext db, ICurrentUser current) : IMapService
{
    /// <summary>Sichtbar: öffentliche Karten, eigene Karten, für Admins alle.</summary>
    private IQueryable<Map> Visible()
    {
        var me = current.Id;
        var admin = current.IsAdmin;
        return db.Maps.Where(m => admin || m.IsPublic || m.UserId == me);
    }

    public async Task<IEnumerable<MapDto>> GetMapsAsync(bool mine)
    {
        var me = current.Id;
        var query = mine ? db.Maps.Where(m => m.UserId == me) : Visible();
        return await query.AsNoTracking().OrderBy(m => m.Id).Select(Mapping.MapProjection).ToListAsync();
    }

    public async Task<MapDto> GetMapAsync(int mapId) =>
        await Visible().AsNoTracking().Where(m => m.Id == mapId).Select(Mapping.MapProjection).SingleOrDefaultAsync()
        ?? throw new NotFoundException();

    public async Task<MapDto> CreateMapAsync(MapRequest request)
    {
        var now = DateTime.UtcNow;
        var map = new Map
        {
            UserId = current.Id ?? throw new ForbiddenException(),
            Title = request.Title.Trim(), Description = request.Description.Trim(),
            IsPublic = request.IsPublic, CreatedAt = now, UpdatedAt = now
        };
        db.Maps.Add(map);
        await db.SaveChangesAsync();
        return await GetMapAsync(map.Id);
    }

    public async Task<MapDto> UpdateMapAsync(int mapId, MapRequest request)
    {
        var map = await Visible().SingleOrDefaultAsync(m => m.Id == mapId) ?? throw new NotFoundException();
        if (!current.CanModify(map.UserId)) throw new ForbiddenException();

        map.Title = request.Title.Trim();
        map.Description = request.Description.Trim();
        map.IsPublic = request.IsPublic;
        map.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetMapAsync(mapId);
    }

    public async Task DeleteMapAsync(int mapId)
    {
        var map = await Visible().SingleOrDefaultAsync(m => m.Id == mapId) ?? throw new NotFoundException();
        if (!current.CanModify(map.UserId)) throw new ForbiddenException();

        // Votes auf Markern dieser Karte werden per Cascade (Marker -> Vote) mitgelöscht.
        db.Maps.Remove(map);
        await db.SaveChangesAsync();
    }
}
