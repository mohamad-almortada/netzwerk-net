using Microsoft.EntityFrameworkCore;
using Netzwerk.Data;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Mappers;

namespace Netzwerk.Services;

public class UserService(ApiContext db, ICurrentUser current) : IUserService
{
    public async Task<IEnumerable<UserDto>> GetUsersAsync()
    {
        if (!current.IsAdmin) throw new ForbiddenException();
        var users = await db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync();
        return users.Select(u => u.ToDto());
    }

    public async Task<UserDto> GetUserAsync(int userId)
    {
        RequireSelfOrAdmin(userId);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId)
                   ?? throw new NotFoundException();
        return user.ToDto();
    }

    public async Task<PublicUserDto> GetPublicUserAsync(int userId)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId)
                   ?? throw new NotFoundException();
        return user.ToPublicDto();
    }

    public async Task<UserDto> UpdateUserAsync(int userId, UpdateUserRequest request)
    {
        RequireSelfOrAdmin(userId);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId) ?? throw new NotFoundException();

        if (request.Username is not null)
        {
            var username = request.Username.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(u => u.Username == username && u.Id != userId))
                throw new ConflictException("Benutzername ist bereits vergeben.");
            user.Username = username;
        }

        if (request.Email is not null)
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(u => u.Email == email && u.Id != userId))
                throw new ConflictException("E-Mail ist bereits vergeben.");
            user.Email = email;
        }

        user.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return user.ToDto();
    }

    public async Task DeleteUserAsync(int userId)
    {
        RequireSelfOrAdmin(userId);
        if (!await db.Users.AnyAsync(u => u.Id == userId)) throw new NotFoundException();

        // Marker/Votes verweisen mit Restrict auf den Nutzer -> in der richtigen Reihenfolge entfernen.
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Markers.Where(m => m.VerifiedBy == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.VerifiedBy, (int?)null));
        await db.Votes.Where(v => v.UserId == userId).ExecuteDeleteAsync();
        await db.Markers.Where(m => m.UserId == userId).ExecuteDeleteAsync();
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(); // Karten + Refresh-Tokens: Cascade
        await tx.CommitAsync();
    }

    private void RequireSelfOrAdmin(int userId)
    {
        if (!current.IsAdmin && current.Id != userId) throw new ForbiddenException();
    }
}
