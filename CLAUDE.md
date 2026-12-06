# netzwerk-backend

REST-API der Netzwerk-App (interaktive Karte mit Markern, Kategorien, Bewertungen). Frontend: Repo `netzwerk-frontend`
(lokal `../netzwerk-frontend`). GitHub: `mohamad-almortada/netzwerk-net` (Hauptrepo-Account, nicht MoPlayground),
Default-Branch `master`. Das alte PHP-Backend steckt im privaten Repo `Netzwerk` (nur noch Historie).

## Stack
.NET 10 (LTS), ASP.NET Core Controller, EF Core 10 + Npgsql (PostgreSQL 16), JWT (HS256, `Microsoft.IdentityModel.JsonWebTokens`),
BCrypt.Net-Next, Swashbuckle (Swagger nur in Development), xUnit + `WebApplicationFactory` für Integrationstests.
Kein AutoMapper (ab v15 kommerziell, 13.x verwundbar) – Mapping ist explizit in `Mappers/Mapping.cs`.

## Befehle
| Befehl | Zweck |
|---|---|
| `dotnet run --launch-profile http` | API auf **http://localhost:5094** (Swagger unter `/swagger`) |
| `dotnet test tests/Netzwerk.Tests` | 28 Integrationstests (brauchen Postgres, siehe unten) |
| `dotnet ef migrations add <Name>` | neue Migration (Tool: `dotnet-ef` **10.0.x**, nicht 11!) |
| `dotnet ef database update` | Migrationen anwenden (in Development läuft das beim Start automatisch) |
| `docker compose up --build` | Postgres + API + Frontend (siehe `docker-compose.yml`, `.env.example`) |
| `dotnet build -c Release -warnaserror` | muss ohne Warnungen laufen |
| `dotnet list package --vulnerable --include-transitive` | muss leer sein |

## Lokale Entwicklung einrichten
1. Postgres: `docker run -d --name netzwerk-pg -e POSTGRES_PASSWORD=dev -e POSTGRES_DB=netzwerk -p 5432:5432 postgres:16-alpine`
2. Secrets (landen **nicht** im Repo): `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=netzwerk;Username=postgres;Password=dev"`,
   `Jwt:Key` (mind. 32 Zeichen, z. B. `openssl rand -base64 48`), `Jwt:Issuer`, `Jwt:Audience`.
3. `ASPNETCORE_ENVIRONMENT=Development dotnet run --launch-profile http` – `appsettings.Development.json` (git-ignoriert) schaltet
   Migration beim Start und Dev-Seed ein. Seed legt an: Kategorien, **dev / dev12345 (Admin)**, **alice / alice12345 (User, hat private Karte)**, Beispiel-Marker.
4. Tests: zweite DB `netzwerk_test` auf demselben Server (`docker exec netzwerk-pg psql -U postgres -c "create database netzwerk_test"`);
   Verbindung überschreibbar mit `TEST_DB_CONNECTION`. Die Testdatenbank wird bei jedem Lauf gelöscht und neu migriert.

## Zusammenspiel mit dem Frontend (`netzwerk-frontend`, lokal `../netzwerk-frontend`)
Beide Repos werden **zusammen** betrachtet; dieser Vertrag muss auf beiden Seiten stimmen:
- **Ports/CORS:** API `http://localhost:5094`, Frontend `http://localhost:3000` (fest in `vite.config.js`). Anderer Origin -> hier `Cors:AllowedOrigins`.
- **Frontend-Adresse der API:** `VITE_API_URL` (wird beim Frontend-Build eingebacken, Standard `http://localhost:5094/api`).
- **Token-Ablauf:** Das Frontend (`authService.js`/`httpService.js`) tauscht bei 401 einmal das Refresh-Token und wiederholt die Anfrage; schlägt das fehl, meldet es ab. Darum liefert das Backend **401 nur für „nicht angemeldet/abgelaufen“**, fachliche Fehler (z. B. falsches aktuelles Passwort) als 400/403/409.
- **Antwortformat:** Fehler als ProblemDetails (`errorMessage()` im Frontend liest `errors` bzw. `title` (dort steht die Fehlermeldung)); `GET /api/Marker` liefert die Gesamtzahl in `X-Total-Count` (CORS-exposed).
- **Änderung an DTOs, Auth, Rollen oder Routen:** im selben Zug Frontend anpassen (Branch-Namen gleich wählen, PRs gegenseitig verlinken, beide mergen) und deren `CLAUDE.md` mitpflegen.
- Gemeinsames Setup mit Docker: `docker compose up --build` in diesem Repo (baut auch `../netzwerk-frontend`).

## Struktur
- `Program.cs` – DI, Auth, Rate Limiting, CORS, Pipeline, Start-Aufgaben (Migration, Admin-Promotion, Dev-Seed); endet mit `public partial class Program` (für Tests)
- `Controllers/` – dünn; Routen `api/<Name>`; `Auth`, `User`, `Map`, `Marker`, `Category`, `Vote`; außerdem `GET /health`
- `Services/` + `Interfaces/Services.cs` – Fachlogik und alle Berechtigungsprüfungen; `DevDataSeeder`, `JwtTokenService`
- `Infrastructure/` – `ICurrentUser` (liest `uid`/`role` aus dem Token), `AppException`-Familie, `GlobalExceptionHandler` (ProblemDetails)
- `DTOs/` – getrennt in Antwort-DTOs (`MarkerDto`) und Request-DTOs (`MarkerRequest`); Validierung per DataAnnotations
- `Model/` + `Data/ApiContext.cs` + `Migrations/` – EF-Modell und Schema
- `tests/Netzwerk.Tests/` – Integrationstests; `Compile Remove="tests/**"` in `Netzwerk.csproj` hält sie aus dem Hauptprojekt

## Auth- und Rechtemodell (Kern – hier nichts „nebenbei“ ändern)
- Token-Claims einheitlich: `sub`, `uid` (nur echte Nutzer), `name`, `role`, `jti`. `MapInboundClaims=false`, `RoleClaimType="role"`.
- Rollen: **Guest** (read-only, Token 1 h über `POST /api/Auth/guest`), **User**, **Admin**. Schreibende Endpunkte: `[Authorize(Roles = Roles.Writers)]`.
- Access-Token `Jwt:ExpiresHours` (1 h), dazu **Refresh-Token** (`Jwt:RefreshDays`, 30 Tage): zufällig, nur SHA-256-Hash in der DB, **Rotation** bei jedem
  `POST /api/Auth/refresh`; Wiederverwendung eines alten Tokens widerruft alle Sitzungen des Nutzers.
- Besitzer kommt **immer aus dem Token**, nie aus dem Request. `Status`, `VerifiedBy`, `VerifiedAt` setzt nur der Server.
- Sichtbarkeit: Karte sichtbar, wenn `IsPublic` oder eigene (Admin: alle). Marker sind sichtbar, wenn ihre Karte es ist. Unsichtbar -> **404** (nicht 403).
- Marker anlegen nur auf **eigenen** Karten; jeder Nutzer bekommt bei der Registrierung die öffentliche Karte „Meine Karte“.
- Ändern/Löschen: Besitzer oder Admin (`ICurrentUser.CanModify`). Kategorien pflegen: nur Admin. `GET /api/User` (Liste mit E-Mail): nur Admin.
  Andere sehen Nutzer nur über `GET /api/User/{id}/public` (Id + Benutzername).
- Votes: eine Stimme je Nutzer und Marker (Unique-Index), +1/−1, nicht auf eigene Marker. Score ≥ `Verification:Threshold` (3) -> `verified`,
  ≤ −Threshold -> `rejected`, sonst `pending`. Setzt ein Admin den Status (`PUT /api/Marker/{id}/status`), ist `VerifiedBy` gesetzt und Votes ändern ihn nicht mehr.
  Wird ein Marker verschoben (Nicht-Admin), werden Status und Votes zurückgesetzt.
- Passwort ändern: `PUT /api/Auth/password` (aktuelles Passwort nötig, falsch -> **400**, nie 401, weil das Frontend 401 als abgelaufene Sitzung deutet). Danach sind alle Refresh-Tokens widerrufen, die Antwort enthält ein frisches Paar für das aktuelle Gerät; bereits ausgestellte Access-Tokens gelten bis zum Ablauf (1 h). `POST /api/Auth/logout-all` beendet alle Sitzungen.
- Benutzername und E-Mail werden **klein gespeichert** (Unique-Indizes); Login mit Benutzername oder E-Mail. Passwort 8–72 Zeichen (bcrypt-Limit).

## Konfiguration (appsettings.json, per Umgebungsvariable mit `__` überschreibbar)
`Jwt:*` (Pflicht, wird beim Start geprüft), `ConnectionStrings:DefaultConnection`, `Cors:AllowedOrigins` (Standard `http://localhost:3000`),
`RateLimiting:GlobalPermitLimit` (300/min/IP), `RateLimiting:AuthPermitLimit` + `AuthWindowMinutes` (5 je 5 min, nur Login/Registrierung/Gast),
`ForwardedHeaders:Enabled` (+ `KnownProxies`/`KnownNetworks`, siehe Fallstricke), `Registration:MaxUsers` (50, 0 = unbegrenzt), `Verification:Threshold`, `Database:MigrateOnStartup`, `Admin:Emails` (werden beim Start/Registrierung Admin), `Seed:DevData`.

## Fallstricke
- **Lat/Lon sind `double`** (früher Strings). Die Migration `SecurityAndFeatures` enthält handgeschriebenes SQL mit `USING "Lat"::double precision`,
  weil EF unter Postgres sonst scheitert. Bei Migrationen mit Typwechsel Text→Zahl immer das SQL prüfen (`dotnet ef migrations script`).
- Unter `dotnet ef` läuft Migration/Seeding in `Program.cs` bewusst nicht (`GetEntryAssembly().Name == "ef"`).
- `GET /api/Marker` ist paginiert (`pageSize` ≤ 500) und filterbar (`minLat/maxLat/minLon/maxLon`, `categoryId`, `status`, `mapId`, `mine`) sowie durchsuch- und sortierbar (`q`, `sort=oldest|newest|score|title`; ohne `sort` nach Id aufsteigend, Id ist immer letzter Sortierschlüssel, damit Seiten stabil bleiben); Gesamtzahl im Header `X-Total-Count` (CORS-exposed).
- Textsuche: `EF.Functions.ILike` **immer mit explizitem Escape-Zeichen** (`"\\"`). Die Variante ohne dritten Parameter ließ `\%` im Suchtext nicht als wörtliches `%` gelten (Test `Marker_search_treats_wildcards_as_literal_characters`). Whitespace-only-`q` wird von MVC zu `null` (= keine Suche).
- Tests setzen Konfiguration über Umgebungsvariablen (nicht `ConfigureAppConfiguration`), weil `Program.cs` sie schon beim Aufbau liest.
- Der Rate Limiter braucht `UseRouting` **vor** `UseRateLimiter`, sonst greifen `[EnableRateLimiting]`-Attribute nicht; CORS davor, damit 429 CORS-Header hat.
- Compose: `Jwt__*` und Connection-String kommen als Umgebungsvariablen (user-secrets erreichen keinen Container); die DB hat ein **eigenes Volume**,
  nicht die lokale Dev-Datenbank. `VITE_API_URL` wird beim Frontend-Build eingebacken.
- Hinter einem Reverse Proxy sieht der Rate Limiter nur die Proxy-IP: dann `ForwardedHeaders__Enabled=true` und die Proxy-Adresse(n) in `ForwardedHeaders__KnownProxies__0` bzw. `KnownNetworks__0` (CIDR) setzen. Ohne Eintrag wird nur Loopback vertraut; **nie** alle Quellen freigeben, sonst lässt sich die Client-IP (und damit das Limit) fälschen.
- Abgelaufene/widerrufene Refresh-Tokens werden beim Anmelden (je Nutzer) und beim Start (alle) gelöscht.

## Bewusst nicht gebaut / offen
„Passwort vergessen“ (kein Mailversand), E-Mail-Bestätigung, Admin-Oberfläche im Frontend, Melden/Sperren von Nutzern, Textsuche bei Markern,
Logging/Metriken-Anbindung, Sperrliste für Access-Tokens (stateless, 1 h Lebensdauer).

## Arbeitsweise
- Branch + PR gegen `master`; vor dem Commit `dotnet build -c Release -warnaserror` und `dotnet test`. **Kein GitHub Actions** (bewusste Entscheidung, auch im Frontend) – Prüfung läuft lokal; zusätzlich `dotnet list package --vulnerable --include-transitive`.
- `gh` braucht den Account `mohamad-almortada` (`GH_TOKEN=$(gh auth token --user mohamad-almortada)`).
- Keine Geheimnisse committen: `appsettings.Development.json`, `.env`, user-secrets bleiben lokal.
