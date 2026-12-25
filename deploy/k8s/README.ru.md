# Weir в Kubernetes (kustomize)

> [English](README.md)

Multi-replica развёртывание на общей БД control plane (PostgreSQL или SQL Server) и Redis.
Data plane (порт 8080) и admin-поверхность (порт 8081) - отдельные Service за отдельными
Ingress-хостами. Долгие стриминговые вызовы дренируются до 950 с.

## Предусловия

- база control plane PostgreSQL (используется в примере) или SQL Server; с
  `Weir__HighAvailability=true` SQLite не стартует;
- Redis для общего кэша ответов и лимитера частоты (необязательно: уберите
  `Weir__ResponseCache__Provider` и ключи подключения Redis, чтобы работать на per-pod
  Memory-кэше и in-memory лимитере);
- целевые базы данных, например тестовая база `WeirDemo` из `samples/`;
- ingress-nginx с TLS-сертификатом для обоих хостов.

## 1. Секреты и настройки

1. Скопируйте `secret.example.yaml`, замените все значения (ключ подписи JWT не короче 32
   символов, строки подключения control plane и данных, пароль админа, Redis) и примените.
   Альтернатива - смонтировать Secret файлами и использовать переменные `*_FILE` из
   `examples/secret-files.patch.yaml`: добавьте патч в `kustomization.yaml` до применения,

   ```yaml
   patches:
     - path: examples/secret-files.patch.yaml
   ```

   (или выполните `kustomize edit add patch --path examples/secret-files.patch.yaml`) и проверьте
   результат слияния через `kubectl kustomize deploy/k8s`. Переменные `*_FILE` перекрывают
   значения `secretKeyRef`, поэтому побеждают смонтированные файлы.
2. Отредактируйте `configmap.yaml`:
   - `Weir__Network__TrustedProxies__0` - pod/service CIDR ingress-контроллера, чтобы доверять
     `X-Forwarded-For` и проброшенному клиентскому сертификату;
   - `Weir__ResponseCache__Redis__Namespace` - уникальное имя установки, изолирующее этот кэш от
     других развёртываний на общем Redis;
   - имя админа и провайдер data connection (`default` в примере).
3. Отредактируйте `ingress.yaml`: хосты и имена TLS-секретов.

## 2. Применение

```sh
kubectl apply -k deploy/k8s            # namespace, Deployment, Services, Ingress, PDB, NetworkPolicy
kubectl -n weir apply -f deploy/k8s/secret.example.yaml   # после правки копии; после этого поды стартуют
kubectl -n weir rollout status deployment/weir
kubectl -n weir get pods,svc,ingress
```

`secret.example.yaml` намеренно не входит в kustomization: повторный `kubectl apply -k` не должен
сбрасывать реальный секрет на плейсхолдеры. Чтобы обновить образ позже, измените `images` в
`kustomization.yaml` (или выполните `kustomize edit set image ghcr.io/jrfrigat/weir=...`) и
примените снова: `maxUnavailable: 0`, `maxSurge: 1` и readiness-проба держат data plane доступным
во время rolling update.

## 3. Проверка

```sh
# Health через data-plane ingress (или port-forward svc/weir-data 8080:8080 для локального взгляда).
curl -fsS https://api.weir.example.com/health/live
curl -fsS https://api.weir.example.com/health/ready

# Админка и admin API через локальный туннель (или через приватный admin-хост).
kubectl -n weir port-forward svc/weir-admin 8081:8081
# откройте http://localhost:8081, или:
curl -fsS -X POST http://localhost:8081/admin/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"admin","password":"<ваш-пароль-админа>"}'

# Вызов data plane, когда endpoint уже есть, а API-ключ выпущен на экране Keys.
curl -fsS -X POST https://api.weir.example.com/api/<route> \
  -H 'X-Api-Key: wk_live_...' -H 'Content-Type: application/json' \
  -d '{"order_date":"2026-12-25"}'
```

`/health/live` - проверка процесса. `/health/ready` отвечает HTTP 503 `Unhealthy`, когда недоступна
БД control plane, и HTTP 200 с телом `Degraded`, когда недоступна data connection (сам Weir жив,
поэтому под по замыслу остаётся Ready).

## 4. Импорт endpoint (GitOps)

```sh
kubectl -n weir create configmap weir-import-script \
  --from-file=import-endpoints.sh=deploy/import-endpoints.sh
kubectl -n weir create configmap weir-endpoint-seed \
  --from-file=endpoints.json=weir/endpoints.seed.json
kubectl -n weir delete job weir-endpoint-import --ignore-not-found
kubectl apply -f deploy/k8s/examples/endpoint-import-job.yaml
kubectl -n weir wait --for=condition=complete job/weir-endpoint-import --timeout=120s
```

Скрипт входит через `/admin/api/auth/login` и отправляет seed в `/admin/api/endpoints/import`.
Импорт - идемпотентный upsert по id или по method + route; endpoint, отсутствующие в файле, НЕ
удаляются. Каждая реплика применяет изменение в пределах `Weir:ControlPlane:ReloadSeconds` (30 с в
ConfigMap). Runtime settings, изменённые в админке, доходят до всех реплик в пределах того же
интервала, а отзыв API-ключа - в пределах 30 с TTL кэша ключей.

## 5. Масштабирование и производительность

- `examples/hpa.yaml` - опциональный CPU-HPA (2..10 реплик); сначала прочитайте комментарии в нем:
  размер пула соединений, умноженный на число реплик, должен оставаться ниже лимита БД, лимиты
  памяти рассчитаны на дефолтные in-memory бюджеты, а встроенный дашборд показывает метрики одной
  реплики.
- Кэш ответов и лимитер частоты общие через Redis (оба ключа в `secret.example.yaml`); очистка
  устаревших ответов идёт тем же 30-секундным тиком перезагрузки.
- Метрики и трейсы по флоту: задайте `OTEL_EXPORTER_OTLP_ENDPOINT` в ConfigMap и дайте
  коллектору/Prometheus агрегировать meter `Weir`.
- Пробы: liveness `/health/live` никогда не обращается к БД; readiness `/health/ready` раз в 15 с
  проверяет control plane и data connections.
- У хаба дашборда (`/hubs/dashboard`) нет backplane: admin Ingress использует cookie affinity,
  чтобы negotiate SignalR и WebSocket попали на одну реплику.

## 6. Диагностика

- **Под в `ContainerCreating` / `Pending`**: нет Secret `weir-secrets` или в нем отсутствует
  ключ, на который ссылается Deployment (`kubectl -n weir describe pod -l app.kubernetes.io/name=weir`).
  Примените отредактированный Secret из шага 2; проверьте состав:
  `kubectl -n weir get secret weir-secrets -o jsonpath='{.data}'`.
- **Под работает, но не Ready, rollout застрял**: `kubectl -n weir describe pod` и
  `kubectl -n weir logs deployment/weir --tail=100`. `CrashLoopBackOff` на старте обычно называет
  причину в логе: нет ключа подписи JWT или он короче 32 символов в Production, битая строка
  подключения, `HighAvailability=true` с провайдером SQLite или некорректный CIDR в
  `TrustedProxies`. Readiness HTTP 503 (`Unhealthy`) означает, что из пода недоступна БД control
  plane; тело `Degraded` с HTTP 200 - недоступна только data connection.
- **404 или 502 от Ingress**: хост в `ingress.yaml` не совпадает с URL, нет TLS-секрета или
  контроллер не может достучаться до backend - проверьте метку namespace в NetworkPolicy
  (`kubernetes.io/metadata.name: ingress-nginx`) и что `Weir__Network__TrustedProxies__0` содержит
  pod CIDR контроллера.
- **Админка открывается, но дашборд не подключается**: на admin Ingress не сработала cookie
  affinity или контроллер не пробрасывает WebSocket upgrade; дашборд у каждой реплики свой.
- **Job импорта падает**: `kubectl -n weir logs job/weir-endpoint-import`. 401 означает, что пароль
  админа в `weir-secrets` не совпадает с аккаунтом; отсутствие ConfigMap - не созданы
  `weir-import-script` или `weir-endpoint-seed` из шага 4; ошибка валидации в теле ответа называет
  проблемный endpoint. После исправления удалите и примените Job заново
  (`kubectl -n weir delete job weir-endpoint-import`).
- **`kubectl port-forward`**: если локальный порт занят, замапьте другой, например
  `kubectl -n weir port-forward svc/weir-admin 18081:8081`.

## 7. Справка по конфигурации

Restart-required настройки (провайдер и строки подключения control plane, data connections, JWT,
порты, логи, Redis-провайдер, пути плагинов) - переменные окружения из ConfigMap/Secret.
Runtime-tunable настройки (лимиты, таймауты, сжатие, размеры кэша, retention) живут в документе
Settings в control plane и редактируются на экране **Settings** в админке. См.
`docs/ru/deployment.md` и `docs/ru/configuration.md`.
