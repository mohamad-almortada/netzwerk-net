using System.Net.Http.Headers;
using System.Net.Http.Json;
using Netzwerk.DTOs;

namespace Netzwerk.Tests;

/// <summary>Kleiner Helfer: ein HttpClient mit Token eines frisch registrierten Nutzers.</summary>
public class TestClient
{
    public HttpClient Http { get; }
    public AuthResponse Auth { get; private set; } = null!;
    public int UserId => Auth.User!.Id;
    public string Username => Auth.User!.Username;

    private TestClient(HttpClient http) => Http = http;

    public static async Task<TestClient> RegisterAsync(ApiFactory factory, string? email = null)
    {
        var name = "u" + Guid.NewGuid().ToString("N")[..10];
        var client = new TestClient(factory.CreateClient());
        var response = await client.Http.PostAsJsonAsync("/api/Auth/register",
            new RegisterRequest { Username = name, Email = email ?? $"{name}@test.local", Password = "passwort123" });
        response.EnsureSuccessStatusCode();
        client.SetAuth((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
        return client;
    }

    /// <summary>Der Test-Admin (E-Mail steht in Admin:Emails): beim ersten Aufruf registriert, danach nur Login.</summary>
    public static async Task<TestClient> AdminAsync(ApiFactory factory)
    {
        var client = new TestClient(factory.CreateClient());
        var register = await client.Http.PostAsJsonAsync("/api/Auth/register",
            new RegisterRequest { Username = "testadmin", Email = ApiFactory.AdminEmail, Password = "passwort123" });
        var response = register.IsSuccessStatusCode
            ? register
            : await client.Http.PostAsJsonAsync("/api/Auth/login",
                new LoginRequest { Username = "testadmin", Password = "passwort123" });
        response.EnsureSuccessStatusCode();
        client.SetAuth((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
        return client;
    }

    public static async Task<TestClient> GuestAsync(ApiFactory factory)
    {
        var client = new TestClient(factory.CreateClient());
        var response = await client.Http.PostAsync("/api/Auth/guest", null);
        response.EnsureSuccessStatusCode();
        client.SetAuth((await response.Content.ReadFromJsonAsync<AuthResponse>())!);
        return client;
    }

    public static TestClient Anonymous(ApiFactory factory) => new(factory.CreateClient());

    public void SetAuth(AuthResponse auth)
    {
        Auth = auth;
        Http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
    }

    /// <summary>Id der automatisch angelegten Standardkarte.</summary>
    public async Task<int> DefaultMapIdAsync()
    {
        var maps = await Http.GetFromJsonAsync<List<MapDto>>("/api/Map?mine=true");
        return maps![0].Id;
    }

    public async Task<MarkerDto> CreateMarkerAsync(int mapId, double lat = 51.0, double lon = 7.0, string title = "Test",
        List<int>? categories = null)
    {
        var response = await Http.PostAsJsonAsync("/api/Marker",
            new MarkerRequest { Title = title, Lat = lat, Lon = lon, MapId = mapId, CategoryIds = categories ?? [] });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MarkerDto>())!;
    }
}
