# Weir on Docker Swarm

> [Русский](README.ru.md)

Multi-replica (HA) Weir stack on a shared PostgreSQL control plane and Redis. The stack publishes
only the endpoint API on port 8080; the admin surface on 8081 stays on the overlay network.

## Prerequisites

- a Docker Swarm cluster (`docker swarm init` on the manager);
- a PostgreSQL control-plane database, Redis and the target data database(s) (for example the `WeirDemo` sample database) reachable
  from the swarm nodes;
- a recent image, e.g. `ghcr.io/jrfrigat/weir:4.0.0` (override with `WEIR_IMAGE`).

## 1. Create the secrets

Secrets are files mounted at `/run/secrets/<name>`; Weir reads them through the `*_FILE`
environment variables. Trailing line breaks are trimmed.

```sh
printf '%s' 'replace-with-a-stable-secret-of-at-least-32-characters' | docker secret create weir_jwt_signing_key -
printf '%s' 'Host=weir-control-pg;Port=5432;Database=weir_control;Username=weir;Password=replace;SSL Mode=Prefer' | docker secret create weir_control_plane_connection -
printf '%s' 'Server=sqlserver;Database=WeirDemo;User Id=weir;Password=replace;TrustServerCertificate=True' | docker secret create weir_default_connection -
printf '%s' 'replace-with-a-strong-admin-password' | docker secret create weir_admin_password -
printf '%s' 'redis:6379' | docker secret create weir_redis_connection -
```

Update `Weir__Network__TrustedProxies__0` in `docker-stack.yml` to the network your reverse proxy
uses to reach the overlay network (needed for `X-Forwarded-For` and forwarded client certificates).

## 2. Deploy and check

```sh
WEIR_IMAGE=ghcr.io/jrfrigat/weir:4.0.0 docker stack deploy -c deploy/swarm/docker-stack.yml weir
docker stack services weir
docker service ps weir_weir
docker service logs --tail 50 weir_weir
```

The stack creates the attachable overlay network `weir_weir`. Port 8080 is published on every
swarm node. `update_config` rolls one task at a time with `start-first` and rolls back on failure.
`stop_grace_period: 950s` and `Weir__ShutdownTimeoutSeconds: "950"` let a stopped task drain
in-flight streaming calls instead of cutting them at Swarm's 10 s default.

```sh
# Health through the published data-plane port on any swarm node.
curl -fsS http://127.0.0.1:8080/health/live
curl -fsS http://127.0.0.1:8080/health/ready

# Admin health over the overlay network (8081 is not published).
docker run --rm --network weir_weir curlimages/curl:8.11.1 -fsS http://weir:8081/health/ready
```

`/health/live` checks the process. `/health/ready` is HTTP 503 `Unhealthy` when the control-plane
database is unreachable and HTTP 200 with a `Degraded` body when a data connection is unreachable
(Weir itself stays up and healthy).

## 3. Reach the admin surface

Port 8081 is not published. From a swarm node, join the stack network:

```sh
docker run --rm --network weir_weir curlimages/curl:8.11.1 -s http://weir:8081/health/ready
```

For the admin UI, either run a sticky reverse proxy (Traefik with a sticky cookie) in the same
network in front of `http://weir:8081`, or temporarily publish 8081 with a single-replica service.
Do not publish 8081 through the routing mesh without session affinity: SignalR negotiate and the
WebSocket connection are separate requests and would land on different tasks, and the built-in
dashboard shows the metrics of the task that owns the socket. For fleet-wide metrics use OTLP.

## 4. Import endpoint definitions (GitOps)

`deploy/import-endpoints.sh` logs in through `/admin/api/auth/login` and posts the seed to
`/admin/api/endpoints/import`. It accepts `ADMIN_PASSWORD_FILE`, so the admin password stays a
Swarm secret:

```sh
docker config create weir_import_script deploy/import-endpoints.sh
docker config create weir_endpoint_seed weir/endpoints.seed.json

docker service create --name weir-endpoint-import --restart-condition none \
  --network weir_weir \
  --secret weir_admin_password \
  --config source=weir_import_script,target=/scripts/import-endpoints.sh \
  --config source=weir_endpoint_seed,target=/seed/endpoints.json \
  -e ADMIN_URL=http://weir:8081 \
  -e ADMIN_USERNAME=admin \
  -e ADMIN_PASSWORD_FILE=/run/secrets/weir_admin_password \
  -e SEED_FILE=/seed/endpoints.json \
  curlimages/curl:8.11.1 sh /scripts/import-endpoints.sh

docker service logs -f weir-endpoint-import
docker service rm weir-endpoint-import
```

Import is an idempotent upsert by id or by method + route; endpoints missing from the file are NOT
deleted. Every task picks up the change within `Weir:ControlPlane:ReloadSeconds` (30 s). Runtime
settings edited in the admin panel reach every task within the same interval; API key revocations
take effect within the 30 s key-cache TTL.

## 5. Update and roll back

```sh
WEIR_IMAGE=ghcr.io/jrfrigat/weir:4.0.1 docker stack deploy -c deploy/swarm/docker-stack.yml weir
# or, without editing the stack file:
docker service update --image ghcr.io/jrfrigat/weir:4.0.1 weir_weir

# roll back the last update:
docker service rollback weir_weir
```

## 6. Troubleshooting

- **A task keeps restarting or is rejected**: `docker service ps weir_weir` shows the exit reason and
  `docker service logs --tail 100 weir_weir` shows the startup log. The usual cause is a missing or
  misnamed secret (`docker secret ls`; the files must be at `/run/secrets/<name>` exactly as the
  `*_FILE` variables name them) or a missing/too-short JWT signing key.
- **Healthcheck failing**: run the same check by hand against the published port or the overlay
  (`curl -fsS http://127.0.0.1:8080/health/live` or the overlay curl command above) and read
  `docker service logs weir_weir`; `/health/ready` returning `Degraded` with HTTP 200 means a data
  connection is unreachable while Weir itself is up.
- **Port 8080 does not answer from another node**: the routing mesh needs the swarm ports open between
  nodes (TCP/UDP 7946, UDP 4789 and the published port); check `docker service ps` that tasks are
  running on the expected nodes.
- **`http://weir:8081` is unreachable from outside the cluster**: that is deliberate - the admin port
  is not published. Use a one-off container on the `weir_weir` network or a sticky reverse proxy in
  the same network; publishing 8081 through the mesh without affinity breaks the SignalR dashboard
  hub.
- **Sign-in throttle behaves as shared or forwarded client certificates are ignored**: set
  `Weir__Network__TrustedProxies__0` in `docker-stack.yml` to the network your reverse proxy reaches
  the tasks from, then redeploy the stack.
- **Import service fails**: `docker service logs weir-endpoint-import`; a 401 means the
  `weir_admin_password` secret does not match the admin account, and a missing config means
  `weir_import_script` or `weir_endpoint_seed` was not created. Remove the service and create it
  again after fixing (`docker service rm weir-endpoint-import`).

## 7. Performance notes

- Scale with `docker service scale weir_weir=5`; remember each task has its own connection pool -
  pool size times tasks must stay below the database connection limit.
- Shared Redis keeps the response cache and the rate limiter consistent across tasks; the response
  cache eviction follows the 30 s reload tick.
- The built-in dashboard shows one task; export OTLP (`OTEL_EXPORTER_OTLP_ENDPOINT`) for fleet-wide
  metrics of the `Weir` meter.
