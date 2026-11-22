#!/usr/bin/env bash
# Restores a backup made by backup.sh. Needs the age PRIVATE key, which never lives on the server: copy it in for
# the restore, then delete it.
#   restore.sh <production|staging> <backup-stamp|latest> <path-to-age-private-key> [--into-staging]
#
# --into-staging restores a production backup into the staging environment: this is the monthly restore drill
# (proves backups work without touching production).
set -euo pipefail

SOURCE_ENV="${1:?usage: restore.sh <production|staging> <stamp|latest> <age-key> [--into-staging]}"
STAMP="${2:?backup stamp (e.g. 20261201T021500Z) or latest}"
KEY="${3:?path to the age private key}"
TARGET_ENV="$SOURCE_ENV"
[[ "${4:-}" == "--into-staging" ]] && TARGET_ENV=staging

APP_DIR=/opt/llansys/app
PROJECT="cg-llansys-${TARGET_ENV}"
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

set -a
# shellcheck disable=SC1091
source "${APP_DIR}/backup.env"
set +a
SRC="backup:${BACKUP_PATH}/${SOURCE_ENV}"

if [[ "$STAMP" == "latest" ]]; then
  STAMP=$(rclone lsf "$SRC" --include 'db-*.dump.age' | sort | tail -1 | sed -E 's/^db-(.*)\.dump\.age$/\1/')
fi
[[ -n "$STAMP" ]] || { echo "No backups found in ${SRC}." >&2; exit 1; }

if [[ "$TARGET_ENV" == "production" ]]; then
  read -r -p "This REPLACES the production database with backup ${STAMP}. Type 'restore production' to continue: " answer
  [[ "$answer" == "restore production" ]] || { echo "Cancelled."; exit 1; }
fi

echo "==> Downloading ${STAMP} from ${SRC}"
rclone copy "$SRC" "$WORK" --include "*-${STAMP}.*" --quiet
age -d -i "$KEY" "${WORK}/db-${STAMP}.dump.age" > "${WORK}/db.dump"

compose() { docker compose -p "$PROJECT" -f "${APP_DIR}/compose.yml" --env-file "${APP_DIR}/${TARGET_ENV}.env" "$@"; }
IMAGE_TAG=$(cat "${APP_DIR}/.deployed-${TARGET_ENV}")
export ENVIRONMENT="$TARGET_ENV" IMAGE_TAG

echo "==> Restoring database into ${TARGET_ENV}"
compose stop web
DB=$(compose ps -q db)
docker exec -i "$DB" psql -U llansys -d postgres -c "DROP DATABASE IF EXISTS llansys WITH (FORCE);" -c "CREATE DATABASE llansys OWNER llansys;"
docker exec -i "$DB" pg_restore -U llansys -d llansys --no-owner < "${WORK}/db.dump"

if [[ -f "${WORK}/media-${STAMP}.tar.gz.age" ]]; then
  echo "==> Restoring images"
  age -d -i "$KEY" "${WORK}/media-${STAMP}.tar.gz.age" \
    | docker run --rm -i -v "${PROJECT}_media:/media" alpine:3.20 sh -c 'rm -rf /media/* && tar -C /media -xzf -'
fi

compose up -d web
echo "==> Restored ${STAMP} into ${TARGET_ENV}. Check the site, then delete the private key from this server."
