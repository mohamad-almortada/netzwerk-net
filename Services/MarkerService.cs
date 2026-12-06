using Microsoft.EntityFrameworkCore;
using Netzwerk.Data;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Mappers;
using Netzwerk.Model;

namespace Netzwerk.Services;

public class MarkerService(ApiContext db, ICurrentUser current) : IMarkerService
{
    /// <summary>Sichtbar: Marker auf öffentlichen Karten, auf eigenen Karten, für Admins alle.</summary>
    private IQueryable<Marker> Visible()
    {
        var me = current.Id;
        var admin = current.IsAdmin;
        return db.Markers.Where(m => admin || m.Map.IsPublic || m.Map.UserId == me);
    }

    public async Task<(IReadOnlyList<MarkerDto> Items, int Total)> GetMarkersAsync(MarkerQuery q)
    {
        var query = Visible().AsNoTracking();

        if (q.Mine)
        {
            var me = current.Id;
            if (me is null) return ([], 0); // Gäste haben keine eigenen Marker
            query = query.Where(m => m.UserId == me);
        }

        if (q.MinLat is { } minLat) query = query.Where(m => m.Lat >= minLat);
        if (q.MaxLat is { } maxLat) query = query.Where(m => m.Lat <= maxLat);
        if (q.MinLon is { } minLon) query = query.Where(m => m.Lon >= minLon);
        if (q.MaxLon is { } maxLon) query = query.Where(m => m.Lon <= maxLon);
        if (q.CategoryId is { } categoryId) query = query.Where(m => m.Categories.Any(c => c.Id == categoryId));
        if (!string.IsNullOrWhiteSpace(q.Status)) query = query.Where(m => m.Status == q.Status);
        if (q.MapId is { } mapId) query = query.Where(m => m.MapId == mapId);

        if (q.Q is not null)
        {
            var text = q.Q.Trim();
            if (text.Length < 2) throw new BadRequestException("Suchtext: mindestens 2 Zeichen.");
            // % _ \ im Suchtext sind Zeichen, keine Platzhalter (Postgres-Standard-Escape ist der Backslash).
            var escaped = text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var pattern = $"%{escaped}%";
            query = query.Where(m => EF.Functions.ILike(m.Title, pattern, "\\") || EF.Functions.ILike(m.Description, pattern, "\\"));
        }

        var total = await query.CountAsync();
        var items = await Sorted(query, q.Sort)
            .Skip((q.Page - 1) * q.PageSize)
            .Take(q.PageSize)
            .Select(Mapping.MarkerProjection)
            .ToListAsync();
        return (items, total);
    }

    /// <summary>Ohne Angabe wie bisher nach Id aufsteigend. Id ist immer der letzte Schlüssel, damit Seiten stabil bleiben.</summary>
    private static IOrderedQueryable<Marker> Sorted(IQueryable<Marker> query, string? sort) => sort switch
    {
        "newest" => query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id),
        "score" => query.OrderByDescending(m => m.Votes.Sum(v => (int)v.VoteValue)).ThenBy(m => m.Id),
        "title" => query.OrderBy(m => m.Title.ToLower()).ThenBy(m => m.Id),
        _ => query.OrderBy(m => m.Id) // oldest / Standard
    };

    public async Task<MarkerDto> GetMarkerAsync(int markerId) =>
        await Visible().AsNoTracking().Where(m => m.Id == markerId).Select(Mapping.MarkerProjection)
            .SingleOrDefaultAsync() ?? throw new NotFoundException();

    public async Task<MarkerDto> CreateMarkerAsync(MarkerRequest request)
    {
        var userId = current.Id ?? throw new ForbiddenException();
        await RequireOwnMapAsync(request.MapId);

        var now = DateTime.UtcNow;
        var marker = new Marker
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Lat = request.Lat,
            Lon = request.Lon,
            MapId = request.MapId,
            UserId = userId,
            Status = MarkerStatus.Pending, // Status setzt nur der Server (Votes oder Admin)
            Categories = await LoadCategoriesAsync(request.CategoryIds),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Markers.Add(marker);
        await db.SaveChangesAsync();
        return await GetMarkerAsync(marker.Id);
    }

    public async Task<MarkerDto> UpdateMarkerAsync(int markerId, MarkerRequest request)
    {
        var marker = await Visible().Include(m => m.Categories).SingleOrDefaultAsync(m => m.Id == markerId)
                     ?? throw new NotFoundException();
        if (!current.CanModify(marker.UserId)) throw new ForbiddenException();
        if (request.MapId != marker.MapId) await RequireOwnMapAsync(request.MapId);

        var moved = marker.Lat != request.Lat || marker.Lon != request.Lon;
        marker.Title = request.Title.Trim();
        marker.Description = request.Description.Trim();
        marker.Lat = request.Lat;
        marker.Lon = request.Lon;
        marker.MapId = request.MapId;
        marker.UpdatedAt = DateTime.UtcNow;
        marker.Categories.Clear();
        foreach (var c in await LoadCategoriesAsync(request.CategoryIds)) marker.Categories.Add(c);

        if (moved && !current.IsAdmin)
        {
            // Verschobener Marker: bisherige Bestätigungen gelten für den alten Ort nicht mehr.
            marker.Status = MarkerStatus.Pending;
            marker.VerifiedBy = null;
            marker.VerifiedAt = null;
            await db.Votes.Where(v => v.MarkerId == markerId).ExecuteDeleteAsync();
        }

        await db.SaveChangesAsync();
        return await GetMarkerAsync(markerId);
    }

    public async Task DeleteMarkerAsync(int markerId)
    {
        var marker = await Visible().SingleOrDefaultAsync(m => m.Id == markerId) ?? throw new NotFoundException();
        if (!current.CanModify(marker.UserId)) throw new ForbiddenException();

        db.Markers.Remove(marker);
        await db.SaveChangesAsync();
    }

    public async Task<MarkerDto> SetStatusAsync(int markerId, string status)
    {
        if (!current.IsAdmin) throw new ForbiddenException("Nur Admins dürfen den Status setzen.");
        var marker = await db.Markers.SingleOrDefaultAsync(m => m.Id == markerId) ?? throw new NotFoundException();

        marker.Status = status;
        var decided = status != MarkerStatus.Pending;
        marker.VerifiedBy = decided ? current.Id : null; // VerifiedBy != null: Admin-Entscheidung, Votes ändern sie nicht
        marker.VerifiedAt = decided ? DateTime.UtcNow : null;
        marker.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetMarkerAsync(markerId);
    }

    private async Task RequireOwnMapAsync(int mapId)
    {
        var map = await db.Maps.AsNoTracking().SingleOrDefaultAsync(m => m.Id == mapId)
                  ?? throw new BadRequestException("Die Karte existiert nicht.");
        if (!current.CanModify(map.UserId))
            throw new ForbiddenException("Marker können nur auf eigenen Karten angelegt werden.");
    }

    private async Task<List<Category>> LoadCategoriesAsync(List<int> ids)
    {
        var distinct = ids.Distinct().ToList();
        if (distinct.Count == 0) return [];
        var categories = await db.Categories.Where(c => distinct.Contains(c.Id)).ToListAsync();
        if (categories.Count != distinct.Count) throw new BadRequestException("Unbekannte Kategorie.");
        return categories;
    }
}
