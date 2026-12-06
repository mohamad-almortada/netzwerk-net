using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Netzwerk.Data;

namespace Netzwerk.Tests;

/// <summary>
/// Startet die echte API gegen eine eigene Postgres-Datenbank (Standard: netzwerk_test auf localhost:5432,
/// überschreibbar mit TEST_DB_CONNECTION). Die Datenbank wird bei jedem Testlauf neu angelegt.
/// Konfiguration läuft über Umgebungsvariablen, weil Program.cs sie schon beim Aufbau liest.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local";

    public ApiFactory()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_DB_CONNECTION")
                         ?? "Host=localhost;Port=5432;Database=netzwerk_test;Username=postgres;Password=dev";
        var env = new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Testing",
            ["ConnectionStrings__DefaultConnection"] = connection,
            ["Jwt__Key"] = "test-key-test-key-test-key-test-key-1234567890",
            ["Jwt__Issuer"] = "netzwerk-tests",
            ["Jwt__Audience"] = "netzwerk-tests",
            ["RateLimiting__AuthPermitLimit"] = "100000",
            ["RateLimiting__GlobalPermitLimit"] = "100000",
            ["Registration__MaxUsers"] = "0",
            ["Verification__Threshold"] = "2",
            ["Admin__Emails__0"] = AdminEmail,
            ["Database__MigrateOnStartup"] = "true",
            ["Seed__DevData"] = "false"
        };
        foreach (var (key, value) in env) Environment.SetEnvironmentVariable(key, value);

        // Frische Datenbank: Migrationen laufen beim App-Start (MigrateOnStartup).
        var options = new DbContextOptionsBuilder<ApiContext>().UseNpgsql(connection).Options;
        using var db = new ApiContext(options);
        db.Database.EnsureDeleted();
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory>;
