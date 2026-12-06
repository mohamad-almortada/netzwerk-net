using System.Net;
using System.Net.Http.Json;
using Netzwerk.DTOs;

namespace Netzwerk.Tests;

[Collection("api")]
public class ApiTests(ApiFactory factory)
{
    // ---------- Auth ----------

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        var anon = TestClient.Anonymous(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.GetAsync("/api/Marker")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.GetAsync("/api/User")).StatusCode);
    }

    [Fact]
    public async Task Health_is_public()
    {
        var response = await TestClient.Anonymous(factory).Http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Register_login_me_roundtrip_and_never_leaks_password()
    {
        var user = await TestClient.RegisterAsync(factory);
        Assert.Equal("User", user.Auth.User!.Role);
        Assert.False(string.IsNullOrEmpty(user.Auth.RefreshToken));

        var me = await user.Http.GetAsync("/api/Auth/me");
        var body = await me.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.DoesNotContain("assword", body);

        // Login per Benutzername und per E-Mail (Groß-/Kleinschreibung egal)
        var anon = TestClient.Anonymous(factory);
        foreach (var login in new[] { user.Username, user.Auth.User!.Email.ToUpperInvariant() })
        {
            var ok = await anon.Http.PostAsJsonAsync("/api/Auth/login",
                new LoginRequest { Username = login, Password = "passwort123" });
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
    }

    [Fact]
    public async Task Login_with_wrong_password_is_401()
    {
        var user = await TestClient.RegisterAsync(factory);
        var response = await TestClient.Anonymous(factory).Http.PostAsJsonAsync("/api/Auth/login",
            new LoginRequest { Username = user.Username, Password = "falsch-falsch" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_rejects_duplicates_and_invalid_input()
    {
        var user = await TestClient.RegisterAsync(factory);
        var anon = TestClient.Anonymous(factory);

        var duplicate = await anon.Http.PostAsJsonAsync("/api/Auth/register",
            new RegisterRequest { Username = user.Username.ToUpperInvariant(), Email = "andere@test.local", Password = "passwort123" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var weak = await anon.Http.PostAsJsonAsync("/api/Auth/register",
            new RegisterRequest { Username = "neuernutzer", Email = "neu@test.local", Password = "kurz" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);

        var badEmail = await anon.Http.PostAsJsonAsync("/api/Auth/register",
            new RegisterRequest { Username = "neuernutzer", Email = "keine-mail", Password = "passwort123" });
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_tokens_and_reuse_revokes_everything()
    {
        var user = await TestClient.RegisterAsync(factory);
        var first = user.Auth.RefreshToken!;
        var anon = TestClient.Anonymous(factory);

        var second = await anon.Http.PostAsJsonAsync("/api/Auth/refresh", new RefreshRequest { RefreshToken = first });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var rotated = (await second.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(first, rotated.RefreshToken);

        // Altes Token erneut benutzen -> 401 und auch das neue Token ist danach ungültig
        var reuse = await anon.Http.PostAsJsonAsync("/api/Auth/refresh", new RefreshRequest { RefreshToken = first });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        var afterReuse = await anon.Http.PostAsJsonAsync("/api/Auth/refresh", new RefreshRequest { RefreshToken = rotated.RefreshToken! });
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Logout_invalidates_refresh_token()
    {
        var user = await TestClient.RegisterAsync(factory);
        var anon = TestClient.Anonymous(factory);
        var logout = await anon.Http.PostAsJsonAsync("/api/Auth/logout", new RefreshRequest { RefreshToken = user.Auth.RefreshToken! });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var refresh = await anon.Http.PostAsJsonAsync("/api/Auth/refresh", new RefreshRequest { RefreshToken = user.Auth.RefreshToken! });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    // ---------- Gäste ----------

    [Fact]
    public async Task Guest_can_read_but_not_write_or_vote()
    {
        var owner = await TestClient.RegisterAsync(factory);
        var marker = await owner.CreateMarkerAsync(await owner.DefaultMapIdAsync());
        var guest = await TestClient.GuestAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await guest.Http.GetAsync("/api/Marker")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.Http.GetAsync($"/api/Marker/{marker.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.Http.PostAsJsonAsync("/api/Marker",
            new MarkerRequest { Title = "x", Lat = 1, Lon = 1, MapId = marker.MapId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.Http.PostAsJsonAsync("/api/Vote",
            new VoteRequest { MarkerId = marker.Id, VoteValue = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.Http.GetAsync("/api/Auth/me")).StatusCode);
    }

    // ---------- Marker & Besitz ----------

    [Fact]
    public async Task Marker_owner_and_status_come_from_the_server()
    {
        var user = await TestClient.RegisterAsync(factory);
        var other = await TestClient.RegisterAsync(factory);
        var mapId = await user.DefaultMapIdAsync();

        // Der Client versucht, Besitzer und Verifizierung vorzugeben - beides muss ignoriert werden.
        var response = await user.Http.PostAsJsonAsync("/api/Marker", new
        {
            title = "Mein Ort", lat = 50.5, lon = 7.5, mapId,
            userId = other.UserId, status = "verified", verifiedBy = other.UserId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var marker = (await response.Content.ReadFromJsonAsync<MarkerDto>())!;
        Assert.Equal(user.UserId, marker.UserId);
        Assert.Equal(user.Username, marker.OwnerUsername);
        Assert.Equal("pending", marker.Status);
        Assert.Null(marker.VerifiedBy);
        Assert.True(marker.Id > 0);
    }

    [Fact]
    public async Task Marker_validation_rejects_bad_coordinates_and_foreign_maps()
    {
        var user = await TestClient.RegisterAsync(factory);
        var other = await TestClient.RegisterAsync(factory);
        var mapId = await user.DefaultMapIdAsync();

        var badLat = await user.Http.PostAsJsonAsync("/api/Marker", new MarkerRequest { Title = "x", Lat = 123, Lon = 1, MapId = mapId });
        Assert.Equal(HttpStatusCode.BadRequest, badLat.StatusCode);

        var noTitle = await user.Http.PostAsJsonAsync("/api/Marker", new MarkerRequest { Title = "", Lat = 1, Lon = 1, MapId = mapId });
        Assert.Equal(HttpStatusCode.BadRequest, noTitle.StatusCode);

        // Auf der Karte eines anderen darf man nichts anlegen
        var foreignMap = await other.DefaultMapIdAsync();
        var foreign = await user.Http.PostAsJsonAsync("/api/Marker", new MarkerRequest { Title = "x", Lat = 1, Lon = 1, MapId = foreignMap });
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);

        var unknownCategory = await user.Http.PostAsJsonAsync("/api/Marker",
            new MarkerRequest { Title = "x", Lat = 1, Lon = 1, MapId = mapId, CategoryIds = [999999] });
        Assert.Equal(HttpStatusCode.BadRequest, unknownCategory.StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_can_change_or_delete_a_marker()
    {
        var owner = await TestClient.RegisterAsync(factory);
        var other = await TestClient.RegisterAsync(factory);
        var marker = await owner.CreateMarkerAsync(await owner.DefaultMapIdAsync());
        var update = new MarkerRequest { Title = "gekapert", Lat = 1, Lon = 1, MapId = marker.MapId };

        Assert.Equal(HttpStatusCode.Forbidden, (await other.Http.PutAsJsonAsync($"/api/Marker/{marker.Id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Http.DeleteAsync($"/api/Marker/{marker.Id}")).StatusCode);

        update.Title = "umbenannt";
        update.Lat = marker.Lat; update.Lon = marker.Lon;
        var ok = await owner.Http.PutAsJsonAsync($"/api/Marker/{marker.Id}", update);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("umbenannt", (await ok.Content.ReadFromJsonAsync<MarkerDto>())!.Title);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Http.DeleteAsync($"/api/Marker/{marker.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.Http.GetAsync($"/api/Marker/{marker.Id}")).StatusCode);
    }

    [Fact]
    public async Task Private_maps_are_invisible_to_others()
    {
        var owner = await TestClient.RegisterAsync(factory);
        var other = await TestClient.RegisterAsync(factory);
        var mapResponse = await owner.Http.PostAsJsonAsync("/api/Map", new MapRequest { Title = "Geheim", IsPublic = false });
        var map = (await mapResponse.Content.ReadFromJsonAsync<MapDto>())!;
        var marker = await owner.CreateMarkerAsync(map.Id, title: "Versteck");

        Assert.Equal(HttpStatusCode.OK, (await owner.Http.GetAsync($"/api/Marker/{marker.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.GetAsync($"/api/Marker/{marker.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.GetAsync($"/api/Map/{map.Id}")).StatusCode);

        var visibleToOther = await other.Http.GetFromJsonAsync<List<MarkerDto>>("/api/Marker?pageSize=500");
        Assert.DoesNotContain(visibleToOther!, m => m.Id == marker.Id);
    }

    [Fact]
    public async Task Marker_list_supports_bounding_box_pagination_and_category_filter()
    {
        var admin = await TestClient.AdminAsync(factory);
        var user = await TestClient.RegisterAsync(factory);
        var mapId = await user.DefaultMapIdAsync();

        var categoryName = "Kat" + Guid.NewGuid().ToString("N")[..8];
        var created = await admin.Http.PostAsJsonAsync("/api/Category", new CategoryRequest { Name = categoryName });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var category = (await created.Content.ReadFromJsonAsync<CategoryDto>())!;

        // Eigener, sonst leerer Kartenausschnitt (Südpol-Region) -> nur unsere Marker
        await user.CreateMarkerAsync(mapId, -80.1, 100.1, "A", [category.Id]);
        await user.CreateMarkerAsync(mapId, -80.2, 100.2, "B");
        await user.CreateMarkerAsync(mapId, -80.3, 100.3, "C", [category.Id]);
        await user.CreateMarkerAsync(mapId, 10, 10, "außerhalb");

        var box = "minLat=-81&maxLat=-79&minLon=99&maxLon=101";
        var all = await user.Http.GetAsync($"/api/Marker?{box}");
        Assert.Equal(3, (await all.Content.ReadFromJsonAsync<List<MarkerDto>>())!.Count);
        Assert.Equal("3", all.Headers.GetValues("X-Total-Count").Single());

        var page = await user.Http.GetAsync($"/api/Marker?{box}&page=2&pageSize=2");
        Assert.Single((await page.Content.ReadFromJsonAsync<List<MarkerDto>>())!);
        Assert.Equal("3", page.Headers.GetValues("X-Total-Count").Single());

        var filtered = await user.Http.GetFromJsonAsync<List<MarkerDto>>($"/api/Marker?{box}&categoryId={category.Id}");
        Assert.Equal(["A", "C"], filtered!.Select(m => m.Title).Order().ToArray());
        Assert.All(filtered!, m => Assert.Contains(category.Id, m.CategoryIds));

        Assert.Equal(HttpStatusCode.BadRequest, (await user.Http.GetAsync("/api/Marker?pageSize=100000")).StatusCode);
    }

    // ---------- Suche und Sortierung ----------

    private static string Token() => "zq" + Guid.NewGuid().ToString("N")[..10];

    private static async Task<List<MarkerDto>> ListAsync(TestClient client, string query)
    {
        var response = await client.Http.GetAsync($"/api/Marker?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<MarkerDto>>())!;
    }

    [Fact]
    public async Task Marker_search_matches_title_and_description_case_insensitive()
    {
        var user = await TestClient.RegisterAsync(factory);
        var mapId = await user.DefaultMapIdAsync();
        var token = Token();
        await user.CreateMarkerAsync(mapId, title: $"Treff {token}");
        var withDescription = await user.Http.PostAsJsonAsync("/api/Marker", new MarkerRequest
            { Title = "Nur Beschreibung", Description = $"hier: {token}", Lat = 1, Lon = 1, MapId = mapId });
        withDescription.EnsureSuccessStatusCode();
        await user.CreateMarkerAsync(mapId, title: "Anderer " + Token());

        var hits = await ListAsync(user, $"q={token.ToUpperInvariant()}");
        Assert.Equal(2, hits.Count);
        var total = (await user.Http.GetAsync($"/api/Marker?q={token}")).Headers.GetValues("X-Total-Count").Single();
        Assert.Equal("2", total);
    }

    [Fact]
    public async Task Marker_search_treats_wildcards_as_literal_characters()
    {
        var user = await TestClient.RegisterAsync(factory);
        var mapId = await user.DefaultMapIdAsync();
        var token = Token();
        await user.CreateMarkerAsync(mapId, title: $"{token} 50% Rabatt");
        await user.CreateMarkerAsync(mapId, title: $"{token} 50x Rabatt");
        await user.CreateMarkerAsync(mapId, title: $"{token}_a");
        await user.CreateMarkerAsync(mapId, title: $"{token}Xa");

        Assert.Single(await ListAsync(user, $"q={Uri.EscapeDataString(token + " 50% R")}"));
        Assert.Single(await ListAsync(user, $"q={Uri.EscapeDataString(token + "_a")}"));
        Assert.Empty(await ListAsync(user, "q=%25%25")); // "%%" ist kein Wildcard
    }

    [Fact]
    public async Task Marker_search_validates_input_and_respects_visibility()
    {
        var owner = await TestClient.RegisterAsync(factory);
        var other = await TestClient.RegisterAsync(factory);
        var token = Token();
        var map = (await (await owner.Http.PostAsJsonAsync("/api/Map", new MapRequest { Title = "Geheim", IsPublic = false }))
            .Content.ReadFromJsonAsync<MapDto>())!;
        await owner.CreateMarkerAsync(map.Id, title: $"Versteck {token}");

        Assert.Single(await ListAsync(owner, $"q={token}"));
        Assert.Empty(await ListAsync(other, $"q={token}"));

        foreach (var bad in new[] { "q=a", "q=" + new string('x', 101), "q=%20a%20", "sort=zufall" })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.Http.GetAsync($"/api/Marker?{bad}")).StatusCode);
    }

    [Fact]
    public async Task Marker_sort_orders_by_age_score_and_title_with_stable_pages()
    {
        var user = await TestClient.RegisterAsync(factory);
        var voter = await TestClient.RegisterAsync(factory);
        var mapId = await user.DefaultMapIdAsync();
        var token = Token();
        var b = await user.CreateMarkerAsync(mapId, title: $"{token} b");
        var a = await user.CreateMarkerAsync(mapId, title: $"{token} A");
        var c = await user.CreateMarkerAsync(mapId, title: $"{token} c");
        await voter.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = c.Id, VoteValue = 1 });

        string[] Titles(List<MarkerDto> list) => list.Select(m => m.Title[(token.Length + 1)..]).ToArray();

        Assert.Equal(["b", "A", "c"], Titles(await ListAsync(user, $"q={token}")));                 // Standard = oldest
        Assert.Equal(["b", "A", "c"], Titles(await ListAsync(user, $"q={token}&sort=oldest")));
        Assert.Equal(["c", "A", "b"], Titles(await ListAsync(user, $"q={token}&sort=newest")));
        Assert.Equal(["A", "b", "c"], Titles(await ListAsync(user, $"q={token}&sort=title")));      // ohne Groß/Klein
        Assert.Equal("c", Titles(await ListAsync(user, $"q={token}&sort=score"))[0]);

        // Seiten bei gleicher Bewertung (b, A haben 0) bleiben stabil: keine Duplikate, keine Lücken
        var seen = new List<int>();
        foreach (var page in new[] { 1, 2, 3 })
            seen.AddRange((await ListAsync(user, $"q={token}&sort=score&pageSize=1&page={page}")).Select(m => m.Id));
        Assert.Equal(new[] { a.Id, b.Id, c.Id }.Order(), seen.Order());
        Assert.Equal(3, seen.Distinct().Count());
    }

    // ---------- Kategorien, Nutzer ----------

    [Fact]
    public async Task Only_admins_manage_categories_and_list_users()
    {
        var admin = await TestClient.AdminAsync(factory);
        var user = await TestClient.RegisterAsync(factory);
        Assert.Equal("Admin", admin.Auth.User!.Role);

        Assert.Equal(HttpStatusCode.Forbidden, (await user.Http.PostAsJsonAsync("/api/Category",
            new CategoryRequest { Name = "Nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.Http.GetAsync("/api/User")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.GetAsync("/api/User")).StatusCode);

        var name = "Dup" + Guid.NewGuid().ToString("N")[..6];
        Assert.Equal(HttpStatusCode.Created, (await admin.Http.PostAsJsonAsync("/api/Category", new CategoryRequest { Name = name })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync("/api/Category", new CategoryRequest { Name = name })).StatusCode);
    }

    [Fact]
    public async Task Users_see_only_their_own_profile_and_public_view_hides_email()
    {
        var a = await TestClient.RegisterAsync(factory);
        var b = await TestClient.RegisterAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await a.Http.GetAsync($"/api/User/{a.UserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.Http.GetAsync($"/api/User/{b.UserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.Http.PutAsJsonAsync($"/api/User/{b.UserId}",
            new UpdateUserRequest { Username = "uebernommen" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.Http.DeleteAsync($"/api/User/{b.UserId}")).StatusCode);

        var publicView = await a.Http.GetAsync($"/api/User/{b.UserId}/public");
        var json = await publicView.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, publicView.StatusCode);
        Assert.Contains(b.Username, json);
        Assert.DoesNotContain("@", json);
    }

    [Fact]
    public async Task Update_user_enforces_unique_username()
    {
        var a = await TestClient.RegisterAsync(factory);
        var b = await TestClient.RegisterAsync(factory);
        var clash = await a.Http.PutAsJsonAsync($"/api/User/{a.UserId}", new UpdateUserRequest { Username = b.Username });
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
    }

    [Fact]
    public async Task Deleting_a_user_removes_their_data()
    {
        var user = await TestClient.RegisterAsync(factory);
        var voter = await TestClient.RegisterAsync(factory);
        var marker = await user.CreateMarkerAsync(await user.DefaultMapIdAsync());
        await voter.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = marker.Id, VoteValue = 1 });

        Assert.Equal(HttpStatusCode.NoContent, (await user.Http.DeleteAsync($"/api/User/{user.UserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await voter.Http.GetAsync($"/api/Marker/{marker.Id}")).StatusCode);
        var login = await TestClient.Anonymous(factory).Http.PostAsJsonAsync("/api/Auth/login",
            new LoginRequest { Username = user.Username, Password = "passwort123" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    // ---------- Votes & Verifizierung ----------

    [Fact]
    public async Task Votes_are_unique_per_user_and_verify_the_marker_at_threshold()
    {
        var owner = await TestClient.RegisterAsync(factory);
        var v1 = await TestClient.RegisterAsync(factory);
        var v2 = await TestClient.RegisterAsync(factory);
        var marker = await owner.CreateMarkerAsync(await owner.DefaultMapIdAsync());

        // Eigene Marker bewerten ist verboten
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.PostAsJsonAsync("/api/Vote",
            new VoteRequest { MarkerId = marker.Id, VoteValue = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await v1.Http.PostAsJsonAsync("/api/Vote",
            new VoteRequest { MarkerId = marker.Id, VoteValue = 0 })).StatusCode);

        // Zweimal abstimmen zählt nur einmal
        await v1.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = marker.Id, VoteValue = 1 });
        var again = await v1.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = marker.Id, VoteValue = 1 });
        var result = (await again.Content.ReadFromJsonAsync<VoteResultDto>())!;
        Assert.Equal(1, result.Score);
        Assert.Equal("pending", result.MarkerStatus);

        // Zweite Stimme erreicht die Schwelle (im Test 2) -> verified
        var second = (await (await v2.Http.PostAsJsonAsync("/api/Vote",
            new VoteRequest { MarkerId = marker.Id, VoteValue = 1 })).Content.ReadFromJsonAsync<VoteResultDto>())!;
        Assert.Equal(2, second.Score);
        Assert.Equal("verified", second.MarkerStatus);
        var current = await owner.Http.GetFromJsonAsync<MarkerDto>($"/api/Marker/{marker.Id}");
        Assert.Equal("verified", current!.Status);
        Assert.NotNull(current.VerifiedAt);

        // Stimme zurückziehen -> wieder pending
        var withdrawn = await v2.Http.DeleteAsync($"/api/Vote/{second.Vote.Id}");
        var afterDelete = (await withdrawn.Content.ReadFromJsonAsync<VoteResultDto>())!;
        Assert.Equal("pending", afterDelete.MarkerStatus);
    }

    [Fact]
    public async Task Admin_decision_overrides_votes_and_users_cannot_set_status()
    {
        var admin = await TestClient.AdminAsync(factory);
        var owner = await TestClient.RegisterAsync(factory);
        var v1 = await TestClient.RegisterAsync(factory);
        var v2 = await TestClient.RegisterAsync(factory);
        var marker = await owner.CreateMarkerAsync(await owner.DefaultMapIdAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.PutAsJsonAsync($"/api/Marker/{marker.Id}/status",
            new StatusRequest { Status = "verified" })).StatusCode);

        var rejected = await admin.Http.PutAsJsonAsync($"/api/Marker/{marker.Id}/status", new StatusRequest { Status = "rejected" });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal(admin.UserId, (await rejected.Content.ReadFromJsonAsync<MarkerDto>())!.VerifiedBy);

        // Zwei positive Stimmen ändern die Admin-Entscheidung nicht
        await v1.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = marker.Id, VoteValue = 1 });
        var result = (await (await v2.Http.PostAsJsonAsync("/api/Vote",
            new VoteRequest { MarkerId = marker.Id, VoteValue = 1 })).Content.ReadFromJsonAsync<VoteResultDto>())!;
        Assert.Equal("rejected", result.MarkerStatus);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync($"/api/Marker/{marker.Id}/status",
            new StatusRequest { Status = "bogus" })).StatusCode);
    }

    [Fact]
    public async Task Moving_a_marker_resets_verification()
    {
        var owner = await TestClient.RegisterAsync(factory);
        var v1 = await TestClient.RegisterAsync(factory);
        var v2 = await TestClient.RegisterAsync(factory);
        var marker = await owner.CreateMarkerAsync(await owner.DefaultMapIdAsync());
        await v1.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = marker.Id, VoteValue = 1 });
        await v2.Http.PostAsJsonAsync("/api/Vote", new VoteRequest { MarkerId = marker.Id, VoteValue = 1 });

        var moved = await owner.Http.PutAsJsonAsync($"/api/Marker/{marker.Id}",
            new MarkerRequest { Title = marker.Title, Lat = marker.Lat + 1, Lon = marker.Lon, MapId = marker.MapId });
        var dto = (await moved.Content.ReadFromJsonAsync<MarkerDto>())!;
        Assert.Equal("pending", dto.Status);
        Assert.Equal(0, dto.Score);
    }

    // ---------- Passwort ändern / überall abmelden ----------

    [Fact]
    public async Task Change_password_rotates_sessions_and_old_password_stops_working()
    {
        var user = await TestClient.RegisterAsync(factory);
        var anon = TestClient.Anonymous(factory);
        var oldRefresh = user.Auth.RefreshToken!;

        var wrong = await user.Http.PutAsJsonAsync("/api/Auth/password",
            new ChangePasswordRequest { CurrentPassword = "falsch-falsch", NewPassword = "neues-passwort1" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode); // bewusst kein 401: das Frontend würde abmelden

        var same = await user.Http.PutAsJsonAsync("/api/Auth/password",
            new ChangePasswordRequest { CurrentPassword = "passwort123", NewPassword = "passwort123" });
        Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);

        var ok = await user.Http.PutAsJsonAsync("/api/Auth/password",
            new ChangePasswordRequest { CurrentPassword = "passwort123", NewPassword = "neues-passwort1" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var fresh = (await ok.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(oldRefresh, fresh.RefreshToken);

        // altes Refresh-Token tot, neues funktioniert, Login nur noch mit neuem Passwort
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.PostAsJsonAsync("/api/Auth/refresh",
            new RefreshRequest { RefreshToken = oldRefresh })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.PostAsJsonAsync("/api/Auth/login",
            new LoginRequest { Username = user.Username, Password = "passwort123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.Http.PostAsJsonAsync("/api/Auth/login",
            new LoginRequest { Username = user.Username, Password = "neues-passwort1" })).StatusCode);
    }

    [Fact]
    public async Task Change_password_validates_and_is_closed_to_guests()
    {
        var user = await TestClient.RegisterAsync(factory);
        var tooShort = await user.Http.PutAsJsonAsync("/api/Auth/password",
            new ChangePasswordRequest { CurrentPassword = "passwort123", NewPassword = "kurz" });
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);

        var guest = await TestClient.GuestAsync(factory);
        var denied = await guest.Http.PutAsJsonAsync("/api/Auth/password",
            new ChangePasswordRequest { CurrentPassword = "passwort123", NewPassword = "neues-passwort1" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.Http.PostAsync("/api/Auth/logout-all", null)).StatusCode);
    }

    [Fact]
    public async Task Logout_all_revokes_every_session()
    {
        var first = await TestClient.RegisterAsync(factory);
        var anon = TestClient.Anonymous(factory);
        var second = (await (await anon.Http.PostAsJsonAsync("/api/Auth/login",
            new LoginRequest { Username = first.Username, Password = "passwort123" }))
            .Content.ReadFromJsonAsync<AuthResponse>())!;

        Assert.Equal(HttpStatusCode.NoContent, (await first.Http.PostAsync("/api/Auth/logout-all", null)).StatusCode);

        foreach (var token in new[] { first.Auth.RefreshToken!, second.RefreshToken! })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.PostAsJsonAsync("/api/Auth/refresh",
                new RefreshRequest { RefreshToken = token })).StatusCode);
    }

    // ---------- Fehlerformat ----------

    [Fact]
    public async Task Errors_use_problem_details_without_internal_info()
    {
        var user = await TestClient.RegisterAsync(factory);
        var response = await user.Http.GetAsync("/api/Marker/999999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":404", body);
        Assert.DoesNotContain("Npgsql", body);
    }
}
