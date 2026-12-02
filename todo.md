# PlexInk — follow-up TODO

Snapshot taken 2026-12-02 against `main` @ `3acc191`. This is the single list of what remains between the working
MVP and a real pilot / paid launch. It is written so that **you (the owner)** can do the manual items and **another
AI agent** can pick up the code items without extra context.

- **[YOU]**: needs a human (accounts, money, DNS, legal, decisions).
- **[AI]**: can be done by a coding agent in this repo.
- **[YOU+AI]**: a human provides an input (a decision, a secret, an account), then the agent implements.
- Each item has **Steps** and **Done when** (acceptance). Tick the box when the "Done when" is verified, not when the code is written.

---

## 0. Current state (read first)

**Built and verified**
- **Backend:** .NET 10 Minimal API, worker, EF Core with Postgres 17 and MinIO. 29 backend tests pass (unit + Testcontainers integration).
- **Frontend:** React 19 + Vite + Tailwind 4 SPA served by nginx. 14 tests, lint and build pass.
- **Artist pages:** public page `/{slug}`, booking `/{slug}/book`, intake `/{slug}/request` with the Front/Back placement oval.
- **Artist workspace:** triage (swipe, inbox, pipeline), quotes, deposits recorded offline, multi-session scheduling.
- **Client portal:** `/c/{token}`.
- **Calendar features:** trips and guest spots, blocked dates, iCal import, shareable slot links.
- **Other:** en/es, ten themes, custom CSS add-on (manually entitled).

**Running right now (dev, on this LAN host)**
- App: http://192.168.188.244:8180. Mailpit (catches all emails): http://192.168.188.244:8026.
- `.env` is in **Development** mode with `DEV_SIGN_IN=true`. Anyone on the LAN can sign in as any email.

**Not built (deliberately deferred)**
- Thumbnails, inbox search and bulk read, studios and grants, SaaS billing, online client payments.
- Playwright E2E, travel time between locations, terms/privacy pages.
- Data export and deletion, backups automation, monitoring and alerts.

### Rules for any AI agent working on this list
1. **Toolchain.** Run every shell with `export PATH=$HOME/.dotnet:$HOME/.local/node/bin:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1`. Run Docker as `sg docker -c "..."` if the user is not in the docker group.
2. **Do not touch Santa Llama** (`/opt/santa-llama`). Its containers, volumes and ports are off limits: 80, 443, 5432, 8080, 9000/9001, 1025/8025, 8090; pihole uses 53/8053. The only allowed change there is the Caddy site block in §4, and only after the owner approves it.
3. **Build quirks.** `TreatWarningsAsErrors` is on. Stay on 10.0.x NuGet packages.
4. **Tests.**
   - Backend: `cd backend && sg docker -c "dotnet test"`.
   - Frontend: `cd frontend && npm run lint && npm test && npm run build`.
   - End-to-end smoke: `python3 smoke.py http://<host>:8180`. The script isn't in the repo yet; it's at `~/.copilot/session-state/b13a4d8d-80c3-4dab-a507-b0e38cd7d484/files/smoke.py`. Copy it into `scripts/` and commit it.
5. **API contract.** Routes live under `/api` and errors are Problem JSON with a `code` field. Mutations need the header `X-Requested-With: PlexInk`, and the `Origin` must be in `ALLOWED_ORIGINS`.
6. **Schema changes.** Add a migration with `dotnet ef migrations add <Name> -p src/PlexInk.Core -s src/PlexInk.Api -o Persistence/Migrations`. Never edit `InitialCreate`; its end holds the appointment exclusion constraint.
7. **Commits and secrets.** Never commit `.env` or secrets. End commits with `Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>`. Push with `git push origin main`, using the SSH alias `plexink-github`.

---

## 1. Immediate housekeeping (today)

- [ ] **1.1 [YOU] Remove the temporary passwordless sudo** granted for the build.
  - Steps: `sudo rm /etc/sudoers.d/99-copilot-agent && sudo -k`.
  - Done when: `sudo -n true` asks for a password or fails.
- [ ] **1.2 [YOU] Decide whether LAN dev sign-in stays on.** It's handy for demos, but anyone on the Wi-Fi can impersonate any artist.
  - Steps: set `DEV_SIGN_IN=false` in `/opt/PlexInk/.env`, then run `docker compose up -d`.
  - Done when: `/signin` no longer shows "Dev sign-in". Sign-in then works only through the emailed link or code, read in Mailpit.
- [ ] **1.3 [YOU] Back up `.env` somewhere safe** (password manager or offline). It holds the only copy of `AUTH_TOKEN_SIGNING_KEY`, `POSTGRES_PASSWORD` and `STORAGE_SECRET_KEY`.

---

## 2. Business decisions (blockers for public launch)

None of these need code to decide. Each one unblocks a later section, noted in brackets.

- [ ] **2.1 [YOU] Product name and domain.** Unblocks §3, §4 and §5. See §3.
- [ ] **2.2 [YOU] Legal entity and country of operation**, US or MX (LLC, S. de R.L., or a personal pilot). Unblocks §6 and §9.
- [ ] **2.3 [YOU] Base subscription price** and whether there's a free pilot period. The custom CSS add-on is USD 3/month per the founder notes. Unblocks §9.
- [ ] **2.4 [YOU] Pilot policies.** Before real data arrives, write one short paragraph for each:
  - Photo retention: how long reference images are kept after a project closes or is declined.
  - Client consent text for the intake form (photos, contact info, emails).
  - Who reconciles offline deposits and how disputes are handled (the platform never holds money).
  - Refund and rescheduling expectations when dates can't be agreed.
  - Whether clients must approve session dates. The pilot assumes dates are agreed by message.
- [ ] **2.5 [YOU] Recruit 3 design-partner artists** (handoff WP01/WP14): at least one in the US and one in MX, using real workflows.
  - Done when: three artists have agreed to a 4–6 week pilot.

---

## 3. Domain (buy and point it)

On 2026-12-02 the RDAP lookups for `plexink.com`, `plexink.app`, `plexink.io` and `getplexink.com` returned 404, which suggests they're unregistered. **Confirm at a registrar before relying on this.** `plexink.mx` couldn't be checked through RDAP.

- [ ] **3.1 [YOU] Choose and buy the domain(s).**
  - Primary: `plexink.com`. The code already reserves slugs such as `www`, `app` and `api`, and uses `https://plexink.app/problems/...` as the error type URI, which is cosmetic.
  - Optional for Mexico: `plexink.mx` or `plexink.com.mx` (through a registrar that sells .mx, e.g. Akky, GoDaddy or Namecheap).
  - Use a registrar with good DNS and DNSSEC, such as Cloudflare Registrar, Porkbun or Namecheap.
  - Turn on auto-renew, registrar lock and WHOIS privacy.
  - Done when: the domain shows in your registrar account with auto-renew on.
- [ ] **3.2 [YOU] Find the public IP of this server and confirm ports 80/443 already reach it.** Santa Llama's Caddy already serves `llamasanta.com` from this host, so router port forwarding is probably in place.
  - Steps: run `curl -4 ifconfig.me` and compare with the A record of `llamasanta.com` (`dig +short llamasanta.com`).
  - If your ISP gives a dynamic IP, use the registrar's DDNS or a small updater (e.g. `ddclient`, or Cloudflare's API) to keep it current.
  - Alternative: Cloudflare Tunnel, which needs no port forwarding but changes the setup in §4.
- [ ] **3.3 [YOU] Create the DNS records** for the website (email records come in §5):
  | Type | Name | Value | Notes |
  |---|---|---|---|
  | A | `@` | your public IPv4 | |
  | AAAA | `@` | your public IPv6 | only if the host is reachable over IPv6 |
  | CNAME | `www` | `plexink.com` | Caddy redirects www to the apex |
  | CAA | `@` | `0 issue "letsencrypt.org"` | optional hardening |
  - Done when: `dig +short plexink.com` returns your IP from outside your network (e.g. on mobile data).

---

## 4. Production deployment on this host (HTTPS)

**Design.** Santa Llama's Caddy container (`santa-llama-caddy-1`) owns ports 80/443, so PlexInk can't run its own Caddy here. Instead, add a second site block to Santa Llama's Caddy and connect that container to PlexInk's `plexink_edge` Docker network. Caddy then proxies to `frontend:8080`, which is PlexInk's nginx, and nginx proxies `/api` to the API.

- [ ] **4.1 [AI] Fix forwarded-header handling for two proxy hops.** **Must be done before going public.**
  - **Problem:** the path will be Caddy → nginx → API, but `backend/src/PlexInk.Api/Program.cs` sets `ForwardLimit = 1`. The API would therefore take Caddy's container IP as every client's IP. All users would then share one rate-limit partition. In addition, `frontend/nginx.conf` overwrites `X-Forwarded-Proto` with `$scheme` (`http`), so the API would think every request is plain HTTP.
  - **Steps:**
    1. In `frontend/nginx.conf`, trust Caddy as the upstream: `set_real_ip_from 172.16.0.0/12; real_ip_header X-Forwarded-For; real_ip_recursive on;`.
    2. Also in `frontend/nginx.conf`, forward the original scheme. Use a `map $http_x_forwarded_proto $fwd_proto { default $http_x_forwarded_proto; "" $scheme; }` and `proxy_set_header X-Forwarded-Proto $fwd_proto;`.
    3. Alternatively, raise `ForwardLimit` to 2 and limit `KnownIPNetworks` to the Docker private range. Pick one approach and document it in the README.
    4. Add an integration test, or extend the smoke test, so two different `X-Forwarded-For` client IPs get separate rate-limit partitions behind two hops.
  - **Done when:** behind Caddy, API logs show the real client IP, and `Request.IsHttps` is true.
- [ ] **4.2 [AI] Add `docker-compose.prod.yml`** for PlexInk, modelled on `/opt/santa-llama/docker-compose.prod.yml`:
  - `frontend`: no host port (Caddy reaches it over `plexink_edge`). Or keep `127.0.0.1:8180` for local debugging only.
  - `postgres` and `minio`: `ports: !reset []`.
  - `mailpit`: `profiles: ["dev-only"]`.
  - `restart: unless-stopped` on all services. Make sure the `edge` network has the stable name `plexink_edge`.
  - Document the command in the README: `docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build`.
  - Done when: `docker compose ... config` validates, and `ss -tlnp` shows no PlexInk ports except the optional 127.0.0.1 debug port.
- [ ] **4.3 [YOU] Create the production `.env`.** Do this on the server only; never commit it.
  ```
  ASPNETCORE_ENVIRONMENT=Production
  PUBLIC_FRONTEND_URL=https://plexink.com
  ALLOWED_ORIGINS=https://plexink.com
  DEV_SIGN_IN=false
  SECURE_COOKIES=true
  MIGRATE_ON_STARTUP=true            # or false and run `docker compose run --rm api migrate` on deploy
  EMAIL_PROVIDER=smtp
  EMAIL_FROM="PlexInk <no-reply@mail.plexink.com>"   # must match the domain verified in §5
  CONTAINER_SMTP_HOST=<provider smtp host>           # containers read CONTAINER_SMTP_*, not SMTP_*
  CONTAINER_SMTP_PORT=587
  SMTP_USERNAME=<from provider>
  SMTP_PASSWORD=<from provider>
  SMTP_SECURITY=starttls
  WEB_BIND=127.0.0.1
  MAILPIT_BIND=127.0.0.1
  ```
  - Keep the existing generated secrets. If the dev database has only test data, consider rotating `AUTH_TOKEN_SIGNING_KEY`; that signs everyone out.
- [ ] **4.4 [YOU, AI can draft] Add the PlexInk site to Santa Llama's Caddy.** This touches the other project, so the owner applies it and verifies Santa Llama still works.
  1. Connect the Caddy container to PlexInk's network. Persist it in `/opt/santa-llama/docker-compose.prod.yml`: under `caddy:` add `networks: [edge, plexink_edge]`, and declare `plexink_edge: { external: true }` under top-level `networks`.
  2. Append a site block to `/opt/santa-llama/infrastructure/caddy/Caddyfile`:
     ```
     www.plexink.com {
         redir https://plexink.com{uri} permanent
     }

     plexink.com {
         encode zstd gzip
         request_body {
             max_size 50MB   # intake uploads: up to 5 images x 8 MB
         }
         # Use the container name: Santa Llama also has a service called `frontend`, so `frontend` is ambiguous.
         reverse_proxy plexink-frontend-1:8080
     }
     ```
  3. Reload Caddy: `docker exec santa-llama-caddy-1 caddy reload --config /etc/caddy/Caddyfile`. Check the actual path in Santa Llama's compose file.
  - Done when:
    - `https://plexink.com` loads with a valid Let's Encrypt certificate, and `https://plexink.com/api/public/artists/nope` returns Problem JSON 404.
    - `https://llamasanta.com` still works.
- [ ] **4.5 [AI] Security headers check for production.** nginx already sets CSP and related headers. Verify them on the public URL with `curl -sI https://plexink.com`. Add HSTS only once HTTPS is confirmed working: `Strict-Transport-Security "max-age=31536000"`.
- [ ] **4.6 [YOU] Production smoke test.**
  - Sign up with a real email, set the profile and slug, add a service, then open `https://plexink.com/<slug>` on a phone using mobile data.
  - Book, request, triage, quote, record a deposit and schedule.
  - Done when: the full flow works and every email arrives in a real inbox, not spam (see §5).

---

## 5. Email delivery and verification

**How sign-in works today:** artists sign in with a magic link or a 6-digit code sent by email. That **is** the email verification: an account exists only after its owner proves control of the inbox. Clients never create accounts; they receive a private portal link `/c/{token}` by email. So **deliverability is critical**: if emails land in spam, nobody can sign in. Only SMTP is supported (`EMAIL_PROVIDER=smtp|log`).

- [ ] **5.1 [YOU] Pick a transactional email provider** with SMTP, a free or low-cost tier and good deliverability:
  - Postmark (best deliverability for transactional email).
  - Amazon SES (cheapest; starts in sandbox mode until you request production access).
  - Resend, Brevo or Mailgun.
  - Avoid Gmail/Outlook SMTP: rate limits and poor reputation for this kind of email.
- [ ] **5.2 [YOU] Verify the sending domain at the provider.** Use a subdomain such as `mail.plexink.com` so a reputation problem can't affect the apex domain.
  - Add the DNS records the provider gives you:
    | Type | Name | Purpose |
    |---|---|---|
    | TXT | `mail` (or `@`) | **SPF**: `v=spf1 include:<provider> ~all` (one SPF record per name only) |
    | TXT/CNAME | `<selector>._domainkey.mail` | **DKIM**: provider-generated key |
    | CNAME | `bounces.mail` (provider-specific) | **Return-Path / bounce domain**, for SPF alignment |
    | TXT | `_dmarc` | **DMARC**: start with `v=DMARC1; p=none; rua=mailto:dmarc@plexink.com`; move to `p=quarantine` after 2–4 clean weeks |
  - Done when: the provider dashboard shows the domain as verified (green) for SPF, DKIM and Return-Path.
- [ ] **5.3 [YOU] Create the SMTP credentials and put them in the production `.env`** (`CONTAINER_SMTP_*`, `SMTP_USERNAME`/`PASSWORD`, `SMTP_SECURITY`, `EMAIL_FROM`), as in §4.3. Then run `docker compose up -d api worker`.
- [ ] **5.4 [YOU] Set up mailboxes people can reply to.** `no-reply@` is fine as the sender, but create `support@plexink.com` (and `dmarc@`) using forwarding from the registrar, Cloudflare Email Routing, Zoho or Google Workspace.
- [ ] **5.5 [AI] Add a Reply-To and an operator test command.**
  - Add an optional `EMAIL_REPLY_TO` setting in `Settings.cs`. When it's set, emails carry `Reply-To: support@...`.
  - Add a CLI command `docker compose run --rm api send-test-email <to>` that sends one en and one es template. It goes through the same queue and worker path, so the real pipeline is tested.
  - Done when: unit-tested settings validation, and the command delivers to Mailpit in dev.
- [ ] **5.6 [YOU] Deliverability test.**
  - Send a sign-in email to the address given by https://www.mail-tester.com and aim for 9/10 or better.
  - Also test Gmail, Outlook/Hotmail, iCloud and a Mexican provider such as Telmex/Prodigy, if available, in both English and Spanish.
  - Done when: every test address gets the email in its inbox.
- [ ] **5.7 [AI] Email resilience review.** Check that the worker retries failed sends with backoff, that permanently failing jobs are logged and visible, and that magic-link sign-in requests stay rate-limited per email and per IP. This depends on §4.1 for the real IP. Add tests for anything missing.

---

## 6. Legal pages and consent (before real client data)

- [ ] **6.1 [YOU] Get or draft the legal texts**, in English and Spanish, using the decisions in §2.2 and §2.4:
  - Terms of Service.
  - Privacy Policy. US state laws apply; for Mexico, the LFPDPPP, which requires an *Aviso de Privacidad*.
  - Intake consent text.
  - Have a lawyer review them before paid launch.
- [ ] **6.2 [AI] Add `/terms` and `/privacy` pages** (the slugs are already reserved) with en/es content from Markdown files.
  - Link them from the landing page footer, the sign-in page, the public artist page and the intake form.
  - Add a required consent checkbox to the intake form, stored with the request (needs a migration and a test).
  - Done when: the links appear on every public page, and an intake can't be submitted without consent.
- [ ] **6.3 [AI] Data export and deletion** (handoff WP17):
  - Artist "Download my data" (ZIP of JSON plus images).
  - Artist "Delete account", with a grace period and a worker purge.
  - Operator CLI `delete-client-data <email>` for client requests.
  - Done when: integration tests cover export completeness and that deletion removes database rows and storage objects.
- [ ] **6.4 [AI] Photo retention job.** The worker purges reference images N days after a request is declined or a project is closed. N is configurable (`REFERENCE_IMAGE_RETENTION_DAYS`) and set from decision §2.4.

---

## 7. Operations

- [ ] **7.1 [AI] Backups.**
  - Add `scripts/backup.sh`:
    - `pg_dump` through `docker compose exec postgres`.
    - A MinIO mirror of both buckets, or a tar of the `minio-data` volume.
    - Write both to `/opt/PlexInk/backups/<date>/`, keeping 14 daily and 8 weekly.
  - Add `scripts/restore.sh`. Document a cron entry such as `0 3 * * *`.
  - Done when: a restore rehearsal into a fresh compose project (different project name and ports) brings back a working artist page.
- [ ] **7.2 [YOU] Off-site copy of backups.** Use a cloud bucket (Backblaze B2, S3) or another machine (rclone/restic). Run a restore test once a month.
- [ ] **7.3 [AI] Monitoring.**
  - Add an external uptime check on `https://plexink.com/health/ready`, e.g. UptimeRobot or Healthchecks.io (the account setup is [YOU]).
  - Ship logs to the existing Dozzle (`santa-llama-logs`), or document `docker compose logs -f api worker`.
  - Add an alert when the job queue has items that failed more than N times.
- [ ] **7.4 [AI] Deploy script.** Add `scripts/deploy.sh`: `git pull`, build, `migrate`, `up -d`, health check, and print the version. Document a rollback to the previous image tag.
- [ ] **7.5 [YOU] Server hygiene.** Turn on unattended-upgrades. Make sure SSH uses keys only. Disk space alerts are optional: Docker images and backups grow.

---

## 8. Product gaps (deferred MVP features)

Order is a suggestion; confirm with pilot feedback (§2.5). Each one is [AI] unless noted.

- [ ] **8.1 Thumbnails** (handoff WP03).
  - On portfolio and reference upload, generate 480px and 1200px WebP variants with ImageSharp in the worker.
  - Serve them from the public endpoint with `?w=`. Backfill existing images with a CLI command.
  - Done when: the public page loads thumbnails, under ~150 KB per image.
- [ ] **8.2 Inbox search, unread filter and bulk mark-as-read** (handoff WP09).
  - Add server-side search on client name, email and description (Postgres `ILIKE` or a trigram index).
  - Add a bulk endpoint protected by idempotency.
  - Done when: Vitest covers the view state, and an integration test covers artist isolation in search.
- [ ] **8.3 Travel time between locations** (handoff WP05).
  - Add a per-artist setting for minutes needed between different locations.
  - The slot engine adds it as a buffer when adjacent appointments are at different locations.
  - Done when: unit tests in `SlotEngineTests` pass.
- [ ] **8.4 Playwright E2E on mobile viewports** (handoff §8).
  - Cover: public page → intake with placement oval → triage → quote → deposit → schedule → client portal.
  - Run it in CI against the compose stack.
  - Done when: it's green in CI.
- [ ] **8.5 [YOU+AI] Custom CSS self-service.** Today an operator enables it with `entitle-css <slug> on`. After §9, connect it to billing instead.
- [ ] **8.6 [YOU+AI] Client date approval.** Only if pilot artists ask for it (§2.4). It needs a "pending date" state on sessions.

---

## 9. Monetization (after the pilot proves value)

- [ ] **9.1 [YOU] Payment processor account for SaaS billing**, e.g. Stripe (US; MX is supported) or Mercado Pago (MX). This depends on §2.2 (legal entity) and §2.3 (price).
- [ ] **9.2 [AI] SaaS billing** (handoff WP15):
  - Checkout and customer portal, plus the CSS add-on at USD 3/month.
  - Verified, deduplicated webhooks.
  - A grace period, then a restricted state: read-only calendar, public page still visible, export allowed.
  - Done when: integration tests cover webhook replay, cancel then fallback to the base theme, and failed renewal then grace.
- [ ] **9.3 [YOU+AI] Online client deposits** (handoff WP16). This is the largest legal and financial step: who receives the money (artist versus platform), refunds and liability. Leave it out until a lawyer and the processor approve the flow per country. Until then, the existing external-link and offline deposit flow stays.

---

## 10. Later / only if needed

- Studios, guest-spot grants and studio beta (handoff WP13, WP18).
- Google Calendar write-back (export `.ics` per artist).
- SMS or WhatsApp reminders.
- Admin UI. Today ops is the CLI: `migrate`, `entitle-css`.
- Native apps, marketplace, AI features: out of scope per the spec.

---

## Suggested order

1. **This week:** §1, §2.1, §3.1–3.3, §5.1–5.2. DNS and email verification can take hours to days to propagate, so start them early.
2. **Next:** §4.1–4.2 (AI) in parallel with §6.1 (you). Then §4.3–4.6, §5.3–5.6, §6.2, and §7.1–7.4.
3. **Start the pilot** with 3 artists (§2.5). Collect feedback, then do §8.
4. **Paid launch:** §9.
