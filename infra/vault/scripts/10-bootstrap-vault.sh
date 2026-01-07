#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
COMPOSE_DIR="$ROOT_DIR/compose"
SECRETS_DIR="$COMPOSE_DIR/.secrets"
INIT_OUTPUT_DEFAULT="$SECRETS_DIR/vault-init.json"
APPROLE_OUTPUT_DEFAULT="$SECRETS_DIR/approle.json"

mkdir -p "$SECRETS_DIR"

if [[ -f "$COMPOSE_DIR/.env" ]]; then
  set -o allexport
  # shellcheck disable=SC1091
  source "$COMPOSE_DIR/.env"
  set +o allexport
fi

INIT_OUTPUT="${INIT_OUTPUT:-$INIT_OUTPUT_DEFAULT}"
APPROLE_OUTPUT="${APPROLE_OUTPUT:-$APPROLE_OUTPUT_DEFAULT}"
ENABLE_DATABASE_ENGINE="${ENABLE_DATABASE_ENGINE:-true}"

vault_exec() {
  docker exec \
    -e VAULT_ADDR="https://127.0.0.1:8200" \
    -e VAULT_CACERT="/vault/config/certs/ca.crt" \
    "$@"
}

vault_exec_with_token() {
  local token="$1"
  shift
  docker exec \
    -e VAULT_ADDR="https://127.0.0.1:8200" \
    -e VAULT_CACERT="/vault/config/certs/ca.crt" \
    -e VAULT_TOKEN="$token" \
    "$@"
}

get_json_value() {
  local file="$1"
  local key="$2"
  python3 - <<PY
import json
with open("$file", "r", encoding="utf-8") as f:
    data = json.load(f)
value = data.get("$key", "")
if isinstance(value, list):
    print(value[0] if value else "")
else:
    print(value)
PY
}

is_initialized_node() {
  local node="$1"
  local output
  output=$(vault_exec "$node" vault status -format=json 2>/dev/null || true)
  printf '%s' "$output" | python3 - <<'PY'
import json, sys
try:
    data = json.load(sys.stdin)
except Exception:
    data = {}
print("true" if data.get("initialized") else "false")
PY
}

is_sealed() {
  local output
  output=$(vault_exec "$1" vault status -format=json 2>/dev/null || true)
  printf '%s' "$output" | python3 - <<'PY'
import json, sys
try:
    data = json.load(sys.stdin)
except Exception:
    data = {}
print("true" if data.get("sealed") else "false")
PY
}

wait_for_vault() {
  echo "Waiting for Vault to be ready..."
  for _ in {1..30}; do
    output=$(vault_exec vault-1 vault status -format=json 2>/dev/null || true)
    if [[ -n "$output" ]] && echo "$output" | grep -q '"initialized"'; then
      return 0
    fi
    sleep 2
  done
  echo "Vault did not become ready in time."
  exit 1
}

wait_for_vault

if [[ "$(is_initialized_node vault-1)" != "true" ]]; then
  echo "Initializing Vault..."
  vault_exec vault-1 vault operator init -format=json -key-shares=1 -key-threshold=1 > "$INIT_OUTPUT"
else
  echo "Vault already initialized."
  if [[ ! -f "$INIT_OUTPUT" ]]; then
    echo "Init output file missing at $INIT_OUTPUT. Aborting to avoid losing keys."
    exit 1
  fi
fi

UNSEAL_KEY="$(get_json_value "$INIT_OUTPUT" "unseal_keys_b64")"
ROOT_TOKEN="$(get_json_value "$INIT_OUTPUT" "root_token")"

if [[ -z "$UNSEAL_KEY" || -z "$ROOT_TOKEN" ]]; then
  echo "Missing unseal key or root token in $INIT_OUTPUT"
  exit 1
fi

echo "Unsealing vault-1 (if needed)..."
vault_exec vault-1 vault operator unseal "$UNSEAL_KEY" >/dev/null 2>&1 || true

if [[ "$(is_sealed "vault-1")" == "true" ]]; then
  echo "vault-1 is still sealed. Abort."
  exit 1
fi

# Ensure raft peers joined
PEERS=$(vault_exec_with_token "$ROOT_TOKEN" vault-1 vault operator raft list-peers -format=json 2>/dev/null || true)
if ! echo "$PEERS" | grep -q '"node_id":"vault-2"'; then
  if [[ "$(is_initialized_node vault-2)" == "true" ]]; then
    echo "vault-2 is already initialized but not in raft peers. Run: docker compose down -v, then retry."
    exit 1
  fi
  echo "Joining vault-2 to raft..."
  vault_exec vault-2 vault operator raft join -leader-ca-cert=/vault/config/certs/ca.crt https://vault-1:8200
fi
if ! echo "$PEERS" | grep -q '"node_id":"vault-3"'; then
  if [[ "$(is_initialized_node vault-3)" == "true" ]]; then
    echo "vault-3 is already initialized but not in raft peers. Run: docker compose down -v, then retry."
    exit 1
  fi
  echo "Joining vault-3 to raft..."
  vault_exec vault-3 vault operator raft join -leader-ca-cert=/vault/config/certs/ca.crt https://vault-1:8200
fi

echo "Unsealing vault-2 (if needed)..."
vault_exec vault-2 vault operator unseal "$UNSEAL_KEY" >/dev/null 2>&1 || true
echo "Unsealing vault-3 (if needed)..."
vault_exec vault-3 vault operator unseal "$UNSEAL_KEY" >/dev/null 2>&1 || true

# Recheck peers after join
vault_exec_with_token "$ROOT_TOKEN" vault-1 vault operator raft list-peers >/dev/null

# Enable audit
if ! vault_exec_with_token "$ROOT_TOKEN" vault-1 vault audit list | grep -q "file/"; then
  echo "Enabling audit device..."
  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault audit enable file file_path=/vault/audit/audit.log
fi

# Enable secrets engines
if ! vault_exec_with_token "$ROOT_TOKEN" vault-1 vault secrets list | grep -q "secret/"; then
  echo "Enabling KV v2 at secret/..."
  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault secrets enable -path=secret kv-v2
fi

if ! vault_exec_with_token "$ROOT_TOKEN" vault-1 vault secrets list | grep -q "transit/"; then
  echo "Enabling transit engine..."
  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault secrets enable transit
fi

# Policies
vault_exec_with_token "$ROOT_TOKEN" vault-1 vault policy write webapi /vault/config/policies/webapi.hcl
vault_exec_with_token "$ROOT_TOKEN" vault-1 vault policy write admin /vault/config/policies/admin.hcl

# AppRole auth
if ! vault_exec_with_token "$ROOT_TOKEN" vault-1 vault auth list | grep -q "approle/"; then
  echo "Enabling AppRole auth..."
  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault auth enable approle
fi

# Create/update role
vault_exec_with_token "$ROOT_TOKEN" vault-1 vault write auth/approle/role/webapi \
  token_policies=webapi token_ttl=1h token_max_ttl=4h secret_id_ttl=24h >/dev/null

ROLE_ID=$(vault_exec_with_token "$ROOT_TOKEN" vault-1 vault read -format=json auth/approle/role/webapi/role-id | python3 - <<'PY'
import json, sys
print(json.load(sys.stdin).get("data", {}).get("role_id", ""))
PY
)

SECRET_ID=$(vault_exec_with_token "$ROOT_TOKEN" vault-1 vault write -format=json -f auth/approle/role/webapi/secret-id | python3 - <<'PY'
import json, sys
print(json.load(sys.stdin).get("data", {}).get("secret_id", ""))
PY
)

cat > "$APPROLE_OUTPUT" <<EOF
{
  "role_id": "$ROLE_ID",
  "secret_id": "$SECRET_ID"
}
EOF

# Seed sample secret
vault_exec_with_token "$ROOT_TOKEN" vault-1 vault kv put secret/app-config \
  apiKey="demo-api-key" \
  featureFlag=true \
  message="hello-from-vault" >/dev/null

# Transit key
if ! vault_exec_with_token "$ROOT_TOKEN" vault-1 vault read -format=json transit/keys/webapi >/dev/null 2>&1; then
  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault write -f transit/keys/webapi >/dev/null
fi

# Optional database engine
if [[ "$ENABLE_DATABASE_ENGINE" == "true" ]]; then
  if ! vault_exec_with_token "$ROOT_TOKEN" vault-1 vault secrets list | grep -q "database/"; then
    echo "Enabling database engine..."
    vault_exec_with_token "$ROOT_TOKEN" vault-1 vault secrets enable database
  fi

  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault write database/config/postgres \
    plugin_name=postgresql-database-plugin \
    allowed_roles=webapi \
    connection_url="postgresql://{{username}}:{{password}}@postgres:5432/${POSTGRES_DB}?sslmode=disable" \
    username="${POSTGRES_USER}" \
    password="${POSTGRES_PASSWORD}" >/dev/null

  vault_exec_with_token "$ROOT_TOKEN" vault-1 vault write database/roles/webapi \
    db_name=postgres \
    default_ttl=1h \
    max_ttl=4h \
    creation_statements="CREATE ROLE \"{{name}}\" WITH LOGIN PASSWORD '{{password}}' VALID UNTIL '{{expiration}}'; GRANT CONNECT ON DATABASE ${POSTGRES_DB} TO \"{{name}}\"; GRANT USAGE ON SCHEMA public TO \"{{name}}\"; GRANT SELECT, INSERT ON ALL TABLES IN SCHEMA public TO \"{{name}}\";" >/dev/null
fi

echo "Bootstrap complete. AppRole written to $APPROLE_OUTPUT"
