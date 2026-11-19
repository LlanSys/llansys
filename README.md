# LlanSys website

.NET 10 Blazor Web App using the **single-project vertical-slice** profile (see *01 Single Project VSA Architecture* and the *Blazor Website Delivery Guide*).
Public pages are static SSR; product demos are Interactive Server islands.

## Run locally

```powershell
docker compose -f ops/local/docker-compose.yml up -d
dotnet ef database update --project src/LlanSys.Web
dotnet run --project src/LlanSys.Web --launch-profile http
```

Open http://localhost:5064. In Development the product catalogue is seeded automatically (`Seed:ProductCatalogue`).
Migrations are never applied at startup.

### Admin sign-in

The first admin is created at startup from user-secrets (never commit these):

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
Next: staff user management, other content types (industries, case studies, insights, legal), enquiry form + email outbox, legal pages, sitemap, tests, Docker/deploy.
