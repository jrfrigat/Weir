# Weir on Kubernetes (kustomize)

Multi-replica deployment on a shared PostgreSQL or SQL Server control plane and Redis. The
data plane (port 8080) and the admin surface (port 8081) are separate Services, behind separate
Ingress hosts. Long-running streaming calls drain for up to 950 s.

## Prerequisites

- a PostgreSQL (used by the example) or SQL Server control-plane database; SQLite will not start
  with `Weir__HighAvailability=true`;
- Redis for the shared response cache and rate limiter (optional: remove
  `Weir__ResponseCache__Provider` and the Redis connection secret keys to run per-pod Memory cache
  and in-memory limiter);
- the target data database(s), e.g. `m2`;
- ingress-nginx with a TLS certificate for both hosts.

## 1. Secrets and settings

1. Copy `secret.example.yaml`, replace every value (JWT signing key >= 32 characters, control-plane
   and data connection strings, admin password, Redis), and apply it. Alternatively mount the
   Secret as files and use the `*_FILE` variables shown in `examples/secret-files.patch.yaml`.
2. Edit `configmap.yaml`:
   - `Weir__Network__TrustedProxies__0` - the pod/service CIDR of your ingress controller, so
     `X-Forwarded-For` and a forwarded client certificate are trusted;
   - `Weir__ResponseCache__Redis__Namespace` - a unique installation name hiding this cache from
     other deployments sharing Redis;
   - the admin username and data-connection provider (`m2` by default).
3. Edit `ingress.yaml`: hosts and TLS secret names.

## 2. Apply

```sh
kubectl apply -k deploy/k8s            # namespace, Deployment, Services, Ingress, PDB, NetworkPolicy
kubectl -n weir apply -f deploy/k8s/secret.example.yaml   # after editing a copy; pods start then
kubectl -n weir rollout status deployment/weir
kubectl -n weir get pods,svc,ingress
```

`secret.example.yaml` is deliberately not part of the kustomization: a later `kubectl apply -k`
must never reset your real secret to the placeholder values. To bump the image later, edit `images`
in `kustomization.yaml` (or run `kustomize edit set image ghcr.io/jrfrigat/weir=...`) and apply
again: `maxUnavailable: 0`, `maxSurge: 1` plus the readiness probe keep the data plane available
during the rolling update.

## 3. Import endpoint definitions (GitOps)

```sh
kubectl -n weir create configmap weir-import-script \
  --from-file=import-endpoints.sh=deploy/import-endpoints.sh
kubectl -n weir create configmap weir-endpoint-seed \
  --from-file=endpoints.json=weir/endpoints.seed.json
kubectl -n weir delete job weir-endpoint-import --ignore-not-found
kubectl apply -f deploy/k8s/examples/endpoint-import-job.yaml
kubectl -n weir wait --for=condition=complete job/weir-endpoint-import --timeout=120s
```

The script logs in through `/admin/api/auth/login` and posts the seed to
`/admin/api/endpoints/import`. Import is an idempotent upsert by id or by method + route; it does
NOT delete endpoints missing from the file. Every replica applies the change within
`Weir:ControlPlane:ReloadSeconds` (30 s in the ConfigMap). Runtime settings edited in the admin
panel reach every replica within the same interval, and API key revocations within the 30 s key
cache TTL.

## 4. Scaling and performance

- `examples/hpa.yaml` is an optional CPU-based HPA (2..10 replicas); read its comments first:
  connection pool size times replicas must stay below the database limit, memory limits assume
  the default in-memory budgets, and the built-in dashboard shows one replica's metrics.
- The response cache and rate limiter are shared through Redis (both secret keys in
  `secret.example.yaml`); the anti-stale eviction rides on the same 30 s reload tick.
- Cross-replica metrics/traces: set `OTEL_EXPORTER_OTLP_ENDPOINT` in the ConfigMap and let your
  collector/prometheus aggregate the `Weir` meter.
- Probes: liveness `/health/live` never touches the database; readiness `/health/ready` probes
  the control plane and data connections every 15 s.
- The admin dashboard hub (`/hubs/dashboard`) has no backplane: the admin Ingress uses cookie
  affinity so SignalR negotiate and the WebSocket land on the same replica.

## 5. Configuration reference

Restart-required settings (control-plane provider/connection, data connections, JWT, ports,
logging, Redis provider, plugin paths) are environment variables from the ConfigMap/Secret.
Runtime-tunable settings (limits, timeouts, compression, cache sizes, retention) live in the
control-plane Settings document and are edited on the admin **Settings** screen. See
`docs/en/deployment.md` and `docs/en/configuration.md`.
