using System.Net;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Netzwerk.Data;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Model;
using Netzwerk.Services;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ---------- Konfiguration prüfen ----------
var jwtSettings = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwtSettings.Issuer) || string.IsNullOrWhiteSpace(jwtSettings.Audience) ||
    Encoding.UTF8.GetByteCount(jwtSettings.Key) < 32 || jwtSettings.Key.StartsWith("Override"))
    throw new InvalidOperationException(
        "Jwt:Key (mind. 32 Zeichen), Jwt:Issuer und Jwt:Audience fehlen. " +
        "Lokal: dotnet user-secrets set \"Jwt:Key\" \"...\"; im Container: Umgebungsvariablen Jwt__Key usw.");

// ---------- Services ----------
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddHttpContextAccessor();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Netzwerk API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "JWT eintragen (ohne \"Bearer \"). Token via POST /api/Auth/login.",
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

builder.Services.AddDbContext<ApiContext>(options =>
    options.UseNpgsql(config.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IMapService, MapService>();
builder.Services.AddScoped<IMarkerService, MarkerService>();
builder.Services.AddScoped<IVoteService, VoteService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.Configure<JwtOptions>(config.GetSection("Jwt"));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // Claims behalten ihre Namen (uid, role, name)
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key)),
            RoleClaimType = "role",
            NameClaimType = "name",
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();

// ---------- Rate Limiting ----------
var rateLimitCfg = config.GetSection("RateLimiting");
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Allgemeines Limit pro Client-IP, großzügig genug für eine Karten-SPA.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = rateLimitCfg.GetValue("GlobalPermitLimit", 300),
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1)
            }));

    // Strenges Limit nur für Login/Registrierung/Gast (Brute-Force-Schutz).
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = rateLimitCfg.GetValue("AuthPermitLimit", 5),
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(rateLimitCfg.GetValue("AuthWindowMinutes", 5))
            }));
});

var allowedOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:3000"];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyMethod().AllowAnyHeader().WithExposedHeaders("X-Total-Count")));

// Hinter einem Reverse Proxy: nur dessen X-Forwarded-For/-Proto auswerten, sonst sieht der Rate Limiter nur die Proxy-IP.
var forwardedCfg = config.GetSection("ForwardedHeaders");
var useForwardedHeaders = forwardedCfg.GetValue("Enabled", false);
if (useForwardedHeaders)
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // Standard: nur Loopback vertrauen. Weitere Proxys explizit eintragen, sonst ließe sich die IP fälschen.
        foreach (var ip in forwardedCfg.GetSection("KnownProxies").Get<string[]>() ?? [])
            options.KnownProxies.Add(IPAddress.Parse(ip));
        foreach (var cidr in forwardedCfg.GetSection("KnownNetworks").Get<string[]>() ?? [])
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr));
    });

// ---------- Pipeline ----------
var app = builder.Build();

if (useForwardedHeaders) app.UseForwardedHeaders();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();
// CORS vor dem Rate Limiter, damit auch 429-Antworten CORS-Header tragen.
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", async (ApiContext db) =>
        await db.Database.CanConnectAsync()
            ? Results.Ok(new { status = "ok" })
            : Results.Json(new { status = "database unavailable" }, statusCode: 503))
    .AllowAnonymous()
    .DisableRateLimiting();

// ---------- Start: Migrationen, Admins, Dev-Daten ----------
// Unter `dotnet ef` (Entwurfszeit) dürfen Migrationen/Seeding nicht automatisch laufen.
var runsUnderEfTools = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "ef";
if (!runsUnderEfTools)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApiContext>();
    if (config.GetValue("Database:MigrateOnStartup", false)) await db.Database.MigrateAsync();

    await AuthService.PurgeTokensAsync(db);

    var adminEmails = AuthService.AdminEmails(config);
    if (adminEmails.Count > 0)
        await db.Users.Where(u => adminEmails.Contains(u.Email) && u.Role != Roles.Admin)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, Roles.Admin));

    if (config.GetValue("Seed:DevData", false) && app.Environment.IsDevelopment())
        await DevDataSeeder.SeedAsync(db);
}

app.Run();

// Für WebApplicationFactory in den Integrationstests.
public partial class Program;
