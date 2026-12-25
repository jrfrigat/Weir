# Weir on Kubernetes (kustomize)

> [Русский](README.ru.md)

Multi-replica deployment on a shared PostgreSQL or SQL Server control plane and Redis. The
data plane (port 8080) and the admin surface (port 8081) are separate Services, behind separate
Ingress hosts. Long-running streaming calls drain for up to 950 s.

## Prerequisites

- a PostgreSQL (used by the example) or SQL Server control-plane database; SQLite will not start
  with `Weir__HighAvailability=true`;
- Redis for the shared response cache and rate limiter (optional: remove
  `Weir__ResponseCache__Provider` and the Redis connection secret keys to run per-pod Memory cache
  and in-memory limiter);
- the target data database(s), for example the sample `WeirDemo` database from `samples/`;
- ingress-nginx with a TLS certificate for both hosts.

## 1. Secrets and settings

1. Copy `secret.example.yaml`, replace every value (JWT signing key >= 32 characters, control-plane
   and data connection strings, admin password, Redis), and apply it. Alternatively mount the
   Secret as files and use the `*_FILE` variables shown in `examples/secret-files.patch.yaml`:
   add the patch to `kustomization.yaml` before applying,

   ```yaml
   patches:
     - path: examples/secret-files.patch.yaml
   ```

   (or run `kustomize edit add patch --path examples/secret-files.patch.yaml`) and check the merge
   with `kubectl kustomize deploy/k8s`. The `*_FILE` variables override the `secretKeyRef` values,
   so the mounted files win.
2. Edit `configmap.yaml`:
   - `Weir__Network__TrustedProxies__0` - the pod/service CIDR of your ingress controller, so
     `X-Forwarded-For` and a forwarded client certificate are trusted;
   - `Weir__ResponseCache__Redis__Namespace` - a unique installation name hiding this cache from
     other deployments sharing Redis;
   - the admin username and data-connection provider (`default` in the example).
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

## 3. Verify

```sh
# Health through the data-plane ingress (or port-forward svc/weir-data 8080:8080 for a local look).
curl -fsS https://api.weir.example.com/health/live
curl -fsS https://api.weir.example.com/health/ready

# The admin UI and admin API over a local tunnel (or through the private admin host).
kubectl -n weir port-forward svc/weir-admin 8081:8081
# open http://localhost:8081, or:
curl -fsS -X POST http://localhost:8081/admin/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"admin","password":"<your-admin-password>"}'

# A data-plane call once an endpoint exists and an API key was issued on the Keys page.
curl -fsS -X POST https://api.weir.example.com/api/<route> \
  -H 'X-Api-Key: wk_live_...' -H 'Content-Type: application/json' \
  -d '{"order_date":"2026-12-25"}'
```

`/health/live` is the process check. `/health/ready` is HTTP 503 `Unhealthy` when the control-plane
store cannot be reached, and HTTP 200 with a `Degraded` body when a data connection is unreachable
(Weir itself is up, so the pod stays Ready by design).

## 4. Import endpoint definitions (GitOps)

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

## 5. Scaling and performance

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

## 6. Troubleshooting

- **Pod in `ContainerCreating` / `Pending`**: the `weir-secrets` Secret is missing, or a key it
  references is absent (`kubectl -n weir describe pod -l app.kubernetes.io/name=weir`). Apply the
  edited Secret from step 2; check with `kubectl -n weir get secret weir-secrets -o jsonpath='{.data}'`.
- **Pod running but not Ready, rollout stuck**: `kubectl -n weir describe pod` and
  `kubectl -n weir logs deployment/weir --tail=100`. A `CrashLoopBackOff` at startup usually names the
  cause in the log: JWT signing key missing or shorter than 32 characters in Production, a malformed
  connection string, `HighAvailability=true` with the SQLite provider, or a malformed
  `TrustedProxies` CIDR. Readiness HTTP 503 (`Unhealthy`) means the control-plane database is
  unreachable from the pod; a `Degraded` body with HTTP 200 means only a data connection is down.
- **404 or 502 from the Ingress**: the host in `ingress.yaml` does not match the URL, the TLS secret
  is missing, or the controller cannot reach the backend - check that the ingress namespace label
  matches the NetworkPolicy (`kubernetes.io/metadata.name: ingress-nginx`) and that
  `Weir__Network__TrustedProxies__0` lists the controller pod CIDR.
- **Admin UI loads but the dashboard never connects**: cookie affinity is not active on the admin
  Ingress, or the controller does not pass the WebSocket upgrade; the dashboard is per replica.
- **Import Job fails**: `kubectl -n weir logs job/weir-endpoint-import`. A 401 means the admin
  password in `weir-secrets` does not match the account; a missing ConfigMap means
  `weir-import-script` or `weir-endpoint-seed` was not created from step 4; a validation error in
  the response body names the offending endpoint. Delete and re-apply the Job after a fix
  (`kubectl -n weir delete job weir-endpoint-import`).
- **`kubectl port-forward`**: if the local port is busy, map another one, e.g.
  `kubectl -n weir port-forward svc/weir-admin 18081:8081`.

## 7. Configuration reference

Restart-required settings (control-plane provider/connection, data connections, JWT, ports,
logging, Redis provider, plugin paths) are environment variables from the ConfigMap/Secret.
Runtime-tunable settings (limits, timeouts, compression, cache sizes, retention) live in the
control-plane Settings document and are edited on the admin **Settings** screen. See
`docs/en/deployment.md` and `docs/en/configuration.md`.
