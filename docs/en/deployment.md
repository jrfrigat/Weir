# Weir - Deployment

> [Русский](../ru/deployment.md) - [Configuration](configuration.md) - [Getting Started](getting-started.md)

Weir is a single deployable: one ASP.NET Core host that serves the JSON API and the Blazor WASM
admin PWA. The two surfaces can sit on one port, or on two with `Weir:Ports` - the docker-compose file
in this repository splits them. It targets .NET 11.

## Docker image

A multi-stage `build/Dockerfile` builds the whole app on the .NET 11 SDK image and runs it on the
`aspnet:11.0` runtime. The publish step also bundles the WASM admin as static assets.

### Published image (GHCR)

Each release (a pushed `v*` tag) publishes the host image to the GitHub Container Registry, tagged with
the version and `latest`. Pull it instead of building:

```sh
docker pull ghcr.io/jrfrigat/weir:latest        # or a pinned ghcr.io/jrfrigat/weir:X.Y.Z
docker run -p 8080:8080 -p 8081:8081 \
  -e Weir__DataConnections__default__ConnectionString="Server=...;Database=...;User Id=...;Password=...;TrustServerCertificate=True" \
  -e Weir__Admin__Username=admin -e Weir__Admin__Password=a-strong-password \
  -e Weir__Jwt__SigningKey=a-stable-secret \
  -e Weir__Ports__DataPlanePort=8080 -e Weir__Ports__AdminPort=8081 \
  ghcr.io/jrfrigat/weir:latest
```

Pin a version tag in production; `latest` is a moving target. To build the image yourself instead:

```sh
docker build -f build/Dockerfile -t weir:latest .
docker run -p 8080:8080 -p 8081:8081 \
  -e Weir__DataConnections__default__ConnectionString="Server=...;Database=...;User Id=...;Password=...;TrustServerCertificate=True" \
  -e Weir__Admin__Username=admin -e Weir__Admin__Password=a-strong-password \
  -e Weir__Jwt__SigningKey=a-stable-secret \
  -e Weir__Ports__DataPlanePort=8080 -e Weir__Ports__AdminPort=8081 \
  weir:latest
# Endpoint API:   http://localhost:8080
# Admin console:  http://localhost:8081   (publish this one privately)
```

The container listens on 8080 (the endpoint API) and 8081 (the admin console) when the ports are set as
in the examples above - the compose file in this repository does exactly that. Without `Weir:Ports` it
listens only on 8080. Mount a volume for the SQLite control-plane if you want its
metadata (endpoints, keys, scopes, admins, audit, settings) to persist across container recreation,
and point `Weir__ControlPlane__ConnectionString` at it, e.g. `Data Source=/data/weir-control.db` with
a volume mounted at `/data`.

The image runs as the non-root `app` user (uid 1654) and ships `/data` owned by that user, so a fresh
named volume mounted at `/data` is writable. A volume created by an older image that ran as root keeps
its root-owned database files and must be re-owned once before the new image can write SQLite:

```sh
docker run --rm --user root -v weir_weir-data:/data --entrypoint chown weir:latest -R 1654:1654 /data
```

Use your image reference instead of `weir:latest` (for example `ghcr.io/jrfrigat/weir:latest`) and the
actual volume name from `docker volume ls` if your Compose project directory is not `weir`. Without this
step startup fails with `SQLite Error 8: 'attempt to write a readonly database'`; Weir now names the
database path and this one-time command in the error. `run-docker-compose.bat` and the Compose flow
below run the same one-shot `chown` automatically.

Weir writes rolling log files to `Weir:Logging:Directory` (default `logs`, relative to the content
root). Mount a volume there, or set the directory to a mounted path, if you want logs to survive
container recreation; otherwise ship them to your platform's log pipeline via the console sink.

## docker-compose

`docker-compose.yml` is a template that runs the Weir host and connects to an **external** SQL Server
that you provide. Machine-specific settings - the target connection string, admin credentials and the
JWT signing key - live in `docker-compose.override.yml`, which Compose merges automatically. That
override file is git-ignored; edit it with your values.

```sh
docker compose up -d --build
# Windows: run-docker-compose.bat
# Endpoint API:   http://localhost:8080
# Admin console:  http://localhost:8081   (keep this one private)
```

The control-plane SQLite is persisted in the `weir-data` volume. `run-docker-compose.bat` builds the
image, re-owns `/data` inside that volume for uid 1654 (which also repairs a volume created by an older
root-run image), and then starts the service. If you call `docker compose up` directly on an existing
volume from an older root-run image, run the one-time `chown` command from the image section first.

> `Trusted_Connection=True` (Windows Integrated Authentication) does not work from inside a Linux
> container - the container has no Windows identity. To reach SQL Server from the container, use SQL
> authentication (`User Id` / `Password`) in the connection string, or run the host directly on
> Windows with `dotnet run --project src/Weir.Host`, where Trusted_Connection works as-is.

## Configuration

Supply settings via environment variables (see [Configuration](configuration.md)). At minimum set a
target `Weir:DataConnections:{name}:ConnectionString`, a strong `Weir:Admin:Password`, and a stable
`Weir:Jwt:SigningKey`.

## Behind a reverse proxy / TLS

Serve Weir behind a reverse proxy that terminates TLS. The admin UI and admin API share the host
origin, so no CORS configuration is required. Leave `Weir:Security:RequireHttps` off when the proxy
does TLS (its default). Weir sends HSTS and hardening headers itself.

**Name the proxy, or the sign-in throttle protects nothing.** The socket Weir sees belongs to the
proxy, not the caller, and the throttle keys on the caller's address (as does the security log). Left
unset, every admin in the world shares one bucket: five bad passwords from an anonymous caller lock
everyone out for `Weir:Admin:LockoutMinutes`, repeatable indefinitely, and brute force is barely
slowed because all attackers share the bucket too. List the proxies you run:

```json
{
  "Weir": {
    "Network": {
      "TrustedProxies": [ "10.0.0.0/8", "172.18.0.5" ],
      "ForwardLimit": 1
    }
  }
}
```

Entries are single addresses or CIDR networks, and a malformed one fails startup rather than quietly
leaving the throttle keyed on the proxy. `ForwardLimit` is how many hops to walk back through
`X-Forwarded-For`; 1 matches a single proxy. Raise it only for a real chain of proxies you trust end
to end - each extra hop is one more entry a caller could have forged if it is not.

Weir ignores `X-Forwarded-For` until this is set, and that default is deliberate: the header is
caller-supplied, so honouring it from an untrusted source is worse than ignoring it - an attacker
would put a fresh address in every request and never be throttled at all. Only list proxies you
control.

Setting it also forwards the scheme, which is what lets `Weir:Security:RequireHttps` work behind a
TLS-terminating proxy (without it the proxy's plain-HTTP hop to Weir redirects forever) and keeps
`https://` in the generated OpenAPI server URL.

### Streaming through the proxy

A streamed response (see [Response delivery](endpoints.md#response-delivery)) is only as prompt as the
slowest hop that holds it. Measured with nginx 1.29 in front of Weir and a SQL Server procedure that
sends four batches a second apart:

| nginx configuration | Result |
| :-- | :-- |
| Defaults (`proxy_buffering on`, HTTP/1.0 upstream) | Streams: each batch arrives in its own second. |
| Nginx Proxy Manager style (HTTP/1.1, `gzip on`, `Accept-Encoding` stripped) | Streams. |
| `gzip on` with `gzip_types application/json` | Held the whole body to the end - until Weir started sending `X-Accel-Buffering: no`. |
| `proxy_read_timeout` shorter than a pause in the procedure | Cut off mid-body. |

So nginx's proxy buffering is not the problem it is often assumed to be: it passes chunks on as they
arrive. Weir still sends `X-Accel-Buffering: no` on every streamed response - never on a buffered or
cached one - because nginx's gzip filter does hold a response until it is unbuffered, and the header is
what unbuffers it without touching the proxy's config. Behind nginx:

- Keep `proxy_read_timeout` above the longest silence a streaming endpoint can have - the longest pause
  inside a procedure, and before the first row. It is 60s by default (90s in Nginx Proxy Manager), and
  it times the gap between two reads, not the whole response. Weir's own limit is
  `RequestTimeoutSeconds`.
- Do not add `proxy_ignore_headers X-Accel-Buffering`, or the header stops helping.
- `proxy_http_version 1.1` keeps connections to Weir alive; streaming works on 1.0 too.
- Nginx Proxy Manager sends `Accept-Encoding ""` to the upstream, so Weir never compresses behind it and
  nginx compresses only `text/html` by default. To compress JSON, either let it through
  (`proxy_set_header Accept-Encoding $http_accept_encoding;` in the host's custom configuration), or
  enable `gzip_types application/json` in nginx - both stream.

Any other proxy, CDN or API gateway has the same three levers: whether it buffers, whether it
compresses by buffering, and how long it waits between chunks. Check yours with the sample client's
`stream` command, once against Weir directly and once through the proxy
([samples/README.md](../../samples/README.md#streaming-check)).

### Forwarding a client certificate

When the proxy terminates TLS, the client certificate is presented to the proxy, not to Weir - so the
proxy has to pass it on. With nginx, ask for one and forward it:

```nginx
server {
    listen 443 ssl;

    ssl_client_certificate /etc/nginx/certs/client-ca.pem;
    # "optional" lets a caller without a certificate still reach Weir, which is what you want when
    # only some keys require one. Use "on" to refuse at the handshake instead.
    ssl_verify_client optional;

    location / {
        proxy_pass http://weir:8080;
        proxy_set_header X-Client-Cert $ssl_client_escaped_cert;
    }
}
```

Then point Weir at that header, and name the proxy:

```json
{
  "Weir": {
    "Mtls": { "Mode": "Allow", "ForwardedCertificateHeader": "X-Client-Cert" },
    "Network": { "TrustedProxies": [ "172.18.0.5" ] }
  }
}
```

`$ssl_client_escaped_cert` is a percent-encoded PEM. Weir accepts that, a plain PEM, and bare base64
with the armour stripped, so another proxy's spelling of the same thing works without translation.

The header is believed **only** from an address in `Weir:Network:TrustedProxies`. From anywhere else
it is ignored and logged: it is caller input, and accepting it from an untrusted peer would let
anyone forge a client certificate with one header. Weir refuses to start if the header is configured
while no trusted proxies are, because nothing could ever be believed.

Note that `ssl_verify_client on` makes the handshake itself refuse a caller without a certificate -
including a browser opening the admin dashboard through the same server block. Split the surfaces
(below) before turning it on, or leave it `optional` and let the per-key policy decide.

## Splitting the two surfaces onto separate ports

One port carries everything by default: the endpoint API, the admin API, the dashboard hub, the admin
PWA and health. That is fine behind a proxy that publishes the whole origin, but it also means
"publish the API" and "publish the admin console" cannot be two different decisions - an operator who
wants the console reachable for themselves has to expose it to the internet with it.

`Weir:Ports` separates them (every key is described in
[Configuration](configuration.md#weirports)):

```json
{
  "Weir": {
    "Ports": { "AdminPort": 8081, "DataPlanePort": 8080 }
  }
}
```

**The `docker-compose.yml` in this repository ships exactly that**: a `docker compose up` publishes
both ports and sets both values, so the API answers on 8080 and the admin console on 8081.

```yaml
services:
  weir:
    ports:
      - "8080:8080"   # the endpoint API: publish this one
      - "8081:8081"   # the admin console: keep this one private
    environment:
      Weir__Ports__DataPlanePort: 8080
      Weir__Ports__AdminPort: 8081
```

Point the proxy at port 8080 only - the way an nginx proxy manager setup gives its own admin UI and
its published applications separate ports - and reach 8081 over a VPN, a private network or a
port-forward. The console is one origin: the PWA it serves and the admin API it calls sit on the same
port, so it needs no extra CORS configuration.

What to know:

- **The default is one port, unchanged.** With no `Weir:Ports` value the host listens where
  `ASPNETCORE_URLS` says and serves every surface there, so an existing deployment needs no change -
  the compose file in this repository is what opts in.
- **Setting a port makes Weir bind both listeners itself**, so `ASPNETCORE_URLS` stops applying and
  the surface without a port keeps `Weir:Ports:MainPort` (the port read from those URLs, then 8080).
  The start logs both ports and says that the variable is ignored.
- **Health follows both.** `/health`, `/health/live` and `/health/ready` answer on either port, so a
  Kubernetes probe keeps working whichever of the two it names.
- **A request of the wrong surface gets 404**, decided by the port it arrived on and not by the
  `Host` header a client supplies - so no caller can talk its way onto the admin surface.
- **gRPC over cleartext still needs its own port** (see [Transports](transports.md#grpc)): the
  data-plane port carries HTTP and the WebSocket door, and a dedicated gRPC listener stays reachable
  on the data-plane side of the split.
- **TLS is terminated at the proxy.** The listeners Weir binds for the split are plain HTTP, which is
  how Weir is deployed anyway.

Two containers instead of two ports is possible - each with its own port published - but it is not
required, and it changes nothing about what each surface is allowed to answer.

## Health probes

- `/health/live` - liveness (process is up; no dependency checks). Safe for a Kubernetes liveness
  probe - a downstream database blip will not restart the pod.
- `/health/ready` - readiness (control plane reachable, data connections probed).
- `/health` - the aggregate, for humans and simple setups.

Point automated probes at `/health/live` and `/health/ready`. The aggregate `/health` runs the same
checks as `/health/ready`, and the control-plane check reads the store on every call. Like the rest of
the health surface it is unauthenticated and sits behind no rate limiter, so a high-frequency probe
against it is a high-frequency load on the control-plane database - use it for a manual look, not for a
probe loop. The same applies to the probe interval on `/health/ready`, which is also a control-plane
query.

## High availability

Run several instances behind a load balancer:

- Point every instance at one shared control plane (`Weir:ControlPlane:Provider=Postgres` or `SqlServer`). The SQLite
  control plane is single-node; do not run several instances against per-node SQLite files.
- Set `Weir:HighAvailability=true` on every instance. This is an assertion that the deployment is
  multi-instance: the host then refuses to start on the SQLite control plane (which would give each node
  a divergent, private copy of the metadata) and requires a shared PostgreSQL or SQL Server control plane instead.
- Set a stable `Weir:Jwt:SigningKey` on every instance (required in Production) so a token issued by
  one instance is accepted by the others. The refresh-token store is in the shared control plane, so a
  session renews and revokes consistently across instances.
- Set `Weir:ControlPlane:ReloadSeconds` (e.g. `30`) so metadata changes made on one instance reach
  the others. The same tick re-reads the runtime settings document, so settings edited on one instance
  reach the rest within the interval too (the instance that served the `PUT` applies them at once).
  This is also what carries cache eviction between them: on each reload an instance drops
  the cached responses of every route whose definition changed, so the interval you set here is the
  longest an edit made elsewhere can still be answered from an old body. Leaving it at zero in a
  multi-instance deployment means edits never reach the other instances at all.
- Set `Weir:RateLimit:RedisConnectionString` so the per-API-key rate limit is shared across instances.
  Without it the in-memory limiter enforces the limit per instance, so the effective limit is N x the
  configured value in an N-instance deployment.
- The response cache is per-instance (in-memory), so a cache miss on one instance is independent of
  the others: that part only costs hit ratio. Eviction is the part that matters, and it is shared. The
  instance that serves an edit or a purge evicts at once; every other instance evicts on its next
  catalog reload, so `ReloadSeconds` bounds the staleness rather than the TTL. That covers an explicit
  purge too (the admin **Purge cache** action and `POST /admin/api/cache/purge`), which is recorded in
  the control plane precisely because it changes no metadata for the reload to notice otherwise - so
  one call through the load balancer purges the fleet.
- API key changes need no reload interval: a key created on one instance works on the others at
  once (unknown hashes are not cached), while a revoked or modified key takes effect on the others
  within the 30 s key cache TTL.

### Cross-instance metrics

The built-in metrics dashboard (the admin **Dashboard**, backed by the in-memory aggregator) reports the
metrics of the single instance that served the request; it is intentionally infrastructure-free and is
not aggregated across instances. For a fleet-wide view, export OpenTelemetry to a metrics backend:
every instance emits the same `Weir` meter (and, for PostgreSQL, the `Npgsql` connection-pool meter), so
set `OTEL_EXPORTER_OTLP_ENDPOINT` and let Prometheus / the OTLP backend aggregate across instances (sum
counters, merge histograms for true fleet-wide percentiles). In an HA deployment that external backend is
the source of truth for cross-instance metrics; the per-instance dashboard is a convenience for a single
node.

## Kubernetes

`deploy/k8s` holds a kustomize deployment for multi-replica operation on a shared PostgreSQL or SQL
Server control plane and Redis: namespace, ServiceAccount, ConfigMap, example Secret, Deployment
(3 replicas), separate data-plane and admin Services, two nginx Ingresses, PDB, NetworkPolicy, plus
optional examples (HPA, endpoint-import Job, `*_FILE` secret mount patch). `deploy/k8s/README.md` is
the step-by-step runbook (Russian: [`deploy/k8s/README.ru.md`](../../deploy/k8s/README.ru.md)); the
essentials:

```sh
kubectl apply -k deploy/k8s
kubectl -n weir apply -f deploy/k8s/secret.example.yaml   # after editing a copy
kubectl -n weir port-forward svc/weir-admin 8081:8081     # admin UI at http://localhost:8081

# GitOps endpoint import: create the two ConfigMaps (deploy/k8s/README.md), then run the Job.
kubectl -n weir create configmap weir-import-script --from-file=import-endpoints.sh=deploy/import-endpoints.sh
kubectl -n weir create configmap weir-endpoint-seed --from-file=endpoints.json=weir/endpoints.seed.json
kubectl apply -f deploy/k8s/examples/endpoint-import-job.yaml
```


- **Secrets.** Keep the Secret out of the kustomization so a later `kubectl apply -k` never resets it
  to placeholder values. The Deployment consumes it through `secretKeyRef`;
  `examples/secret-files.patch.yaml` shows the mounted-file + `*_FILE` variant. Connection strings
  and the JWT key never belong in the ConfigMap.
- **Settings.** Restart-required values (control plane, data connections, JWT, ports, logging, Redis
  provider, plugin paths) are environment variables from the ConfigMap/Secret. Runtime-tunable values
  (limits, timeouts, compression, cache sizes, retention) live in the control-plane Settings document
  and are edited on the admin **Settings** screen. Every replica re-reads that document on the
  `ReloadSeconds` tick (30 s in the ConfigMap), so a change made on one pod applies on all of them
  within the interval; the pod that served the `PUT` applies it at once.
- **Endpoints and keys.** Edit endpoints in the admin UI/API on any replica and the rest pick the
  change up within `ReloadSeconds`; cache eviction for changed routes rides the same tick. A key
  created on one pod works on the others immediately (unknown hashes are not cached); a revoked or
  modified key takes effect within the 30 s key cache TTL. For GitOps, run
  `examples/endpoint-import-job.yaml` with `deploy/import-endpoints.sh`: import is an idempotent
  upsert by id or by method + route and never deletes endpoints missing from the file.
- **Probes and drain.** `startupProbe` checks `/health/live`; `readinessProbe` checks `/health/ready`
  (control plane and data connections, period 15 s); `livenessProbe` checks `/health/live` (no
  database). `terminationGracePeriodSeconds` is 950, `preStop` sleeps 10 s and
  `Weir__ShutdownTimeoutSeconds=950` lets in-flight streaming calls (up to
  `RequestTimeoutSeconds=900`) finish on SIGTERM instead of being cut at the host's 30 s default.
  The container runs as the non-root `app` user (uid 1654) with a read-only root filesystem and
  emptyDir mounts at `/tmp` and `/home/app/.aspnet`.
- **Ingress and proxies.** List the ingress-controller pod CIDR in `Weir:Network:TrustedProxies` so
  the sign-in throttle, `X-Forwarded-*` and a forwarded client certificate see the real caller. Both
  Ingress resources keep proxy read/send timeouts above the longest procedure pause and the body
  size above Weir's 32 MiB import ceiling. The admin Ingress sets cookie affinity because the
  SignalR dashboard hub has no backplane: negotiate and the WebSocket must land on the same replica.
  The built-in dashboard shows the metrics of the replica that owns the socket; use OTLP for a
  fleet-wide view.
- **Scaling and performance.** Keep pool size times replicas below the database connection limit;
  the response cache and rate limiter are shared through Redis (drop the Redis provider and secret
  keys to run per-pod Memory cache and the in-memory limiter). `examples/hpa.yaml` is a starting
  point, not a promise - read its comments first.
- **Update and rollback.** Change the image tag in `kustomization.yaml` (or
  `kustomize edit set image ghcr.io/jrfrigat/weir=...`) and `kubectl apply -k deploy/k8s`;
  `maxUnavailable: 0`, `maxSurge: 1` and the readiness probe keep the data plane up.
  `kubectl rollout undo deployment/weir` rolls back.

## Docker Swarm

`deploy/swarm/docker-stack.yml` is a compose v3.8 stack for `docker stack deploy`; the full runbook
is `deploy/swarm/README.md` (Russian: [`deploy/swarm/README.ru.md`](../../deploy/swarm/README.ru.md)).
The essentials:

```sh
printf '%s' 'replace-with-a-stable-secret-of-at-least-32-characters' | docker secret create weir_jwt_signing_key -
# ... the remaining secrets (control plane, data connection, admin password, Redis) are listed in the runbook
docker stack deploy -c deploy/swarm/docker-stack.yml weir
docker stack services weir
docker run --rm --network weir_weir curlimages/curl:8.11.1 -fsS http://weir:8081/health/ready
```


- Create the external secrets with `docker secret create` first (JWT key, control-plane and data
  connection strings, admin password, Redis connection string). Swarm secrets are files under
  `/run/secrets`; Weir reads them through the `*_FILE` variables shown in the stack file (read once
  at startup, trailing line breaks trimmed).
- Only the data plane (8080) is published through the routing mesh. The admin surface (8081) stays
  on the attachable overlay network `weir_weir`: reach it with a one-off container or a sticky
  reverse proxy. Do not publish 8081 through the mesh without affinity - SignalR negotiate and the
  WebSocket are separate connections and may land on different tasks, and the dashboard is per task.
- `update_config` rolls one task at a time with `start-first` and rolls back on failure;
  `rollback_config` and `docker service rollback` cover manual rollbacks; `stop_grace_period: 950s`
  plus `Weir__ShutdownTimeoutSeconds=950` drain long streaming calls.
- Endpoint and settings changes propagate like on Kubernetes: shared control plane, `ReloadSeconds`
  for the catalog and runtime settings, 30 s key cache TTL for revocations. Import a seed with a
  one-off service running `deploy/import-endpoints.sh` and `ADMIN_PASSWORD_FILE` pointing at a swarm
  secret (`deploy/swarm/README.md` has the command).
- Performance notes mirror Kubernetes: connection pools per task, shared Redis cache and rate
  limiter, OTLP for fleet-wide metrics.

## Notes

- Startup runs the control-plane migrations, bootstraps the admin (if configured and none exists),
  and loads the endpoint catalog. It does not require the target database to be reachable at startup;
  data connections are used lazily on endpoint calls.
