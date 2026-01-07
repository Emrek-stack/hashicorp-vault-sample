#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
COMPOSE_DIR="$ROOT_DIR/compose"
SECRETS_DIR="$COMPOSE_DIR/.secrets"
APPROLE_OUTPUT_DEFAULT="$SECRETS_DIR/approle.json"

if [[ -f "$COMPOSE_DIR/.env" ]]; then
  set -o allexport
  # shellcheck disable=SC1091
  source "$COMPOSE_DIR/.env"
  set +o allexport
fi

APPROLE_OUTPUT="${APPROLE_OUTPUT:-$APPROLE_OUTPUT_DEFAULT}"
NGINX_CRT="$ROOT_DIR/nginx/certs/nginx.crt"

if [[ ! -f "$APPROLE_OUTPUT" ]]; then
  echo "Missing AppRole output at $APPROLE_OUTPUT"
  exit 1
fi

ROLE_ID=$(python3 - <<PY
import json
with open("$APPROLE_OUTPUT", "r", encoding="utf-8") as f:
    print(json.load(f)["role_id"])
PY
)

SECRET_ID=$(python3 - <<PY
import json
with open("$APPROLE_OUTPUT", "r", encoding="utf-8") as f:
    print(json.load(f)["secret_id"])
PY
)

BASE_URL="https://localhost:8443"

TOKEN=$(curl -sS --cacert "$NGINX_CRT" \
  -X POST "$BASE_URL/v1/auth/approle/login" \
  -H "Content-Type: application/json" \
  -d "{\"role_id\":\"$ROLE_ID\",\"secret_id\":\"$SECRET_ID\"}" | \
  python3 - <<'PY'
import json, sys
print(json.load(sys.stdin)["auth"]["client_token"])
PY
)

curl -sS --cacert "$NGINX_CRT" \
  -H "X-Vault-Token: $TOKEN" \
  -X POST "$BASE_URL/v1/secret/data/app-config" \
  -d '{"data": {"message": "smoke-test"}}' >/dev/null

VALUE=$(curl -sS --cacert "$NGINX_CRT" \
  -H "X-Vault-Token: $TOKEN" \
  "$BASE_URL/v1/secret/data/app-config" | \
  python3 - <<'PY'
import json, sys
print(json.load(sys.stdin)["data"]["data"]["message"])
PY
)

echo "Smoke test OK. message=$VALUE"
