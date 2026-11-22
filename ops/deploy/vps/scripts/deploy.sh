#!/usr/bin/env bash
# Deploys one LlanSys environment on this server. Called by the GitHub "Deploy" workflow over SSH (as "deploy"),
# or by hand:  /opt/llansys/app/scripts/deploy.sh production sha-1a2b3c4
#
# Steps: pull the images for the tag → apply pending migrations (one-off container) → start the new web container
# → wait until healthy → otherwise roll back to the previous tag. The edge (Caddy) is started if it isn't running.
set -euo pipefail

ENVIRONMENT="${1:?usage: deploy.sh <production|staging> <image-tag>}"
TAG="${2:?usage: deploy.sh <production|staging> <image-tag>}"
APP_DIR=/opt/llansys/app
EDGE_DIR=/opt/llansys/edge
PROJECT="cg-llansys-${ENVIRONMENT}"
STATE="${APP_DIR}/.deployed-${ENVIRONMENT}"

[[ "$ENVIRONMENT" =~ ^(production|staging)$ ]] || { echo "Environment must be production or staging." >&2; exit 1; }
[[ -f "${APP_DIR}/${ENVIRONMENT}.env" ]] || { echo "Missing ${APP_DIR}/${ENVIRONMENT}.env (see environment.env.example)." >&2; exit 1; }

cd "$APP_DIR"
set -a
# shellcheck disable=SC1090
source "${APP_DIR}/${ENVIRONMENT}.env"
set +a
export ENVIRONMENT IMAGE_TAG="$TAG"

compose() { docker compose -p "$PROJECT" -f "${APP_DIR}/compose.yml" --env-file "${APP_DIR}/${ENVIRONMENT}.env" "$@"; }

wait_healthy() {
  local id
  for _ in $(seq 1 40); do
    id=$(compose ps -q web)
    if [[ -n "$id" && "$(docker inspect -f '{{.State.Health.Status}}' "$id" 2>/dev/null)" == "healthy" ]]; then
      return 0
    fi
    sleep 3
  done
  return 1
}

echo "==> ${ENVIRONMENT}: deploying ${TAG}"
docker network inspect llansys-edge >/dev/null 2>&1 || docker network create llansys-edge >/dev/null

compose pull web
compose --profile migrate pull migrate

echo "==> Applying pending migrations (no-op when up to date)"
compose up -d db
compose --profile migrate run --rm migrate

PREVIOUS=$(cat "$STATE" 2>/dev/null || true)
echo "==> Starting web (previous: ${PREVIOUS:-none})"
compose up -d --remove-orphans web

if wait_healthy; then
  echo "$TAG" > "$STATE"
  echo "==> Healthy."
else
  echo "!! New version did not become healthy. Recent logs:" >&2
  compose logs --tail 80 web >&2 || true
  if [[ -n "$PREVIOUS" ]]; then
    echo "==> Rolling back to ${PREVIOUS}" >&2
    IMAGE_TAG="$PREVIOUS" compose up -d web
    wait_healthy || echo "!! Rollback also unhealthy; check the server." >&2
  fi
  exit 1
fi

if [[ -f "${EDGE_DIR}/.env" ]]; then
  docker compose -f "${EDGE_DIR}/compose.yml" --env-file "${EDGE_DIR}/.env" up -d
  docker compose -f "${EDGE_DIR}/compose.yml" --env-file "${EDGE_DIR}/.env" exec -T caddy caddy reload --config /etc/caddy/Caddyfile >/dev/null 2>&1 || true
fi

docker image prune -f --filter "until=168h" >/dev/null
echo "==> Done: ${ENVIRONMENT} is running ${TAG}"
