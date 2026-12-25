# Weir в Docker Swarm

> [English](README.md)

Multi-replica (HA) стек Weir на общей БД control plane PostgreSQL и Redis. Стек публикует только
endpoint API на порту 8080; admin-поверхность на 8081 остается в overlay-сети.

## Предусловия

- кластер Docker Swarm (`docker swarm init` на менеджере);
- БД control plane PostgreSQL, Redis и целевые базы данных (например, тестовая `WeirDemo`), доступные с узлов
  swarm;
- свежий образ, например `ghcr.io/jrfrigat/weir:4.0.0` (переопределяется через `WEIR_IMAGE`).

## 1. Создание секретов

Секреты - это файлы, смонтированные в `/run/secrets/<name>`; Weir читает их через переменные
окружения `*_FILE`. Завершающие переводы строки обрезаются.

```sh
printf '%s' 'replace-with-a-stable-secret-of-at-least-32-characters' | docker secret create weir_jwt_signing_key -
printf '%s' 'Host=weir-control-pg;Port=5432;Database=weir_control;Username=weir;Password=replace;SSL Mode=Prefer' | docker secret create weir_control_plane_connection -
printf '%s' 'Server=sqlserver;Database=WeirDemo;User Id=weir;Password=replace;TrustServerCertificate=True' | docker secret create weir_default_connection -
printf '%s' 'replace-with-a-strong-admin-password' | docker secret create weir_admin_password -
printf '%s' 'redis:6379' | docker secret create weir_redis_connection -
```

Обновите `Weir__Network__TrustedProxies__0` в `docker-stack.yml`: укажите сеть, из которой ваш
reverse proxy обращается к overlay-сети (нужно для `X-Forwarded-For` и проброшенных клиентских
сертификатов).

## 2. Деплой и проверка

```sh
WEIR_IMAGE=ghcr.io/jrfrigat/weir:4.0.0 docker stack deploy -c deploy/swarm/docker-stack.yml weir
docker stack services weir
docker service ps weir_weir
docker service logs --tail 50 weir_weir
```

Стек создаёт attachable overlay-сеть `weir_weir`. Порт 8080 опубликован на каждом узле swarm.
`update_config` обновляет задачи по одной в режиме `start-first` и откатывает при сбое.
`stop_grace_period: 950s` и `Weir__ShutdownTimeoutSeconds: "950"` дают остановленной задаче
дренировать активные стриминговые вызовы вместо обрыва на 10-секундном дефолте Swarm.

```sh
# Health через опубликованный data-plane порт на любом узле swarm.
curl -fsS http://127.0.0.1:8080/health/live
curl -fsS http://127.0.0.1:8080/health/ready

# Admin health через overlay-сеть (8081 не опубликован).
docker run --rm --network weir_weir curlimages/curl:8.11.1 -fsS http://weir:8081/health/ready
```

`/health/live` проверяет процесс. `/health/ready` отвечает HTTP 503 `Unhealthy`, когда недоступна
БД control plane, и HTTP 200 с телом `Degraded`, когда недоступна data connection (сам Weir при этом
жив и здоров).

## 3. Доступ к admin-поверхности

Порт 8081 не опубликован. С узла swarm подключитесь к сети стека:

```sh
docker run --rm --network weir_weir curlimages/curl:8.11.1 -s http://weir:8081/health/ready
```

Для admin UI либо поставьте в той же сети sticky reverse proxy (Traefik со sticky cookie) перед
`http://weir:8081`, либо временно опубликуйте 8081 сервисом с одной репликой. Не публикуйте 8081
через routing mesh без session affinity: negotiate SignalR и WebSocket - отдельные запросы, они
попадут на разные задачи, а встроенный дашборд показывает метрики той задачи, которой принадлежит
сокет. Для метрик по флоту используйте OTLP.

## 4. Импорт endpoint (GitOps)

`deploy/import-endpoints.sh` входит через `/admin/api/auth/login` и отправляет seed в
`/admin/api/endpoints/import`. Скрипт принимает `ADMIN_PASSWORD_FILE`, поэтому пароль админа
остаётся секретом Swarm:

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

Импорт - идемпотентный upsert по id или по method + route; endpoint, отсутствующие в файле, НЕ
удаляются. Каждая задача применяет изменение в пределах `Weir:ControlPlane:ReloadSeconds` (30 с).
Runtime settings, изменённые в админке, доходят до всех задач в пределах того же интервала; отзыв
API-ключа действует в пределах 30 с TTL кэша ключей.

## 5. Обновление и откат

```sh
WEIR_IMAGE=ghcr.io/jrfrigat/weir:4.0.1 docker stack deploy -c deploy/swarm/docker-stack.yml weir
# или, не редактируя stack-файл:
docker service update --image ghcr.io/jrfrigat/weir:4.0.1 weir_weir

# откат последнего обновления:
docker service rollback weir_weir
```

## 6. Диагностика

- **Задача перезапускается или отклоняется**: `docker service ps weir_weir` показывает причину
  выхода, `docker service logs --tail 100 weir_weir` - стартовый лог. Обычная причина - нет секрета
  или он назван иначе (`docker secret ls`; файлы должны лежать в `/run/secrets/<name>` ровно так,
  как их называют переменные `*_FILE`), либо отсутствует/слишком короткий ключ подписи JWT.
- **Healthcheck падает**: проверьте вручную через опубликованный порт или overlay
  (`curl -fsS http://127.0.0.1:8080/health/live` или команду с overlay выше) и прочитайте
  `docker service logs weir_weir`; `/health/ready` с телом `Degraded` и HTTP 200 означает
  недоступную data connection при живом Weir.
- **Порт 8080 не отвечает с другого узла**: для routing mesh нужны открытые между узлами порты
  swarm (TCP/UDP 7946, UDP 4789 и опубликованный порт); проверьте `docker service ps`, что задачи
  запущены на ожидаемых узлах.
- **`http://weir:8081` недоступен снаружи кластера**: так и задумано - admin-порт не опубликован.
  Используйте разовый контейнер в сети `weir_weir` или sticky reverse proxy в той же сети; публикация
  8081 через mesh без affinity ломает хаб дашборда SignalR.
- **Throttle входа ведёт себя как общий или проброшенные сертификаты игнорируются**: задайте
  `Weir__Network__TrustedProxies__0` в `docker-stack.yml` равным сети, из которой reverse proxy
  обращается к задачам, и передеплойте стек.
- **Сервис импорта падает**: `docker service logs weir-endpoint-import`; 401 означает, что секрет
  `weir_admin_password` не совпадает с аккаунтом админа, а отсутствие config - не созданы
  `weir_import_script` или `weir_endpoint_seed`. После исправления удалите сервис и создайте его
  заново (`docker service rm weir-endpoint-import`).

## 7. Заметки по производительности

- Масштабируйте через `docker service scale weir_weir=5`; помните, что у каждой задачи свой пул
  соединений - размер пула, умноженный на число задач, должен оставаться ниже лимита соединений БД.
- Общий Redis держит кэш ответов и лимитер частоты согласованными между задачами; очистка кэша
  ответов идёт тем же 30-секундным тиком перезагрузки.
- Встроенный дашборд показывает одну задачу; для метрик флота экспортируйте OTLP
  (`OTEL_EXPORTER_OTLP_ENDPOINT`) для meter `Weir`.
