# LlanSys website

.NET 10 Blazor Web App using the **single-project vertical-slice** profile (see *01 Single Project VSA Architecture* and the *Blazor Website Delivery Guide*).
Public pages are static SSR; product demos are Interactive Server islands.

## Run locally

Everything runs in the Docker compose group **cg-llansys** (containers `CG-llansys-*`): PostgreSQL, Mailpit and the web app.

```powershell
copy ops\docker\llansys.env.example ops\docker\llansys.env   # set the first admin's email and password
pwsh ops/docker/llansys.ps1 setup-hooks                      # once per clone
pwsh ops/docker/llansys.ps1 start
```

| What | Where |
| --- | --- |
| Website | http://localhost:5080 (admin at `/admin`) |
| Mail catcher (Mailpit) | http://localhost:8025 |
| PostgreSQL | `localhost:5433`, database/user `llansys` |

Other commands: `status` (containers and applied/pending migrations), `migrate`, `logs`, `stop`.

**Migrations** are never applied at app startup. `start`, `migrate` and the git hooks compare the migrations in the code with
`__EFMigrationsHistory` and run the EF migration bundle (the `migrate` service) only when some are pending; otherwise they skip.

**After a pull:** with hooks enabled, `git pull`, `git merge` and `git pull --rebase` run `llansys.ps1 update`. If the pull
changed app code or migrations, it applies pending migrations and rebuilds the web container; otherwise it does nothing.
It never fails the pull, and skips if Docker isn't running or the stack was never started on this PC.

**Working on the code:** keep the `db` container running and use `dotnet run --project src/LlanSys.Web --launch-profile http`
(http://localhost:5064, uses the same database). New migration: `dotnet ef migrations add <Name> -o Persistence/Migrations`
in `src/LlanSys.Web`, then `llansys.ps1 migrate`.

### Tests and quality checks

```powershell
dotnet test LlanSys.slnx                                            # unit + architecture + integration (needs Docker)
dotnet format LlanSys.slnx --verify-no-changes --severity warn      # formatting, as CI runs it
```

- `tests/LlanSys.Tests.Unit`: domain rules, validators, security helpers, and architecture rules
  (layer boundaries, feature-first folders, no WebAssembly/MediatR, migrations match the model).
- `tests/LlanSys.Tests.Integration`: the real app against a throwaway PostgreSQL container (Testcontainers):
  public pages and security headers, admin access by role and two-factor, trial requests, product edit conflicts.
- GitHub Actions (`.github/workflows/quality.yml`) runs on every push and pull request: dependency audit, format check,
  Release build with warnings as errors, both test suites, then builds the Docker images and smoke-tests them
  (migrations on an empty database, site healthy).

Security headers and the Content-Security-Policy are set in `SharedKernel/Security`. Third-party scripts or frames
(for example a CAPTCHA) are allowed through `SecurityHeaders:Extra*Sources` in configuration; set
`SecurityHeaders:CspReportOnly=true` to trial a policy change without blocking anything (violations are logged).
Every response carries an `X-Request-ID`; the same reference is shown on the error page and printed on each log line.

### Forms, email and spam protection

Public forms: `/contact`, `/book-demo`, `/support`, `/partners`, `/newsletter`, `/privacy-request` (plus `/trial/{product}`).
Each submission is saved as a lead with a reference (e.g. `LS-2611-7K3QD`) and worked in the admin **Inbox**.

**Email** is chosen by `Email:Provider` and never sent inside the request: the lead and its emails (staff alert +
acknowledgement) are saved in one transaction and a background worker sends them, retrying after 1, 5, 15, 60 and
360 minutes. Anything still failing appears in **Admin → Email delivery** with a Retry button.

| `Email:Provider` | Needs |
| --- | --- |
| `Smtp` | `Email:Smtp:Host`, `Port`, `Security` (`None`/`StartTls`/`SslOnConnect`), optional `Username`/`Password` |
| `Resend` / `SendGrid` / `Brevo` | `Email:<Provider>:ApiKey` |
| `NoOp` | nothing (drops mail; refused in Production) |

All providers also need `Email:FromAddress` and `Email:StaffNotificationAddress`. Locally, mail goes to Mailpit
(http://localhost:8025).

**CAPTCHA**: `Captcha:Provider` = `Turnstile` (with `Captcha:SiteKey` / `Captcha:SecretKey`) or `None` (refused in
Production). Development and Docker use Cloudflare's published always-pass test keys. The Content-Security-Policy
allows Cloudflare automatically when Turnstile is on.

**Other protections**: a hidden honeypot field, a signed "form shown at" stamp (rejects instant or very old posts),
repeat submissions within 2 minutes return the first reference, per-IP rate limits on form posts and sign-in
(`RateLimiting:*`), and only a salted hash of the sender's IP is stored (`Platform:IpHashPepper`, required in Production).

### Content, images and legal pages

Editors with `content.edit` manage **Admin → Company & About** (contact details, social links, story, mission,
values, team), **Testimonials**, **Case studies** and **Legal pages**; product screenshots and the pricing display
(show prices / "Talk to us" / "confirmed at launch") are in each product's editor. Anything empty shows as
"Coming soon" or is hidden: nothing is invented.

- **Images** are uploaded inside the editor of the item that uses them (several at once where it makes sense).
  There is no shared media library. Each upload is checked by decoding it (JPEG/PNG/WebP only, no SVG), resized,
  re-encoded to WebP (which strips metadata), and needs alt text. Files belong to one item; removed or never-saved
  uploads are deleted by an hourly cleanup. Storage: `Media:Provider` = `Local` (`Media:LocalPath`, a Docker volume)
  or `S3` (`Media:S3:*`, works with Hetzner Object Storage, Cloudflare R2, Backblaze B2, AWS).
- **Rich text** uses Quill 2 (served from `wwwroot/lib`, so the CSP stays self-only). Everything is cleaned on the
  server against an allowlist (headings, paragraphs, emphasis, lists, quotes, links) before it is stored.
- **Legal pages** are drafted, then published as numbered versions that never change; until the first version is
  published the page says it is being finalised and isn't indexed.
- **Testimonials and case studies** can't be published until the customer's written consent is recorded.

### Search engines and sharing

- `/robots.txt` blocks staff, sign-in and form-only pages and points to `/sitemap.xml`.
- `/sitemap.xml` is generated from what is published (products, case studies, legal pages with a published version),
  with `lastmod` dates; drafts never appear.
- Every page has a canonical URL, Open Graph/Twitter tags and a 1200×630 share image: `/og/site.png`, and one per
  product and case study (`/og/product/{slug}.png`, `/og/case-study/{slug}.png`), drawn with the bundled Open Sans
  font so they look the same in Docker. Share images only exist for published pages; no text comes from the URL.
- schema.org data: Organization (from Admin → Company) and WebSite on the home page; SoftwareApplication, FAQPage and
  breadcrumbs on product pages (prices only when shown as final); Article on case studies.
- Changing a published case study's address keeps the old one working with a permanent (301) redirect, without chains.
- The site's public address comes from `PublicSite:PublicOrigin` (used in canonical links, the sitemap and share images).

### Admin sign-in

In Docker the first admin comes from `ops/docker/llansys.env` (git-ignored). With `dotnet run` it comes from user-secrets (never commit these):

```powershell
dotnet user-secrets set "BootstrapAdmin:Email" "you@example.com" --project src/LlanSys.Web
dotnet user-secrets set "BootstrapAdmin:Password" "<12+ characters>" --project src/LlanSys.Web
```

Then sign in at `/account/login`. Every staff account must set up an authenticator app (two-factor sign-in) before reaching `/admin`.

### Staff and permissions

Access is permission-based: roles hold permissions (`products.edit`, `leads.manage`, `trials.manage`, `email.manage`,
`staff.view`, `staff.manage`, `roles.manage`) and every admin page and operation checks the permission it needs.

- Built-in roles: **Admin** (every permission, locked), **Editor** (products), **Sales** (inbox, trials, email delivery).
  Create more under **Admin → Roles**.
- **Admin → Staff**: invite people by email (single-use link, 3 days), change roles, deactivate/reactivate with a reason,
  reset someone's two-factor after a lost phone, resend invitations, send password resets. Staff can also use
  "Forgot your password?" on the sign-in page.
- Nobody can grant or remove access they don't hold themselves, change an account with more access than theirs,
  deactivate themselves, or remove the last active Admin.
- Reducing access rotates the person's security stamp, so their open sessions end within 5 minutes.
- Every change is recorded in **Admin → Staff → Change history** (append-only).

## Layout

- `Application/Features/{Feature}/{Public|Admin}/{Operation}`: one folder per operation (handler + page + validator)
- `Domain/Features/*`: entities and rules · `Persistence/*`: EF Core configuration, migrations and seed data
- `SharedKernel/*`: layout, SEO, demo frame, responses, validation

## Status

Done: product catalogue (7 products), Home, Products, product detail with pricing/FAQ, interactive demos for all 7 products, trial/waitlist request, admin area (sign-in, product editor with conflict detection, trial request pipeline).
Done: two-factor sign-in (authenticator app + recovery codes) required for all staff.
Done: lead forms (contact, demo, support, partners, newsletter, privacy request), admin inbox, email outbox with switchable providers, Turnstile, rate limits.
Done: staff management (invitations, permission-based roles, deactivation, 2FA reset, password reset, change history).
Done: company/About/team, legal pages with versions, testimonials and case studies with consent, product screenshots, pricing display, rich text, per-item uploads.
Done: SEO (robots, sitemap, canonical/OG tags, generated share images, schema.org data, 301 redirects).
Done: deployment kits: Hetzner/DigitalOcean VPS (Compose + Caddy, rollback, encrypted backups) and Azure Container Apps (Bicep); switchable email (Resend, ACS, …) and media (local, Hetzner, Azure Blob, S3). See [ops/deploy/README.md](ops/deploy/README.md).
Done: blog (tags, RSS, related posts), industry pages, expiring preview links for drafts (blog, industries, case studies), edit history with restore (blog, industries, case studies, products). Blog writing has its own permission (`blog.write`).
Done: trial provisioning per product (Manual, or signed API calls to the product, see [ops/integrations/trial-provisioning.md](ops/integrations/trial-provisioning.md)), customer "trial ready" / reminder / ended emails, automatic expiry, and optional live demo links on product pages.
Done: local Docker compose group cg-llansys with automatic, skip-if-current migrations on pull.
Done: security headers + CSP, error page with reference ID, unit/architecture/integration tests, CI with warnings as errors.
