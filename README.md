# PlexInk

Booking and agenda for independent tattoo artists (US and Mexico). Mobile-first, browser-first, bilingual (English/Spanish).

**What artists get**
- **Public page** `/{slug}` with 10 themes (+ optional custom CSS add-on), portfolio, services and upcoming guest spots.
- **Online booking** `/{slug}/book`: instant or approval-required (with a hold), buffers, notice and horizon, per-location time zones.
- **Shareable openings**: deep links `/{slug}/book?service=…&location=…&start=…` preselect a slot (great for spots freed by cancellations). If the slot is gone, clients see the other openings that day.
- **Travel**: guest-spot locations and dated trip hours that replace the weekly hours for those dates.
- **Blocked dates**: all-day or timed blocks; conflicts with existing bookings are flagged.
- **Google Calendar porting** without a Google app: import an `.ics` file or paste the calendar's *secret iCal address* (refreshed every 6 hours). Imported events block time.
- **Tattoo requests**: intake form with reference images (EXIF stripped), triage by swipe, inbox or pipeline (Save, Interested, Super Like, Decline with delayed notice and undo).
- **Projects**: quote revisions, deposits recorded and reconciled outside the platform (no online payments), multi-session scheduling (all-or-nothing or progressive), gated on an accepted quote and a satisfied deposit.
- **Client portal** `/c/{token}` (no account): status, messages, quote accept/reject, appointment cancel.
- Emails (en/es) for every step, plus reminders; magic link and 6-digit code sign-in.

## Stack

React 19 + Vite + Tailwind 4 + Radix (frontend) · .NET 10 Minimal API + background worker · EF Core + PostgreSQL 17 · MinIO (S3) · Docker Compose.

```
backend/   PlexInk.Core (domain, services, EF), PlexInk.Api, PlexInk.Worker, tests/PlexInk.Tests
frontend/  SPA served by nginx (proxies /api to the API container)
```

Double booking is prevented in the database: an exclusion constraint on `appointments` (`btree_gist`) rejects overlapping live appointments (including buffers) per artist.

## Run with Docker

```bash
cp .env.example .env    # fill AUTH_TOKEN_SIGNING_KEY, POSTGRES_PASSWORD (also in DATABASE_CONNECTION_STRING), STORAGE_SECRET_KEY
docker compose up -d --build
```

| Service | URL |
| --- | --- |
| App | http://localhost:8180 |
| Mailpit (dev email) | http://localhost:8026 |
| MinIO console | http://localhost:9101 |
| Postgres | localhost:5433 |

All ports are configurable in `.env` and chosen not to collide with other local stacks. The compose project is `plexink`, with its own networks and volumes.

### Access from other devices on the LAN

In `.env`, with `192.168.1.50` standing in for this host's LAN IP:

```bash
WEB_BIND=192.168.1.50                    # MAILPIT_BIND too, to read dev emails from another PC
PUBLIC_FRONTEND_URL=http://192.168.1.50:8180
ALLOWED_ORIGINS=http://192.168.1.50:8180,http://localhost:5174
```

Then `docker compose up -d` and open `http://192.168.1.50:8180` (also from this host; `localhost:8180` stops answering). Docker-published ports bypass ufw, so the bind address is what limits exposure: avoid `0.0.0.0`. If the LAN IP changes, update `.env`. With `DEV_SIGN_IN=true`, anyone who can reach the app can sign in as any email.

## Develop without rebuilding images

```bash
docker compose up -d postgres minio mailpit
set -a; . ./.env; set +a
dotnet run --project backend/src/PlexInk.Api      # http://localhost:5080 (applies migrations in Development)
dotnet run --project backend/src/PlexInk.Worker   # emails, delayed decline notices, reminders, hold expiry, iCal refresh
cd frontend && npm install && npm run dev         # http://localhost:5174 (proxies /api to :5080)
```

Set `DEV_SIGN_IN=true` (Development only) for one-click sign-in without email.

## Tests

```bash
cd backend && dotnet test        # unit + integration (Testcontainers Postgres; needs Docker)
cd frontend && npm run lint && npm test && npm run build
```

Integration tests cover booking races (exactly one winner), blocks and iCal imports, cancellation freeing slots, tenant/client isolation, idempotent Super Like, decline delay and undo, the deposit gate and atomic multi-session scheduling.

## Operations

```bash
docker compose run --rm api migrate                      # apply migrations (also on API startup when MIGRATE_ON_STARTUP=true)
docker compose run --rm api entitle-css <slug> on|off    # custom CSS add-on
```

**Production**: set `ASPNETCORE_ENVIRONMENT=Production`, `SECURE_COOKIES=true`, `MIGRATE_ON_STARTUP` as preferred, a real SMTP relay (`EMAIL_PROVIDER=smtp`), `PUBLIC_FRONTEND_URL`/`ALLOWED_ORIGINS` set to the public HTTPS origin, and `DEV_SIGN_IN=false`. Put a TLS reverse proxy (for example an existing Caddy: `reverse_proxy 127.0.0.1:8180`) in front of `WEB_PORT`. Back up the `postgres-data` and `minio-data` volumes.

## Scope notes (pilot)

Out of scope for the MVP: studios/multi-artist accounts, SaaS billing, online payments, admin UI, Google Calendar write-back. Session dates in multi-session projects are agreed with the client by message; the artist then schedules them.
