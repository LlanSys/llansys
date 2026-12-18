#!/usr/bin/env bash
# Runs ON the instance (compute = "server"), as root, through SSM Run Command from deploy.ps1:
#   bash bootstrap.sh <prefix-environment> <image-tag> <region>
#
# 1. Reads /<name>/server-settings (written by CDK or Terraform) and copies the kit from s3://<ops bucket>/kit/.
# 2. First run only: ops/deploy/vps/scripts/server-setup.sh (updates, firewall, SSH keys only, fail2ban, Docker).
# 3. Writes /opt/llansys/app/<environment>.env from the settings and Secrets Manager, the Caddyfile for the domains
#    and, when PostgreSQL runs here and an age key is set, backup.env plus the nightly backup job (to the ops bucket).
# 4. Signs in to the registry and runs ops/deploy/vps/scripts/deploy.sh: migrations first, then the web container,
#    rolled back to the previous tag if it does not become healthy.
# 5. Checks /health/ready on the web container directly, so it works before DNS points here.
set -euo pipefail

NAME="${1:?usage: bootstrap.sh <prefix-environment> <image-tag> <region>}"
TAG="${2:?usage: bootstrap.sh <prefix-environment> <image-tag> <region>}"
export AWS_REGION="${3:?usage: bootstrap.sh <prefix-environment> <image-tag> <region>}"
export AWS_DEFAULT_REGION="$AWS_REGION"

log() { echo "==> $*"; }
die() { echo "!! $*" >&2; exit 1; }

command -v jq >/dev/null 2>&1 || { apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq jq >/dev/null; }

SETTINGS=$(aws ssm get-parameter --name "/${NAME}/server-settings" --query Parameter.Value --output text)
setting() { jq -r "$1 // empty" <<<"$SETTINGS"; }
ENVIRONMENT=$(setting .environment)
BUCKET=$(setting .opsBucket)
[[ "$ENVIRONMENT" =~ ^(production|staging)$ ]] || die "Unexpected environment '${ENVIRONMENT}'."

APP_DIR=/opt/llansys/app
EDGE_DIR=/opt/llansys/edge
KIT=/root/llansys-kit

log "Copying the kit from s3://${BUCKET}/kit/"
rm -rf "$KIT"
aws s3 cp --recursive --only-show-errors "s3://${BUCKET}/kit/" "$KIT/"

# ---- 1. One-time server setup (Docker, firewall, users). There is no GitHub Actions deploy key on AWS.
if [[ ! -f /opt/llansys/.aws-setup-done ]]; then
  log "First run: server-setup.sh"
  ADMIN_KEY=$(setting .sshPublicKey)
  bash "$KIT/app/scripts/server-setup.sh" "${ADMIN_KEY:-# no key configured: use SSM Session Manager}" "# not used on AWS (deploys run through SSM)"
  touch /opt/llansys/.aws-setup-done
fi

install -d -m 750 -o deploy -g deploy "$APP_DIR" "$APP_DIR/scripts" "$APP_DIR/backups" "$EDGE_DIR"
install -m 640 -o deploy -g deploy "$KIT/app/compose.yml" "$APP_DIR/compose.yml"
install -m 750 -o deploy -g deploy "$KIT"/app/scripts/*.sh "$APP_DIR/scripts/"
install -m 640 -o deploy -g deploy "$KIT/edge/compose.yml" "$EDGE_DIR/compose.yml"

# ---- 2. Environment file: plain settings, then secrets. KEY='value' works for both bash (deploy.sh) and compose.
quote() {
  local key="$1" value="$2"
  [[ "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]] || die "Setting name '${key}' is not a valid variable name."
  [[ "$value" != *"'"* && "$value" != *$'\n'* ]] || die "The value of ${key} contains a single quote or a line break, which the environment file cannot hold."
  printf "%s='%s'\n" "$key" "$value"
}

declare -A SECRET_CACHE=()
secret_value() {
  local ref="$1" arn key
  arn="${ref%%#*}"
  key=""
  [[ "$ref" == *"#"* ]] && key="${ref#*#}"
  if [[ -z "${SECRET_CACHE[$arn]+set}" ]]; then
    SECRET_CACHE[$arn]=$(aws secretsmanager get-secret-value --secret-id "$arn" --query SecretString --output text)
  fi
  if [[ -n "$key" ]]; then
    jq -r --arg k "$key" '.[$k] // empty' <<<"${SECRET_CACHE[$arn]}"
  else
    printf '%s' "${SECRET_CACHE[$arn]}"
  fi
}

log "Writing ${APP_DIR}/${ENVIRONMENT}.env"
ENV_FILE="${APP_DIR}/${ENVIRONMENT}.env"
TMP_ENV=$(mktemp)
chmod 600 "$TMP_ENV"
{
  echo "# Written by ops/deploy/aws/server/bootstrap.sh on every deploy; change the config or Secrets Manager instead."
  quote WEB_IMAGE "$(setting .webImage)"
  quote MIGRATE_IMAGE "$(setting .migrateImage)"
  while IFS=$'\t' read -r key value; do
    quote "$key" "$(base64 -d <<<"$value")"
  done < <(jq -r '.env | to_entries[] | "\(.key)\t\(.value | @base64)"' <<<"$SETTINGS")
  while IFS=$'\t' read -r key ref; do
    quote "$key" "$(secret_value "$ref")"
  done < <(jq -r '.secrets | to_entries[] | "\(.key)\t\(.value)"' <<<"$SETTINGS")
} > "$TMP_ENV"
install -m 600 -o deploy -g deploy "$TMP_ENV" "$ENV_FILE"
rm -f "$TMP_ENV"

# ---- 3. Caddy: the first domain is canonical, the others redirect to it. No domains: plain HTTP on the IP.
log "Writing the Caddyfile"
mapfile -t DOMAINS < <(jq -r '.domains[]?' <<<"$SETTINGS")
ACME_EMAIL=$(setting .acmeEmail)
{
  echo "# Written by ops/deploy/aws/server/bootstrap.sh. Caddy gets and renews Let's Encrypt certificates itself."
  [[ -n "$ACME_EMAIL" ]] && printf '{\n\temail %s\n}\n\n' "$ACME_EMAIL"
  if [[ ${#DOMAINS[@]} -eq 0 ]]; then
    echo ":80 {"
  else
    echo "${DOMAINS[0]} {"
  fi
  printf '\tencode zstd gzip\n\theader -Server\n'
  [[ "$ENVIRONMENT" == "staging" ]] && printf '\theader X-Robots-Tag "noindex, nofollow"\n'
  printf '\treverse_proxy %s-web:8080 {\n\t\theader_up X-Forwarded-For {client_ip}\n\t\thealth_uri /health/live\n\t\thealth_interval 30s\n\t}\n}\n' "$ENVIRONMENT"
  for domain in "${DOMAINS[@]:1}"; do
    printf '\n%s {\n\tredir https://%s{uri} permanent\n}\n' "$domain" "${DOMAINS[0]}"
  done
} > "$EDGE_DIR/Caddyfile"
chown deploy:deploy "$EDGE_DIR/Caddyfile"
# deploy.sh starts the edge only when this file exists; the Caddyfile above needs no values from it.
[[ -f "$EDGE_DIR/.env" ]] || install -m 640 -o deploy -g deploy /dev/null "$EDGE_DIR/.env"

# ---- 4. Backups: only for PostgreSQL on this instance, and only with an age public key.
AGE_RECIPIENT=$(setting .backupAgeRecipient)
if [[ -n "$AGE_RECIPIENT" ]]; then
  log "Nightly backups to s3://${BUCKET}/backups/${ENVIRONMENT}"
  TMP_BACKUP=$(mktemp)
  cat > "$TMP_BACKUP" <<CONF
# Written by ops/deploy/aws/server/bootstrap.sh. rclone signs in with the instance role (no keys).
BACKUP_AGE_RECIPIENT=${AGE_RECIPIENT}
BACKUP_RETENTION_DAYS=30
RCLONE_CONFIG_BACKUP_TYPE=s3
RCLONE_CONFIG_BACKUP_PROVIDER=AWS
RCLONE_CONFIG_BACKUP_ENV_AUTH=true
RCLONE_CONFIG_BACKUP_REGION=${AWS_REGION}
BACKUP_PATH=${BUCKET}/backups
CONF
  install -m 600 -o deploy -g deploy "$TMP_BACKUP" "$APP_DIR/backup.env"
  rm -f "$TMP_BACKUP"
  echo "15 2 * * * deploy ${APP_DIR}/scripts/backup.sh ${ENVIRONMENT} >> /var/log/llansys-backup.log 2>&1" > /etc/cron.d/llansys-backup
else
  log "No nightly backup (database not on this instance, or server.backupAgeRecipient is empty)"
  rm -f /etc/cron.d/llansys-backup "$APP_DIR/backup.env"
fi

# ---- 5. Registry sign-in, then deploy.sh (migrate, web, roll back if unhealthy).
WEB_IMAGE=$(setting .webImage)
REGISTRY="${WEB_IMAGE%%/*}"
if [[ "$REGISTRY" == *.dkr.ecr.*.amazonaws.com ]]; then
  aws ecr get-login-password | docker login --username AWS --password-stdin "$REGISTRY" >/dev/null
elif [[ -n "$(setting .registryCredentialsSecretArn)" ]]; then
  CREDENTIALS=$(aws secretsmanager get-secret-value --secret-id "$(setting .registryCredentialsSecretArn)" --query SecretString --output text)
  jq -r .password <<<"$CREDENTIALS" | docker login --username "$(jq -r .username <<<"$CREDENTIALS")" --password-stdin "$REGISTRY" >/dev/null
fi

log "deploy.sh ${ENVIRONMENT} ${TAG}"
bash "$APP_DIR/scripts/deploy.sh" "$ENVIRONMENT" "$TAG"

# ---- 6. Readiness, straight to the container (works before DNS and certificates).
WEB=$(docker ps -q --filter "label=com.docker.compose.project=cg-llansys-${ENVIRONMENT}" --filter "label=com.docker.compose.service=web" | head -n 1)
[[ -n "$WEB" ]] || die "The web container is not running."
IP=$(docker inspect -f '{{with index .NetworkSettings.Networks "llansys-edge"}}{{.IPAddress}}{{end}}' "$WEB")
for _ in $(seq 1 20); do
  if curl -fsS --max-time 5 "http://${IP}:8080/health/ready" >/dev/null; then
    log "LLANSYS_READY ${ENVIRONMENT} ${TAG}"
    exit 0
  fi
  sleep 3
done
die "/health/ready did not answer 200 on the web container."
