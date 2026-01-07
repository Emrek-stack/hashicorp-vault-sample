#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
VAULT_CERT_DIR="$ROOT_DIR/vault/certs"
NGINX_CERT_DIR="$ROOT_DIR/nginx/certs"

mkdir -p "$VAULT_CERT_DIR" "$NGINX_CERT_DIR"

if [[ ! -f "$VAULT_CERT_DIR/ca.key" || ! -f "$VAULT_CERT_DIR/ca.crt" || ! -f "$VAULT_CERT_DIR/vault.key" || ! -f "$VAULT_CERT_DIR/vault.crt" ]]; then
  rm -f "$VAULT_CERT_DIR/ca.srl" "$VAULT_CERT_DIR/vault.csr" "$VAULT_CERT_DIR/openssl.cnf"

  openssl req -x509 -newkey rsa:4096 -sha256 -days 365 \
    -nodes -keyout "$VAULT_CERT_DIR/ca.key" -out "$VAULT_CERT_DIR/ca.crt" \
    -subj "/C=US/ST=Local/L=Local/O=VaultDemo/CN=vault-demo-ca" \
    -addext "basicConstraints=CA:TRUE" \
    -addext "keyUsage=keyCertSign,cRLSign"

  cat > "$VAULT_CERT_DIR/openssl.cnf" <<'EOF'
[ req ]
default_bits       = 4096
distinguished_name = req_distinguished_name
req_extensions     = req_ext
prompt             = no

[ req_distinguished_name ]
C  = US
ST = Local
L  = Local
O  = VaultDemo
CN = vault.local

[ req_ext ]
subjectAltName = @alt_names

[ alt_names ]
DNS.1 = vault-1
DNS.2 = vault-2
DNS.3 = vault-3
DNS.4 = vault
DNS.5 = localhost
IP.1 = 127.0.0.1
EOF

  openssl req -new -newkey rsa:4096 -sha256 -nodes \
    -keyout "$VAULT_CERT_DIR/vault.key" \
    -out "$VAULT_CERT_DIR/vault.csr" \
    -config "$VAULT_CERT_DIR/openssl.cnf"

  openssl x509 -req -sha256 -days 365 \
    -in "$VAULT_CERT_DIR/vault.csr" \
    -CA "$VAULT_CERT_DIR/ca.crt" \
    -CAkey "$VAULT_CERT_DIR/ca.key" \
    -CAcreateserial \
    -out "$VAULT_CERT_DIR/vault.crt" \
    -extfile "$VAULT_CERT_DIR/openssl.cnf" \
    -extensions req_ext

  rm -f "$VAULT_CERT_DIR/openssl.cnf" "$VAULT_CERT_DIR/vault.csr"
  echo "Generated Vault CA and TLS certs at $VAULT_CERT_DIR"
else
  echo "Vault TLS certs already exist, skipping."
fi

if [[ ! -f "$NGINX_CERT_DIR/nginx.key" || ! -f "$NGINX_CERT_DIR/nginx.crt" ]]; then
  cat > "$NGINX_CERT_DIR/openssl.cnf" <<'EOF'
[ req ]
default_bits       = 4096
distinguished_name = req_distinguished_name
req_extensions     = req_ext
x509_extensions    = req_ext
prompt             = no

[ req_distinguished_name ]
C  = US
ST = Local
L  = Local
O  = VaultDemo
CN = localhost

[ req_ext ]
subjectAltName = @alt_names

[ alt_names ]
DNS.1 = localhost
IP.1 = 127.0.0.1
EOF

  openssl req -x509 -newkey rsa:4096 -sha256 -days 365 \
    -nodes -keyout "$NGINX_CERT_DIR/nginx.key" -out "$NGINX_CERT_DIR/nginx.crt" \
    -config "$NGINX_CERT_DIR/openssl.cnf"

  rm -f "$NGINX_CERT_DIR/openssl.cnf"
  echo "Generated Nginx TLS certs at $NGINX_CERT_DIR"
else
  echo "Nginx TLS certs already exist, skipping."
fi
