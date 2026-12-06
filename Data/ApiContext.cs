using Microsoft.EntityFrameworkCore;
using Netzwerk.Model;

namespace Netzwerk.Data;

public class ApiContext(DbContextOptions<ApiContext> options) : DbContext(options)
{
    public DbSet<User> Users { get; set; }
    public DbSet<Category> Categories { get; set; }
    public DbSet<Marker> Markers { get; set; }
    public DbSet<Vote> Votes { get; set; }
    public DbSet<Map> Maps { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // E-Mail und Benutzername werden kleingeschrieben gespeichert -> Eindeutigkeit reicht auf DB-Ebene.
        builder.Entity<User>().HasIndex(u => u.Email).IsUnique();
        builder.Entity<User>().HasIndex(u => u.Username).IsUnique();
        builder.Entity<Category>().HasIndex(c => c.Name).IsUnique();
        // Pro Nutzer nur eine Stimme je Marker.
        builder.Entity<Vote>().HasIndex(v => new { v.MarkerId, v.UserId }).IsUnique();
        builder.Entity<Marker>().HasIndex(m => new { m.Lat, m.Lon });
        builder.Entity<RefreshToken>().HasIndex(t => t.TokenHash).IsUnique();
        builder.Entity<RefreshToken>()
            .HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Marker>()
            .HasOne(m => m.User)
            .WithMany(u => u.Markers)
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Marker>()
            .HasOne(m => m.Verifier)
            .WithMany()
            .HasForeignKey(m => m.VerifiedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Vote>()
            .HasOne(v => v.User)
            .WithMany(u => u.Votes)
            .HasForeignKey(v => v.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Vote>()
            .HasOne(v => v.Marker)
            .WithMany(m => m.Votes)
            .HasForeignKey(v => v.MarkerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}