using Microsoft.EntityFrameworkCore;
using Netzwerk.Data;
using Netzwerk.Model;

namespace Netzwerk.Services;

/// <summary>
/// Nur für lokale Entwicklung (Seed:DevData=true): Testnutzer, Kategorien und Beispiel-Marker.
/// Idempotent - kann bei jedem Start laufen.
/// </summary>
public static class DevDataSeeder
{
    public static async Task SeedAsync(ApiContext db)
    {
        foreach (var name in new[] { "Treffpunkt", "Veranstaltung", "Hilfe", "Sonstiges" })
            if (!await db.Categories.AnyAsync(c => c.Name == name))
                db.Categories.Add(new Category { Name = name });

        var dev = await EnsureUserAsync(db, "dev", "dev@example.com", "dev12345", Roles.Admin);
        var alice = await EnsureUserAsync(db, "alice", "alice@example.com", "alice12345", Roles.User);
        await db.SaveChangesAsync();

        var devMap = await EnsureMapAsync(db, dev, "Meine Karte", isPublic: true);
        var alicePrivate = await EnsureMapAsync(db, alice, "Alice privat", isPublic: false);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var samples = new[]
        {
            (Map: devMap, Owner: dev, Title: "Wuppertal Hbf", Desc: "Treffpunkt", Lat: 51.2562, Lon: 7.1508),
            (Map: devMap, Owner: dev, Title: "Köln Hbf", Desc: "Treffpunkt", Lat: 50.9430, Lon: 6.9589),
            (Map: alicePrivate, Owner: alice, Title: "Alices Geheimort", Desc: "nur für Alice sichtbar", Lat: 51.2200, Lon: 6.7943)
        };
        foreach (var m in samples)
            if (!await db.Markers.AnyAsync(x => x.Title == m.Title))
                db.Markers.Add(new Marker
                {
                    MapId = m.Map.Id, UserId = m.Owner.Id, Title = m.Title, Description = m.Desc,
                    Lat = m.Lat, Lon = m.Lon, CreatedAt = now, UpdatedAt = now
                });
        await db.SaveChangesAsync();
    }

    private static async Task<User> EnsureUserAsync(ApiContext db, string username, string email, string password, string role)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            user = new User
            {
                Username = username, Email = email, Role = role,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            };
            db.Users.Add(user);
        }
        else
        {
            user.Username = username;
            user.Role = role;
        }

        return user;
    }

    private static async Task<Map> EnsureMapAsync(ApiContext db, User owner, string title, bool isPublic)
    {
        var map = await db.Maps.FirstOrDefaultAsync(m => m.UserId == owner.Id && m.Title == title);
        if (map is null)
        {
            map = new Map { UserId = owner.Id, Title = title, Description = "Dev-Daten", IsPublic = isPublic, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            db.Maps.Add(map);
        }

        return map;
    }
}
