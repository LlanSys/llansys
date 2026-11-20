# ADR-0001: Hosting and deployment targets

- **Status:** Accepted
- **Date:** 2026-11-20

## Context

The LlanSys website is a .NET 10 Blazor Web App (static SSR public pages, Interactive Server admin pages that need
WebSockets) backed by PostgreSQL, shipped as a Docker image plus a separate EF Core migration-bundle image.

Owner priorities: low monthly cost, but easy to operate. An African region is not required. The site stores lead
contact details only, so EU hosting is acceptable if disclosed in the privacy notice and covered by the host's data
processing agreement (Kenya Data Protection Act 2019, cross-border transfer safeguards).

## Decision

**Production and staging run on one Hetzner Cloud VPS (EU) using Docker Compose**, with operations scripted so that
nobody needs to log in for routine work.

| Concern | Choice |
| --- | --- |
| Compute | Hetzner VPS (2–4 vCPU, 4–8 GB RAM), Docker Compose, project per environment (`cg-llansys-prod`, `cg-llansys-staging`) |
| TLS / reverse proxy | Caddy (automatic certificates, WebSocket proxying) |
| Database | PostgreSQL in Docker on the same server; switchable to a managed Postgres (e.g. Neon) by connection string only |
| Migrations | EF migration-bundle image, run as its own deploy step before the web container is replaced; never at app startup |
| Deploy | GitHub Actions: build images once (tag `sha-<commit>`), push to GHCR, deploy over SSH with a deploy key |
| Backups | Nightly encrypted `pg_dump` to off-server storage (Hetzner Storage Box or Backblaze B2), 30-day retention, scripted restore, monthly restore drill |
| Hardening | Unattended security updates, firewall (80/443 + SSH), SSH key-only, non-root containers |
| Monitoring | External uptime check on `/health/ready` with email alerts; size-capped container logs |
| DNS / edge | Cloudflare free plan (DNS, proxy, Turnstile CAPTCHA) |
| Email | Transactional provider selected by `Email:Provider` (Resend or Brevo free tier to start; SMTP supported) |

Estimated cost: roughly €7–12 per month including staging (verify current Hetzner pricing).

## Switchable targets

The deploy workflow takes a `target` input (falling back to a repository variable, with an on/off switch), following
the BaseTemplate pattern. All targets deploy the same pre-built images and run migrations as a separate step.

1. `docker-vps`: Hetzner first; also any Docker host (DigitalOcean droplet, HostAfrica VPS).
2. `render`: Render web service with managed or external Postgres.
3. `azure`: Azure Container Apps (later), then AWS if needed.

Application providers (database, email, CAPTCHA, media storage) are chosen by configuration
(`Section__Key` environment variables), so changing hosts never requires code changes.

## Alternatives considered

- **Render / Railway**: easiest, but roughly 2–3× the cost, doubled again for staging.
- **DigitalOcean droplet + managed Postgres**: good middle ground, about twice the cost.
- **Azure / AWS in an African region**: lowest latency, highest cost and complexity; not needed for the website.
- **SmarterASP / HostAfrica shared Windows hosting**: no PostgreSQL or Docker, uncertain WebSocket support.
- **Coolify / Dokploy on the VPS**: Render-like UI, but another system to maintain and 1–2 GB RAM overhead; GitHub
  Actions already gives push-to-deploy.

## Consequences

- We own server patching, mitigated by automation and documented runbooks.
- A single server is a single point of failure; acceptable for a marketing site, mitigated by snapshots, off-server
  backups and a tested restore. Revisit when product workloads (LlanHealth, LlanSacco) need stricter availability or
  data residency.
- The owner provides: Hetzner account and SSH key, the domain with nameservers on Cloudflare, email-provider and
  backup-storage accounts.
