#!/bin/sh
# Sets the passwords of the roles from 10-roles.sql (docs/SECURITY-CONCEPT.md ch. 2.3). Runs once as the image's superuser
# on an empty data volume (/docker-entrypoint-initdb.d). Never prints a password: psql gets them as variables and
# quotes them itself (:'name').
set -eu

if [ -z "${POSTGRES_MIGRATOR_PASSWORD:-}" ] || [ -z "${POSTGRES_APP_PASSWORD:-}" ]; then
  echo "20-role-passwords.sh: POSTGRES_MIGRATOR_PASSWORD and POSTGRES_APP_PASSWORD must be set" >&2
  exit 1
fi

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v mig_pw="$POSTGRES_MIGRATOR_PASSWORD" -v app_pw="$POSTGRES_APP_PASSWORD" <<'SQL'
ALTER ROLE familyhome_migrator PASSWORD :'mig_pw';
ALTER ROLE familyhome_app PASSWORD :'app_pw';
SQL
