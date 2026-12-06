# netzwerk-backend

REST-API für die Netzwerk-Karte: Nutzer legen Marker auf Karten an, ordnen Kategorien zu und bestätigen sich gegenseitig die Marker per Bewertung.
Frontend: [`netzwerk-frontend`](https://github.com/mohamad-almortada/netzwerk-frontend).

## Schnellstart mit Docker

```bash
cp .env.example .env        # DB_PASSWORD und JWT_KEY setzen:  openssl rand -base64 48
docker compose up --build   # erwartet ../netzwerk-frontend neben diesem Repo
```

Frontend: http://localhost:3000 · API: http://localhost:5094 · Health: http://localhost:5094/health.
Sind die Ports belegt, `API_PORT` / `WEB_PORT` in `.env` ändern. Wer Admin sein soll, trägt `ADMIN_EMAIL` ein und registriert sich damit.

## Lokal entwickeln

```bash
docker run -d --name netzwerk-pg -e POSTGRES_PASSWORD=dev -e POSTGRES_DB=netzwerk -p 5432:5432 postgres:16-alpine
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=netzwerk;Username=postgres;Password=dev"
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)"
dotnet user-secrets set "Jwt:Issuer" "netzwerk-dev"
dotnet user-secrets set "Jwt:Audience" "netzwerk-frontend"
echo '{"Database":{"MigrateOnStartup":true},"Seed":{"DevData":true},"RateLimiting":{"AuthPermitLimit":100}}' > appsettings.Development.json
ASPNETCORE_ENVIRONMENT=Development dotnet run --launch-profile http
```

Beim ersten Start werden die Migrationen angewendet und Testdaten angelegt: `dev` / `dev12345` (Admin), `alice` / `alice12345` (User, mit privater Karte).
Swagger: http://localhost:5094/swagger – „Authorize“, Token aus `POST /api/Auth/login`.

Tests (28 Integrationstests gegen eine echte Postgres-Datenbank `netzwerk_test`, wird bei jedem Lauf neu angelegt):

```bash
docker exec netzwerk-pg psql -U postgres -c "create database netzwerk_test"
dotnet test tests/Netzwerk.Tests
```

## API-Überblick

| Bereich | Endpunkte | Wer |
|---|---|---|
| Auth | `POST /api/Auth/register`, `login`, `guest`, `refresh`, `logout`; `GET /api/Auth/me`, `PUT /api/Auth/password`, `POST /api/Auth/logout-all` | offen (limitiert); `me`, `password`, `logout-all` ab User |
| Marker | `GET /api/Marker` (Filter + Paginierung), `GET {id}`, `POST`, `PUT {id}`, `DELETE {id}`, `PUT {id}/status` | lesen: alle Angemeldeten inkl. Gast; schreiben: Besitzer/Admin; Status: Admin |
| Karten | `GET /api/Map[?mine=true]`, `GET {id}`, `POST`, `PUT {id}`, `DELETE {id}` | lesen: öffentlich/eigene; schreiben: Besitzer/Admin |
| Kategorien | `GET /api/Category`, `POST`, `PUT {id}`, `DELETE {id}` | lesen: alle; pflegen: Admin |
| Stimmen | `GET /api/Vote` (meine), `POST` (abgeben/ändern), `DELETE {id}` | User/Admin |
| Nutzer | `GET /api/User` (Liste), `GET {id}`, `PUT {id}`, `DELETE {id}`, `GET {id}/public` | Liste: Admin; Rest: selbst oder Admin; `public`: alle |
| System | `GET /health` | offen |

`GET /api/Marker` Parameter: `minLat`, `maxLat`, `minLon`, `maxLon`, `categoryId`, `status` (`pending|verified|rejected`), `mapId`, `mine`, `q` (Textsuche in Titel/Beschreibung, 2–100 Zeichen, ohne Groß-/Kleinschreibung, `%` und `_` zählen wörtlich), `sort` (`oldest` = Standard nach Id, `newest`, `score` = beste zuerst, `title` = A–Z), `page`, `pageSize` (≤ 500).
Die Gesamtzahl steht im Header `X-Total-Count`. Fehler kommen als `application/problem+json` (RFC 7807).

### Anmelden

`POST /api/Auth/login` mit `{ "username": "<Benutzername oder E-Mail>", "password": "…" }` liefert `token` (Access, 1 h), `refreshToken` (30 Tage, einmal verwendbar),
`expiresAt` und `user`. Danach `Authorization: Bearer <token>`. Läuft das Token ab, tauscht `POST /api/Auth/refresh` mit `{ "refreshToken": "…" }` es gegen ein neues Paar.

### Hinter einem Reverse Proxy

Ohne Konfiguration sieht der Rate Limiter nur die Proxy-IP. Mit `ForwardedHeaders__Enabled=true` und `ForwardedHeaders__KnownProxies__0=<IP des Proxys>` (oder `KnownNetworks__0=10.0.0.0/8`) wird `X-Forwarded-For` ausgewertet – nur von diesen Proxys.

## Entscheidungen

| Thema | Entscheidung | Grund |
|---|---|---|
| AutoMapper | entfernt, explizite Projektionen | Fixes nur in v15+ (kommerzielle Lizenz); Projektionen laufen direkt in SQL |
| Besitz | Besitzer immer aus dem Token | Clients konnten vorher `userId`/`status`/`verifiedBy` frei setzen und fremde Daten ändern |
| Karten | Jeder Nutzer hat eine öffentliche Standardkarte; Marker nur auf eigenen Karten | Klick-zum-Anlegen braucht ein Ziel; private Karten (`IsPublic=false`) sind für andere unsichtbar |
| Verifizierung | Community-Votes (Schwelle 3), Admin kann überstimmen | `Status` war frei beschreibbar; so ist er serverseitig nachvollziehbar |
| Refresh-Tokens | rotierend, Hash in DB, Wiederverwendung widerruft alles | 1-h-Access-Token ohne Refresh hätte Nutzer stündlich ausgeloggt |
| Rate Limit | 300/min/IP allgemein, 5/5 min nur Login/Registrierung/Gast | globales 5/5 min machte die Karten-App unbenutzbar |
| Koordinaten | `double`, Pflichtbereich ±90/±180 | Strings ließen `"51,2"` ≠ `"51.2"` zu und verhinderten Bounding-Box-Abfragen |
| Fehlerformat | ProblemDetails, keine internen Texte | vorher wurden DB-Fehlermeldungen und `e.Message` an Clients gereicht |
| Namen | Benutzername/E-Mail klein gespeichert, Unique-Indizes | Eindeutigkeit gilt auch bei gleichzeitigen Registrierungen |
| Zielframework | net10.0 | net8.0 ist seit November 2026 ohne Support |

Pakete aus der Keycloak-Zeit (`OpenIdConnect`, `Identity.EntityFrameworkCore`, `Mvc 2.2.0`, `DotNetEnv`, `Newtonsoft.Json`) und leere IDE-Ordner wurden entfernt.

Es gibt bewusst kein GitHub Actions; Build und Tests laufen lokal (`dotnet build -c Release -warnaserror`, `dotnet test tests/Netzwerk.Tests`).
