ui = true

listener "tcp" {
  address = "0.0.0.0:8200"
  cluster_address = "0.0.0.0:8201"
  tls_cert_file = "/vault/config/certs/vault.crt"
  tls_key_file  = "/vault/config/certs/vault.key"
}

storage "raft" {
  path    = "/vault/data"
  node_id = "vault-2"

  retry_join {
    leader_api_addr = "https://vault-1:8200"
    leader_ca_cert_file = "/vault/config/certs/ca.crt"
  }
}

api_addr = "https://vault-2:8200"
cluster_addr = "https://vault-2:8201"

telemetry {
  disable_hostname = true
  prometheus_retention_time = "30s"
}

log_level = "info"
