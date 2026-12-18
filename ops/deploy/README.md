# Deploying LlanSys

The same two images (`llansys-web`, `llansys-migrate`) run everywhere. **Where** they run and **which services** they
use are picked separately, by configuration only, so any combination works, for example:

| Server | Database | Media storage | Email | Backups |
| --- | --- | --- | --- | --- |
| Hetzner VPS *(default)* | Postgres on the VPS | Local volume | Resend | Hetzner Storage Box |
| Hetzner VPS | Postgres on the VPS | Hetzner Object Storage | Azure Communication Services | Azure Storage |
| DigitalOcean droplet | Postgres on the droplet | Azure Blob | Resend | Backblaze B2 / any S3 |
| Azure Container Apps | Azure Postgres Flexible | Azure Blob | Azure Communication Services | Azure-managed Postgres backups |
| AWS EC2 server *(AWS default)* | Postgres on the instance | S3 (IAM role, no keys) | Amazon SES (IAM role) | age-encrypted dumps in S3 |
| AWS ECS Fargate (CDK or Terraform) | RDS PostgreSQL | S3 (IAM role, no keys) | Amazon SES (IAM role) | RDS automated backups |

Decision record: [ADR-0001](../../docs/architecture/ADR-0001-Hosting-and-Deployment-Targets.md).

## 1. Choosing providers (any server)

All settings are environment variables (`Section__Key`). The app **refuses to start in Production** when a chosen
provider is missing its settings, so a typo fails the deploy instead of silently losing emails.

| Setting | Options | Required settings |
| --- | --- | --- |
| `Email__Provider` | `Resend` · `AzureCommunication` · `AmazonSes` · `Smtp` · `SendGrid` · `Brevo` (`NoOp` is refused in Production) | `Email__FromAddress`, `Email__StaffNotificationAddress`, plus `Email__Resend__ApiKey` / `Email__AzureCommunication__ConnectionString` (must contain `endpoint=`) / `Email__AmazonSes__Region` (credentials from the host's IAM role) / `Email__Smtp__Host…` |
| `Media__Provider` | `Local` · `HetznerObjectStorage` · `AzureBlob` · `S3` (any S3-compatible: R2, B2, DigitalOcean Spaces, AWS) | Local: `Media__LocalPath`. Hetzner: `Media__Hetzner__Location` (`fsn1`/`nbg1`/`hel1`), `Bucket`, `AccessKey`, `SecretKey`. Azure: `Media__AzureBlob__ConnectionString` **or** `Media__AzureBlob__AccountUrl` (managed identity), `Container`. S3-compatible: `Media__S3__ServiceUrl`, `Bucket`, `AccessKey`, `SecretKey`. AWS S3: `Media__S3__Bucket`, `Region`, and either keys or none (no keys = the host's IAM role) |
| `Captcha__Provider` | `Turnstile` · `None` | `Captcha__SiteKey`, `Captcha__SecretKey` (free Cloudflare account; does **not** need Cloudflare DNS) |
| `DataProtection__Store` | `Database` (set by both kits) or a folder via `DataProtection__KeysPath` | — |
| `ReverseProxy__Enabled` | `true` behind Caddy / ACA ingress | `ReverseProxy__KnownNetworks__0=…` or `ReverseProxy__TrustAllProxies=true` (ACA only) |
| `Platform__IpHashPepper` | long random string | required in Production |
| `Trials__Products__<slug>__Mode` | `Manual` (default) · `Api` | Api: `Endpoint` (https) and `Secret` (32+ characters); contract in [trial-provisioning.md](../integrations/trial-provisioning.md) |

Switching later is a settings change plus a restart. Media already uploaded stays in the old store, so copy it across
(`rclone copy`) before switching `Media__Provider`.

## 2. Domain (Namecheap)

The domain is `llansys.com`. Two ways to point it at the server:

**A. Namecheap DNS only (simplest).** In Namecheap → Domain List → Manage → Advanced DNS add:

| Type | Host | Value |
| --- | --- | --- |
| A | `@` | server IPv4 |
| AAAA | `@` | server IPv6 (optional) |
| CNAME | `www` | `llansys.com` |
| A | `staging` | server IPv4 |

Caddy then gets free Let's Encrypt certificates on its own.

**B. Cloudflare in front (optional, free).** Adds DDoS protection, caching and hides the server IP. In Namecheap set
*Custom DNS* to the two Cloudflare nameservers, create the same records in Cloudflare (proxied, orange cloud), set
SSL mode to **Full (strict)**, and in `edge/.env` set `TRUSTED_PROXIES` to Cloudflare's ranges and
`CLIENT_IP_HEADER=CF-Connecting-IP` (both listed in `.env.example`). Without that change, rate limits would see every
visitor as Cloudflare.

Email DNS (SPF/DKIM/DMARC) comes from the email provider's dashboard (Resend or ACS custom domain) and is added in
whichever DNS you use.

## 3. VPS target: Hetzner (or DigitalOcean)

The `vps` target works on any Ubuntu 24.04 server. Recommended: Hetzner Cloud **CX22/CPX21** (EU), ~€5–9/month with
backups enabled. DigitalOcean: a Basic droplet with 2 GB RAM or more; everything below is identical.

### 3.1 Account and server (once)

1. Create a Hetzner account and add **PayPal** as the payment method (Billing → Payment).
2. Create an SSH key on your PC if you don't have one: `ssh-keygen -t ed25519 -C llansys-admin`.
3. Cloud Console → new project → **Add server**: Ubuntu 24.04, location Falkenstein/Nuremberg/Helsinki, type CX22,
   add your SSH public key, tick **Backups**. Create a **Firewall** allowing TCP 22, 80, 443 and UDP 443.
4. Point DNS at the server (section 2).

### 3.2 Prepare the server (once)

```bash
scp ops/deploy/vps/scripts/server-setup.sh root@SERVER:/root/
ssh root@SERVER 'bash /root/server-setup.sh "ssh-ed25519 AAAA…your-admin-key" "ssh-ed25519 AAAA…llansys-deploy.pub"'
```

It hardens SSH (keys only), enables the firewall, fail2ban and automatic security updates, installs Docker, creates the
`deploy` user (used by GitHub Actions) and `/opt/llansys/{app,edge}`, and schedules the nightly backup.

The deploy key is a **separate** key pair just for GitHub: `ssh-keygen -t ed25519 -f llansys-deploy -N ""`.

### 3.3 Settings files on the server (once per environment)

As `deploy`, copy the examples and fill them in (they never go into git):

| File | From | Holds |
| --- | --- | --- |
| `/opt/llansys/edge/.env` | `edge/.env.example` | ACME email, domains, trusted proxies |
| `/opt/llansys/app/production.env` | `app/environment.env.example` | providers, keys, DB password, bootstrap admin |
| `/opt/llansys/app/staging.env` | same | use a different `POSTGRES_PASSWORD` and `PublicSite__PublicOrigin` |
| `/opt/llansys/app/backup.env` | `app/backup.env.example` | backup target and age public key |

`chmod 600` each file. Remove `BootstrapAdmin__Password` after the first sign-in.

### 3.4 GitHub configuration (once)

Repository → Settings → **Environments** → create `production` and `staging` (add yourself as required reviewer for
production). In each:

| Kind | Name | Value |
| --- | --- | --- |
| secret | `VPS_HOST` | server IP or hostname |
| secret | `VPS_SSH_KEY` | contents of the private `llansys-deploy` key |
| secret | `VPS_KNOWN_HOSTS` | output of `ssh-keyscan SERVER` |
| secret | `GHCR_READ_TOKEN` | fine-grained or classic PAT with `read:packages` only |
| variable | `PUBLIC_URL` | `https://llansys.com` / `https://staging.llansys.com` (enables the smoke test) |

Repository variables: `DEPLOY_TARGET=vps` (default target) and `DEPLOY_ENABLED=true` (`false` pauses every deploy).

### 3.5 Releasing

1. Merge to `main` → **Quality** runs → on success **Publish images** pushes `ghcr.io/<owner>/llansys-web:sha-<7>` and
   `-migrate` (also tagged `main`).
2. Actions → **Deploy** → choose environment, target (or `default`) and optionally an image tag.
3. On the server `deploy.sh` pulls, runs migrations, replaces the web container, waits for `/health/ready`, and
   **rolls back** to the previous tag if the new one is unhealthy. Caddy is started or reloaded last.

Promote the exact tag that passed on staging by entering it as `image_tag` for production. Roll back the same way with an
older tag (migrations are additive, so older images run on a newer schema).

### 3.6 Backups and restore

- Nightly at 02:15 `backup.sh` dumps each environment's database and the media volume, encrypts them with
  [age](https://github.com/FiloSottile/age) using the **public** key, and uploads with rclone to the `BACKUP` remote:
  Hetzner Storage Box (SFTP), any S3 service, or Azure Storage. Files older than `BACKUP_RETENTION_DAYS` are deleted.
- Keep the age **private** key off the server (password manager).
- Restore: `scripts/restore.sh production latest ~/llansys-backup.key` (asks you to type `restore production` before
  touching production). `--into-staging` restores a production backup into staging, which is the **monthly restore drill**:
  run it, sign in to staging, check a few pages and leads.
- Hetzner server backups (snapshots) are a second, whole-machine safety net.

### 3.7 Staging

Both environments share the server; Caddy routes `staging.` to its own container and database, adds
`X-Robots-Tag: noindex`, and staging should use test Turnstile keys and a sandbox email sender or SMTP catcher.

## 4. Azure target: Container Apps (ACA)

ACA scales to the size we need and costs far less than App Service for this site. `azure/main.bicep` creates:
Log Analytics, Postgres Flexible Server (B1ms, v17), a Storage account with a `media` container (the app uses its
managed identity; no keys), optionally Azure Communication Services with an Azure-managed email domain, a Container
Apps environment, the web app (WebSockets, sticky sessions, 1–2 replicas, health probes) and a manual **migrate job**.

### 4.1 Infrastructure (once per environment)

```powershell
az group create -n rg-llansys-prod -l westeurope
copy ops\deploy\azure\production.parameters.example.json ops\deploy\azure\production.parameters.json   # git-ignored
# fill in images, publicOrigin, postgresAdminPassword, registry PAT and appSecrets
az deployment group create -g rg-llansys-prod -f ops/deploy/azure/main.bicep -p "@ops/deploy/azure/production.parameters.json"
```

Outputs give `webAppName`, `migrateJobName`, `webUrl` and the ACS sender address. Set `deployEmail=false` to keep using
Resend; set `appSettings`/`appSecrets` to choose any provider from section 1 (e.g. Hetzner Object Storage on Azure).

### 4.2 GitHub sign-in without stored keys (OIDC)

1. Entra ID → App registrations → new (`github-llansys-deploy`).
2. Certificates & secrets → **Federated credentials** → GitHub Actions, entity *Environment*, name `production`
   (repeat for `staging`).
3. Grant it **Contributor** on the resource group.
4. In the GitHub environment add variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`,
   `AZURE_RESOURCE_GROUP`, `AZURE_WEB_APP`, `AZURE_MIGRATE_JOB`, and `PUBLIC_URL` once a custom domain is bound.

Deploy with target `azure-aca`: the workflow runs the migrate job with the new image, stops if it fails, then updates
the web app and smoke-tests it.

### 4.3 Custom domain

Container App → Custom domains → add `llansys.com`; create the TXT (`asuid`) and A/CNAME records it shows in
Namecheap/Cloudflare; choose the free managed certificate.

## 5. AWS target: one server or ECS Fargate (CDK or Terraform)

`aws/` holds two interchangeable implementations of the same infrastructure. Both read **one** config file,
`aws/config/<environment>.json`, create the same resources with the same names, and hand the app the same settings.
`compute` in that file picks what runs the app:

| `compute` | What it builds | Fits |
| --- | --- | --- |
| `server` *(default)* | One EC2 instance (Ubuntu 24.04, `t3.small` by default) with an **Elastic IP**, running the [VPS kit](#3-vps-target-hetzner-or-digitalocean): Docker Compose, Caddy with free Let's Encrypt certificates, PostgreSQL in a container and the nightly encrypted backup | Demos and small sites; the cheapest AWS setup; any DNS host (an A record to a fixed IP) |
| `fargate` | ECS Fargate behind a load balancer, RDS PostgreSQL | More traffic, rolling deploys, managed database |

Both modes use S3 for media, SES for email and Secrets Manager, through an IAM role (no keys in settings), and ECR
for images.

**`server`** creates:

- VPC over 2–3 zones (public subnets, no NAT gateway; isolated subnets used only by RDS)
- the instance (IMDSv2 only, encrypted 30 GB disk, termination protection) with an instance role for SSM, ECR pulls,
  S3, SES and its own secrets; security group open on 80/443 (and 443/UDP for HTTP/3); **22 only from
  `server.sshCidr`** (empty = closed; use SSM Session Manager)
- an "ops" bucket `<name>-ops-<account>`: `kit/` (the VPS kit the instance runs) and `backups/` (age-encrypted
  dumps and media, 30 days)
- Secrets Manager: `<name>/app` and `<name>/db-local` (the PostgreSQL container's password); SSM parameter
  `/<name>/server-settings` (the app's settings, no secret values)

**`fargate`** creates:

- VPC over 2–3 zones: public subnets for the load balancer and tasks (no NAT gateway), isolated subnets for RDS
- ALB with a 600 s idle timeout and **sticky sessions** (Blazor Server keeps a live connection per visitor),
  HTTP→HTTPS redirect when `features.https` is on
- ECS Fargate web service (1–2 tasks, CPU autoscaling, rolling deploys with automatic rollback) and a **migrate** task
- Secrets Manager: `<name>/app` (fill in by hand; `Platform__IpHashPepper` is generated) and `<name>/db-connection`
- CloudWatch Logs; the task role grants S3 and SES access, so neither needs keys

### 5.1 Feature flags (`features` in the config)

| Flag | Values | What the app is told |
| --- | --- | --- |
| `database` | `local` (PostgreSQL on the instance; `server` only, its default) · `rds` (create RDS PostgreSQL; `fargate`'s default, also works with `server`) · `external` (`database.externalConnectionSecretArn`, a secret holding the connection string) | `ConnectionStrings__Default` (server: `DATABASE_CONNECTION` for rds/external) |
| `media` | `s3` (create a private bucket) · `app` (choose in `appSettings`, e.g. Hetzner Object Storage; `server` defaults to the local volume) | `Media__Provider=S3`, `Media__S3__Bucket`, `Media__S3__Region` |
| `email` | `ses` (verify the domain in SES) · `app` (e.g. Resend via `appSettings` + `appSecretKeys`) | `Email__Provider=AmazonSes`, `Email__AmazonSes__Region`, `Email__FromAddress` |
| `https` | `fargate`: `true` (needs `domain.certificateArn`) · `false` (HTTP only, for a first trial). `server`: not used, Caddy always serves HTTPS for `domain.names` | — |

The `server` block (only for `compute: server`): `instanceType` (x86_64, because the images are), `volumeGiB`,
`sshCidr`, `sshPublicKey` (for the `llansys` admin user), `amiId` (empty = Canonical's current Ubuntu 24.04,
pinned on the first deploy), `acmeEmail` (Let's Encrypt expiry warnings) and `backupAgeRecipient` (an age public
key, `age-keygen`; empty = no nightly backup). `environment` must be `production` or `staging` in this mode.

`registry.type` is `ecr` (deploy.ps1 creates the repositories and copies the images from GHCR) or `external`
(`webRepository` = full path such as `ghcr.io/llansys/llansys-web`, plus `credentialsSecretArn` if private).
Anything in `appSettings` overrides the defaults; secret settings are listed by name in `appSecretKeys` and their
values go in the `<name>/app` secret, never in the file. The app still refuses to start on a half-configured
provider, so a wrong flag fails the deploy.

`iac` picks the tool (`cdk` or `terraform`; `-Tool` overrides it). **One tool and one compute mode per
environment**: deploy.ps1 records both in SSM (`/<name>/iac-tool`, `/<name>/compute`) and refuses a different one,
which would build a second copy next to the first. Moving between tools means importing the resources
(`terraform import` / `cdk import`); moving between compute modes is in 5.5.

### 5.2 Once per account

1. Sign in: install AWS CLI v2, then `aws configure sso` (IAM Identity Center) or `aws configure`.
2. **CDK:** Node.js, then `npx aws-cdk@2 bootstrap aws://<account>/<region>`.
   **Terraform:** create a versioned S3 state bucket and copy `terraform/backend.hcl.example` to
   `terraform/backend-<environment>.hcl` (git-ignored).
3. Copy `aws/config/production.example.json` to `aws/config/production.json` (git-ignored) and fill it in.
4. Region: `af-south-1` (Cape Town) is closest to Kenya; `eu-west-1` (Ireland) has every service. Compare prices
   for your region in the AWS Pricing Calculator.

### 5.3 Deploy

```powershell
./ops/deploy/aws/deploy.ps1 -Environment production -ImageTag sha-1a2b3c4 -PlanOnly   # cdk diff / terraform plan
./ops/deploy/aws/deploy.ps1 -Environment production -ImageTag sha-1a2b3c4
```

**server:** copies the images to ECR and applies the infrastructure, then copies the VPS kit to the ops bucket and
runs `aws/server/bootstrap.sh` on the instance through **SSM Run Command** (no SSH). The bootstrap prepares the
server on its first run (`server-setup.sh`), writes the environment file from `/<name>/server-settings` and Secrets
Manager, then runs the VPS `deploy.sh`: migrations first, then the new web container, rolled back to the previous
tag if it is not healthy. Last, it checks `/health/ready` on the container itself, so this works before DNS points
at the server.

**fargate:** copies the images to ECR, applies with the new **migrate** image only, runs the migration (and stops
if it fails), then moves the web service to the new image, waits for it to settle and checks `/health/ready`. The
first deploy keeps the web service at 0 tasks until the schema exists.

### 5.4 After the first deploy

**server**

1. **DNS:** A records for each name in `domain.names` (e.g. `@` and `www`) → the `ServerPublicIp` output. This works
   at Namecheap. Caddy gets the certificates as soon as the names resolve; the first name is the canonical one and
   the others redirect to it.
2. **Secrets:** Secrets Manager → `<name>/app` → fill in the empty values, then run deploy.ps1 again with the same tag
   (the environment file is rewritten on every deploy).
3. **SES:** as below.
4. **Backups:** set `server.backupAgeRecipient` and keep the private key off the server. `restore.sh` (in
   `ops/deploy/vps/scripts`) restores a dump (section 3.6).
5. **Shell:** `aws ssm start-session --target <ServerInstanceId>`, or SSH as `llansys` if `sshCidr` is set.
6. Keep `server.instanceType` changes for a quiet moment (the instance restarts). A new AMI or subnet would
   **replace** the instance and its disk; deploy.ps1 pins the AMI and Terraform refuses the replacement, but switch
   with 5.5 instead.

**fargate**

1. **Secrets:** Secrets Manager → `<name>/app` → fill in the empty values (`Captcha__SecretKey`, …), then
   `aws ecs update-service --cluster <name> --service <name>-web --force-new-deployment`.
2. **HTTPS:** ACM → request a public certificate for `llansys.com` and `www.llansys.com` (DNS validation; add the
   CNAMEs in Namecheap/Cloudflare). Put its ARN in `domain.certificateArn`, set `features.https` to `true`, deploy again.
3. **DNS:** CNAME `www` to the `AlbDnsName` output. For the bare domain use Cloudflare (CNAME flattening) or
   Route 53 (alias record); Namecheap cannot point an apex record at a load balancer.

**Both:** add the three DKIM CNAMEs from the outputs, then request SES **production access** (SES starts in the
sandbox, which only sends to verified addresses).

### 5.5 Switching compute mode

The guard refuses an in-place switch, because the two modes would otherwise run side by side or replace each
other's data. Switch by building the new mode next to the old one, moving the data and then removing the old one.
The public domain stays the same, so passkeys and sign-ins keep working.

1. **Build the new mode under a temporary name:** copy the config to a new file, change `compute` and `prefix`
   (e.g. `llansys2`; keep `environment` as it is, because a `server` named `staging` sends noindex headers), and
   deploy it with the same image tag (`-Environment` is the new file's name). (Or, if you accept downtime, free the guard instead: back up, remove the old stack, delete
   `/<name>/compute`, then deploy the new mode under the old name.)
2. **Freeze writes** on the old site for the cut-over (announce a maintenance window; stop the web container or
   scale the Fargate service to 0).
3. **Database:** `pg_dump --format=custom --no-owner` from the old database, `pg_restore --clean --no-owner` into the
   new one, then run the new deploy again (it migrates). On `server` the database is the `db` container
   (`docker exec`); on `fargate` reach RDS from a one-off task or from the instance.
4. **Media:** with `features.media` `s3` and the same bucket, nothing moves. Local media (`server`) is the
   `cg-llansys-<environment>_media` volume: copy it to the S3 bucket (`aws s3 sync`) or into the new volume.
5. **Point DNS** at the new mode (A records to the Elastic IP, or the load balancer as in 5.4) and wait for the old
   records' TTL. The new config keeps the real domain in `publicOrigin` and `domain.names`.
6. **Verify:** `/health/ready`, sign in (passkey and password), open an uploaded image, send a test contact form.
7. **Remove the old one:** `cdk destroy` / `terraform destroy` (first turn off RDS deletion protection or instance
   termination protection; Terraform also needs the `prevent_destroy` lines removed for that run), delete its SSM records (`/<name>/iac-tool`, `/compute`,
   `/server-ami`) and empty, then delete, its retained buckets once nothing points at them.

## 6. Costs (estimates, verify current prices)

| Setup | Monthly |
| --- | --- |
| Hetzner CX22 + backups, prod + staging on one server, local media, Storage Box BX11 | ~€9–12 |
| + Hetzner Object Storage (instead of local media) | + ~€5 |
| DigitalOcean 2 GB droplet + backups | ~$14–16 |
| Azure ACA (scale to 1) + Postgres B1ms + storage | ~$25–40 per environment |
| AWS `server`: one `t3.small` instance, a 30 GB gp3 disk, one public IPv4 address (the Elastic IP), S3, Secrets Manager and SSM | Not checked: price it in the AWS Pricing Calculator for your region. One instance and no load balancer or RDS, so well below `fargate` |
| AWS `fargate`: ALB + 1 Fargate task 0.5 vCPU/1 GB + RDS db.t4g.micro 20 GB + public IPv4 per task and load balancer + S3/Secrets/logs | Earlier estimate ~$60–65 per environment, not rechecked; use the AWS Pricing Calculator |
| Amazon SES | ~$0.10 per 1,000 emails (not rechecked) |
| Resend free tier / ACS email | $0 at low volume / ~$0.25 per 1,000 emails |
| Domain (Namecheap `.com`), Cloudflare free, Turnstile free | ~$11/year |

## 7. Checklist for a new environment

- [ ] DNS records resolve to the server (or ACA)
- [ ] Settings files / Bicep parameters / AWS config filled, no `change-me` left
- [ ] GitHub environment secrets and variables set
- [ ] Deploy workflow green, smoke test passed
- [ ] Signed in with the bootstrap admin, set up two-factor, then removed `BootstrapAdmin__Password`
- [ ] Sent a test contact form and received the staff email
- [ ] First backup present in the backup store; restore drill done on staging
- [ ] Uptime check on `https://llansys.com/health/ready`
