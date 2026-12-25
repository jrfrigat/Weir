#!/bin/sh
# Imports endpoint definitions into a running Weir instance through the admin API.
#
# Environment:
#   ADMIN_URL              base URL of the admin surface (default: http://weir-admin:8081)
#   ADMIN_USERNAME         admin user name (default: admin)
#   ADMIN_PASSWORD         admin password (or ADMIN_PASSWORD_FILE pointing at a secret file)
#   SEED_FILE              JSON file with the endpoint definitions (default: /seed/endpoints.json)
#
# The import is an idempotent upsert by id or by method + route: endpoints missing from the file
# are not deleted. Replicas see the change on their next Weir:ControlPlane:ReloadSeconds tick.
# Secrets are sent in the request body and never printed.
set -eu

admin_url="${ADMIN_URL:-http://weir-admin:8081}"
username="${ADMIN_USERNAME:-admin}"
seed_file="${SEED_FILE:-/seed/endpoints.json}"

if [ -n "${ADMIN_PASSWORD_FILE:-}" ]; then
  password=$(cat "$ADMIN_PASSWORD_FILE")
else
  password="${ADMIN_PASSWORD:-}"
fi
if [ -z "$password" ]; then
  echo "import-endpoints: set ADMIN_PASSWORD or ADMIN_PASSWORD_FILE" >&2
  exit 2
fi
if [ ! -f "$seed_file" ]; then
  echo "import-endpoints: seed file not found: $seed_file" >&2
  exit 2
fi

escape_json() {
  printf '%s' "$1" | sed 's/\\/\\\\/g; s/"/\\"/g'
}

escaped_user=$(escape_json "$username")
escaped_password=$(escape_json "$password")

login_response=$(curl -fsS --fail-with-body -X POST "$admin_url/admin/api/auth/login" \
  -H 'Content-Type: application/json' \
  -d "{\"username\":\"$escaped_user\",\"password\":\"$escaped_password\"}") || {
  echo "import-endpoints: admin login failed" >&2
  exit 1
}
token=$(printf '%s' "$login_response" | sed -n 's/.*"token":"\([^"]*\)".*/\1/p')
if [ -z "$token" ]; then
  echo "import-endpoints: admin login response did not contain a token" >&2
  exit 1
fi

curl -fsS --fail-with-body -X POST "$admin_url/admin/api/endpoints/import" \
  -H "Authorization: Bearer $token" \
  -H 'Content-Type: application/json' \
  --data-binary "@$seed_file"
printf '\n'
