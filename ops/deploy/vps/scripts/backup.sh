#!/usr/bin/env bash
# Nightly backup of one environment: database dump + locally stored images, encrypted with age (public key only on
# the server), uploaded with rclone to the target in backup.env (Hetzner Storage Box, S3-compatible or Azure),
# then old backups beyond BACKUP_RETENTION_DAYS are removed from the target.
#   /opt/llansys/app/scripts/backup.sh production
set -euo pipefail

ENVIRONMENT="${1:?usage: backup.sh <production|staging>}"
APP_DIR=/opt/llansys/app
PROJECT="cg-llansys-${ENVIRONMENT}"
STAMP=$(date -u +%Y%m%dT%H%M%SZ)
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

set -a
# shellcheck disable=SC1091
source "${APP_DIR}/backup.env"
set +a

DEST="backup:${BACKUP_PATH}/${ENVIRONMENT}"
DB=$(docker ps -q --filter "label=com.docker.compose.project=${PROJECT}" --filter "label=com.docker.compose.service=db")
[[ -n "$DB" ]] || { echo "Database container for ${ENVIRONMENT} is not running." >&2; exit 1; }

echo "$(date -u +%FT%TZ) ${ENVIRONMENT}: dumping database"
docker exec "$DB" pg_dump -U llansys -d llansys --format=custom --no-owner \
  | age -r "$BACKUP_AGE_RECIPIENT" > "${WORK}/db-${STAMP}.dump.age"

# Images stored on the server's volume (only when Media:Provider is Local; object storage has its own durability).
MEDIA_VOLUME="${PROJECT}_media"
if docker volume inspect "$MEDIA_VOLUME" >/dev/null 2>&1; then
  docker run --rm -v "${MEDIA_VOLUME}:/media:ro" alpine:3.20 tar -C /media -czf - . \
    | age -r "$BACKUP_AGE_RECIPIENT" > "${WORK}/media-${STAMP}.tar.gz.age"
fi

rclone copy "$WORK" "$DEST" --quiet
rclone delete "$DEST" --min-age "${BACKUP_RETENTION_DAYS:-30}d" --quiet

# Keep a marker so monitoring can alert when backups stop.
date -u +%FT%TZ > "${APP_DIR}/backups/last-success-${ENVIRONMENT}"
echo "$(date -u +%FT%TZ) ${ENVIRONMENT}: backup ${STAMP} uploaded to ${DEST}"
