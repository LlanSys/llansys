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

### Admin sign-in

In Docker the first admin comes from `ops/docker/llansys.env` (git-ignored). With `dotnet run` it comes from user-secrets (never commit these):

```powershell
dotnet user-secrets set "BootstrapAdmin:Email" "you@example.com" --project src/LlanSys.Web
dotnet user-secrets set "BootstrapAdmin:Password" "<12+ characters>" --project src/LlanSys.Web
```

Then sign in at `/account/login`. Every staff account must set up an authenticator app (two-factor sign-in) before reaching `/admin`. Roles: **Admin** (everything), **Editor** (products), **Sales** (trial requests).

## Layout

- `Application/Features/{Feature}/{Public|Admin}/{Operation}`: one folder per operation (handler + page + validator)
- `Domain/Features/*`: entities and rules · `Persistence/*`: EF Core configuration, migrations and seed data
- `SharedKernel/*`: layout, SEO, demo frame, responses, validation

## Status

Done: product catalogue (7 products), Home, Products, product detail with pricing/FAQ, interactive demos for all 7 products, trial/waitlist request, admin area (sign-in, product editor with conflict detection, trial request pipeline).
Done: two-factor sign-in (authenticator app + recovery codes) required for all staff.
Next: staff user management, other content types (industries, case studies, insights, legal), enquiry form + email outbox, legal pages, sitemap, tests, production deployment.
Done: local Docker compose group cg-llansys with automatic, skip-if-current migrations on pull.
Done: security headers + CSP, error page with reference ID, unit/architecture/integration tests, CI with warnings as errors.
