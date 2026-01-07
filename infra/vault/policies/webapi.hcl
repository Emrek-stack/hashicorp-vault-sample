# Web API least-privilege policy
path "secret/data/app-config" {
  capabilities = ["read", "create", "update"]
}

path "secret/metadata/app-config" {
  capabilities = ["read"]
}

path "auth/token/renew-self" {
  capabilities = ["update"]
}

path "sys/health" {
  capabilities = ["read"]
}

# Optional transit usage (if enabled)
path "transit/encrypt/webapi" {
  capabilities = ["update"]
}
path "transit/decrypt/webapi" {
  capabilities = ["update"]
}

# Optional database creds
path "database/creds/webapi" {
  capabilities = ["read"]
}
