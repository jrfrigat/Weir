# Weir - Деплой

> [English](../en/deployment.md) - [Конфигурация](configuration.md) - [Начало работы](getting-started.md)

Weir - единый деплой: один хост ASP.NET Core, отдающий JSON API и Blazor WASM PWA-админку. Обе
поверхности могут жить на одном порту или на двух при `Weir:Ports` - compose-файл в этом репозитории
их разделяет. Таргет - .NET 11.

## Docker-образ

Многоступенчатый `build/Dockerfile` собирает всё приложение на образе SDK .NET 11 и запускает на
рантайме `aspnet:11.0`. Шаг publish также встраивает WASM-админку как статические ассеты.

### Опубликованный образ (GHCR)

Каждый релиз (запушенный тег `v*`) публикует образ хоста в GitHub Container Registry с тегами версии
и `latest`. Вытяните его вместо сборки:

```sh
docker pull ghcr.io/jrfrigat/weir:latest        # или закреплённый ghcr.io/jrfrigat/weir:X.Y.Z
docker run -p 8080:8080 -p 8081:8081 \
  -e Weir__DataConnections__default__ConnectionString="Server=...;Database=...;User Id=...;Password=...;TrustServerCertificate=True" \
  -e Weir__Admin__Username=admin -e Weir__Admin__Password=надёжный-пароль \
  -e Weir__Jwt__SigningKey=стабильный-секрет \
  -e Weir__Ports__DataPlanePort=8080 -e Weir__Ports__AdminPort=8081 \
  ghcr.io/jrfrigat/weir:latest
```

В продакшене закрепляйте тег версии; `latest` - подвижная цель. Чтобы собрать образ самостоятельно:

```sh
docker build -f build/Dockerfile -t weir:latest .
docker run -p 8080:8080 -p 8081:8081 \
  -e Weir__DataConnections__default__ConnectionString="Server=...;Database=...;User Id=...;Password=...;TrustServerCertificate=True" \
  -e Weir__Admin__Username=admin -e Weir__Admin__Password=надёжный-пароль \
  -e Weir__Jwt__SigningKey=стабильный-секрет \
  -e Weir__Ports__DataPlanePort=8080 -e Weir__Ports__AdminPort=8081 \
  weir:latest
# Endpoint API:  http://localhost:8080
# Админка:       http://localhost:8081   (публикуйте этот порт только для себя)
```

Контейнер слушает 8080 (endpoint API) и 8081 (админку), когда порты заданы как в примерах выше -
compose-файл в этом репозитории делает именно так. Без `Weir:Ports` он слушает только 8080.
Смонтируйте volume для SQLite control-plane, если хотите, чтобы его
метаданные (эндпоинты, ключи, скоупы, админы, аудит, настройки) сохранялись при пересоздании
контейнера, и направьте `Weir__ControlPlane__ConnectionString` на него, например
`Data Source=/data/weir-control.db` с volume, смонтированным в `/data`.

Образ работает от non-root пользователя `app` (uid 1654) и содержит `/data` с этим владельцем, поэтому
свежий named volume, смонтированный в `/data`, доступен для записи. Volume, созданный старым образом,
который работал от root, хранит root-owned файлы БД: перед запуском нового образа его нужно один раз
вернуть пользователю приложения:

```sh
docker run --rm --user root -v weir_weir-data:/data --entrypoint chown weir:latest -R 1654:1654 /data
```

Используйте свою ссылку на образ вместо `weir:latest` (например `ghcr.io/jrfrigat/weir:latest`) и
фактическое имя volume из `docker volume ls`, если каталог Compose-проекта не называется `weir`. Без
этого старт падает с `SQLite Error 8: 'attempt to write a readonly database'`; теперь Weir указывает в
ошибке путь к БД и эту одноразовую команду. `run-docker-compose.bat` и описанный ниже Compose-запуск
выполняют тот же одноразовый `chown` автоматически.

Weir пишет rolling-файлы логов в `Weir:Logging:Directory` (по умолчанию `logs`, относительно content
root). Смонтируйте туда volume или задайте директорию на смонтированный путь, если хотите, чтобы логи
переживали пересоздание контейнера; иначе отправляйте их в лог-пайплайн платформы через консольный sink.

## docker-compose

`docker-compose.yml` - это шаблон, который запускает хост Weir и подключается к **внешнему** SQL
Server, который вы предоставляете. Машинно-специфичные настройки - целевая строка подключения,
учётные данные админа и ключ подписи JWT - живут в `docker-compose.override.yml`, который Compose
мерджит автоматически. Этот override-файл в .gitignore; впишите в него свои значения.

```sh
docker compose up -d --build
# Windows: run-docker-compose.bat
# Endpoint API:  http://localhost:8080
# Админка:       http://localhost:8081   (этот порт держите закрытым)
```

SQLite control-plane сохраняется в volume `weir-data`. `run-docker-compose.bat` собирает образ,
возвращает `/data` внутри этого volume владельцу 1654 (это же исправляет volume от старого
root-образа) и затем запускает сервис. Если запускать `docker compose up` напрямую со старым volume от
root-образа, сначала выполните одноразовую команду `chown` из раздела об образе.

> `Trusted_Connection=True` (Windows Integrated Authentication) не работает изнутри Linux-контейнера -
> у контейнера нет Windows-идентичности. Чтобы достучаться до SQL Server из контейнера, используйте
> SQL-аутентификацию (`User Id` / `Password`) в строке подключения, либо запускайте хост напрямую на
> Windows через `dotnet run --project src/Weir.Host`, где Trusted_Connection работает как есть.

## Конфигурация

Передавайте настройки через переменные окружения (см. [Конфигурацию](configuration.md)). Как минимум
задайте целевую `Weir:DataConnections:{name}:ConnectionString`, надёжный `Weir:Admin:Password` и
стабильный `Weir:Jwt:SigningKey`.

## За reverse-proxy / TLS

Разворачивайте Weir за reverse-proxy, терминирующим TLS. Админка и admin API делят origin хоста,
поэтому настройка CORS не нужна. Оставьте `Weir:Security:RequireHttps` выключенным, когда TLS
терминирует прокси (значение по умолчанию). HSTS и hardening-заголовки Weir отправляет сам.

**Укажите прокси, иначе троттл входа ни от чего не защищает.** Сокет, который видит Weir, принадлежит
прокси, а не клиенту, тогда как троттл ключуется по адресу клиента (и security-лог тоже). Без этой
настройки все админы мира делят один бакет: пять неверных паролей от анонима блокируют всех на
`Weir:Admin:LockoutMinutes`, и так до бесконечности, а перебор почти не замедляется, потому что все
атакующие тоже делят этот бакет. Перечислите свои прокси:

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

Записи - это отдельные адреса или CIDR-сети; ошибка в записи роняет старт, а не оставляет троттл
молча привязанным к прокси. `ForwardLimit` - сколько узлов отматывать назад по `X-Forwarded-For`;
значение 1 соответствует одному прокси. Поднимайте его только для настоящей цепочки прокси, которой
доверяете целиком: каждый лишний узел - это ещё одна запись, которую клиент мог подделать, если это
не так.

Пока настройка не задана, Weir игнорирует `X-Forwarded-For`, и это умышленно: заголовок присылает
клиент, поэтому доверять ему от кого попало хуже, чем игнорировать, - атакующий просто указывал бы в
каждом запросе новый адрес и не попадал бы под троттл вообще. Перечисляйте только те прокси, которыми
управляете сами.

Заодно настройка пробрасывает схему: именно это позволяет `Weir:Security:RequireHttps` работать за
прокси с терминацией TLS (без неё plain-HTTP хоп от прокси к Weir даёт бесконечный редирект) и
сохраняет `https://` в сгенерированном server URL для OpenAPI.

### Потоковая передача через прокси

Потоковый ответ (см. [Отдача ответа](endpoints.md#отдача-ответа)) приходит не быстрее, чем его
отпускает самый медленный хоп. Замер: nginx 1.29 перед Weir и процедура SQL Server, отправляющая
четыре пачки с интервалом в секунду:

| Конфигурация nginx | Результат |
| :-- | :-- |
| По умолчанию (`proxy_buffering on`, HTTP/1.0 к upstream) | Стримит: каждая пачка приходит в свою секунду. |
| Как у Nginx Proxy Manager (HTTP/1.1, `gzip on`, `Accept-Encoding` вырезан) | Стримит. |
| `gzip on` с `gzip_types application/json` | Держал всё тело до конца - пока Weir не начал отправлять `X-Accel-Buffering: no`. |
| `proxy_read_timeout` короче паузы в процедуре | Обрыв посреди тела. |

То есть буферизация прокси в nginx - не та проблема, какой её обычно считают: чанки она передаёт по
мере поступления. Weir всё равно отправляет `X-Accel-Buffering: no` на каждом потоковом ответе - и
никогда на буферизованном или кэшированном, - потому что gzip-фильтр nginx держит ответ, пока тот не
станет небуферизованным, а заголовок делает это, не трогая конфиг прокси. За nginx:

- Держите `proxy_read_timeout` больше самой длинной тишины потокового endpoint'а - самой длинной паузы
  внутри процедуры и паузы до первой строки. По умолчанию это 60 с (90 с в Nginx Proxy Manager), и
  засекается промежуток между двумя чтениями, а не весь ответ. Собственный лимит Weir -
  `RequestTimeoutSeconds`.
- Не добавляйте `proxy_ignore_headers X-Accel-Buffering`, иначе заголовок перестанет помогать.
- `proxy_http_version 1.1` сохраняет соединения к Weir; стриминг работает и на 1.0.
- Nginx Proxy Manager отправляет upstream'у `Accept-Encoding ""`, поэтому за ним Weir никогда не
  сжимает, а nginx по умолчанию сжимает только `text/html`. Чтобы сжимать JSON, либо пропустите
  заголовок (`proxy_set_header Accept-Encoding $http_accept_encoding;` в custom-конфигурации хоста),
  либо включите в nginx `gzip_types application/json` - оба варианта стримят.

У любого другого прокси, CDN или API-шлюза те же три рычага: буферизует ли он, сжимает ли с
буферизацией и сколько ждёт между чанками. Проверьте свой командой `stream` из примера клиента - один
раз напрямую к Weir и один раз через прокси
([samples/README.ru.md](../../samples/README.ru.md#проверка-потоковой-передачи)).

### Передача клиентского сертификата

Когда TLS терминирует прокси, клиентский сертификат предъявляется прокси, а не Weir - значит прокси
должен его передать. В nginx: запросить сертификат и переслать его.

```nginx
server {
    listen 443 ssl;

    ssl_client_certificate /etc/nginx/certs/client-ca.pem;
    # "optional" пропускает к Weir и того, кто сертификата не предъявил - именно это нужно, когда
    # сертификат требуют только некоторые ключи. Чтобы отказывать прямо на рукопожатии, нужно "on".
    ssl_verify_client optional;

    location / {
        proxy_pass http://weir:8080;
        proxy_set_header X-Client-Cert $ssl_client_escaped_cert;
    }
}
```

Затем указать Weir этот заголовок и назвать прокси:

```json
{
  "Weir": {
    "Mtls": { "Mode": "Allow", "ForwardedCertificateHeader": "X-Client-Cert" },
    "Network": { "TrustedProxies": [ "172.18.0.5" ] }
  }
}
```

`$ssl_client_escaped_cert` - это percent-encoded PEM. Weir принимает и его, и обычный PEM, и голый
base64 без обрамления, так что другой прокси со своим написанием того же самого заработает без
переделок.

Заголовку верят **только** с адреса из `Weir:Network:TrustedProxies`. С любого другого он
игнорируется и пишется в журнал: это ввод, и принимать его от недоверенного пира значило бы
позволить любому подделать клиентский сертификат одной строкой. Weir отказывается стартовать, если
заголовок настроен, а доверенные прокси - нет: верить тогда всё равно нечему.

Учтите, что `ssl_verify_client on` заставит само рукопожатие отказывать тому, кто не предъявил
сертификат, - включая браузер, который открывает админский дашборд через тот же server-блок. Либо
сначала разделите поверхности (ниже), либо оставьте `optional` и дайте решать политике ключа.

## Разделение двух поверхностей по портам

По умолчанию один порт несёт всё: endpoint API, admin API, хаб дашборда, PWA-админку и health. За
прокси, который публикует весь origin, это нормально, но означает, что "опубликовать API" и
"опубликовать админку" не могут быть двумя разными решениями - оператору, которому нужна админка под
рукой, приходится выставлять её в интернет вместе со всем остальным.

`Weir:Ports` их разделяет (все ключи описаны в
[Конфигурации](configuration.md#weirports)):

```json
{
  "Weir": {
    "Ports": { "AdminPort": 8081, "DataPlanePort": 8080 }
  }
}
```

**`docker-compose.yml` в этом репозитории включает это сам**: `docker compose up` публикует оба порта
и задаёт оба значения, поэтому API отвечает на 8080, а админка - на 8081.

```yaml
services:
  weir:
    ports:
      - "8080:8080"   # endpoint API: публикуем этот
      - "8081:8081"   # админка: держим закрытым
    environment:
      Weir__Ports__DataPlanePort: 8080
      Weir__Ports__AdminPort: 8081
```

Направьте прокси только на порт 8080 - так же, как установка nginx proxy manager даёт своей админке и
публикуемым приложениям отдельные порты - а 8081 держите доступным через VPN, приватную сеть или
проброс порта. Админка остаётся одним origin: PWA, которую она отдаёт, и admin API, который она
вызывает, сидят на одном порту, поэтому дополнительный CORS ей не нужен.

Что важно знать:

- **По умолчанию один порт, и это не меняется.** Без значений `Weir:Ports` хост слушает там, где
  сказано в `ASPNETCORE_URLS`, и отдаёт все поверхности там же, поэтому существующему развёртыванию
  менять ничего не нужно - разделение включает compose-файл в этом репозитории.
- **Задание порта заставляет Weir поднять оба слушателя самому**, поэтому `ASPNETCORE_URLS` перестаёт
  применяться, а поверхность без своего порта сохраняет `Weir:Ports:MainPort` (порт, прочитанный из
  этих URL, иначе 8080). При старте в лог пишутся оба порта и то, что переменная игнорируется.
- **Health следует за обеими.** `/health`, `/health/live` и `/health/ready` отвечают на любом из двух
  портов, поэтому проба Kubernetes продолжает работать, какой бы из них она ни назвала.
- **Запрос не своей поверхности получает 404**, и решает это порт, на который он пришёл, а не
  заголовок `Host`, который присылает клиент, - поэтому уговорить Weir ответить админкой нельзя.
- **gRPC по cleartext по-прежнему требует своего порта** (см. [Транспорты](transports.md#grpc)):
  data-plane порт несёт HTTP и дверь WebSocket, а отдельный gRPC-слушатель остаётся доступным на
  data-plane стороне разделения.
- **TLS терминируется на прокси.** Слушатели, которые Weir поднимает для разделения, - открытые HTTP,
  как Weir и разворачивают.

Два контейнера вместо двух портов возможны - у каждого свой опубликованный порт, - но не обязательны и
ничего не меняют в том, что какой поверхности разрешено отвечать.

## Health-пробы

- `/health/live` - liveness (процесс жив; без проверки зависимостей). Годится для liveness-пробы
  Kubernetes - блип нижестоящей БД не перезапустит под.
- `/health/ready` - readiness (доступен control plane, проверены подключения к данным).
- `/health` - агрегат, для людей и простых сетапов.

Автоматические пробы направляйте на `/health/live` и `/health/ready`. Агрегированный `/health`
выполняет те же проверки, что `/health/ready`, а проверка контрольной плоскости читает хранилище при
каждом вызове. Как и вся поверхность health, он не аутентифицирован и не ограничен лимитером, поэтому
высокочастотная проба по нему - это высокочастотная нагрузка на базу контрольной плоскости: он для
ручного взгляда, а не для цикла проб. То же касается интервала проб на `/health/ready` - это тоже
запрос к контрольной плоскости.

## Высокая доступность

Запускайте несколько инстансов за балансировщиком:

- Направьте все инстансы на один общий control plane (`Weir:ControlPlane:Provider=Postgres` или `SqlServer`). SQLite
  control plane - одноузловой; не запускайте несколько инстансов на пофайловых SQLite.
- Задайте `Weir:HighAvailability=true` на всех инстансах. Это утверждение, что развёртывание
  многоинстансовое: хост тогда отказывается стартовать на SQLite control plane (который дал бы каждому
  узлу расходящуюся приватную копию метаданных) и требует общий PostgreSQL или SQL Server control plane.
- Задайте стабильный `Weir:Jwt:SigningKey` на всех инстансах (обязателен в Production), чтобы токен,
  выданный одним инстансом, принимался другими. Хранилище refresh-токенов - в общем control plane,
  поэтому сессия продлевается и отзывается согласованно между инстансами.
- Задайте `Weir:ControlPlane:ReloadSeconds` (например `30`), чтобы изменения метаданных на одном
  инстансе доходили до остальных. На том же тике перечитывается и документ runtime-настроек, так что
  изменения Settings, сделанные на одном инстансе, доходят до остальных в пределах интервала (инстанс,
  принявший `PUT`, применяет их сразу). Этим же переносится и инвалидация кэша: на каждой перезагрузке
  инстанс сбрасывает закэшированные ответы всех маршрутов, чьё определение изменилось, поэтому
  заданный здесь интервал - это максимум, сколько правка, сделанная на другом инстансе, ещё может
  отдаваться из старого тела. Ноль в многоинстансовом развёртывании означает, что правки до остальных
  инстансов не доходят вообще.
- Задайте `Weir:RateLimit:RedisConnectionString`, чтобы per-API-key лимит был общим для инстансов. Без
  него in-memory лимитер применяет лимит на инстанс, поэтому эффективный лимит - N x заданного значения
  в развёртывании из N инстансов.
- Кэш ответов - на инстанс (in-memory), поэтому промах кэша на одном инстансе независим от других: эта
  часть стоит только hit ratio. Важна другая - инвалидация, и она общая. Инстанс, обслуживший правку
  или очистку, вытесняет сразу; каждый остальной - на ближайшей перезагрузке каталога, поэтому
  устаревание ограничено `ReloadSeconds`, а не TTL. Это касается и принудительной очистки (действие
  **Очистить кэш** в админке и `POST /admin/api/cache/purge`): она записывается в control plane ровно
  потому, что иначе не меняет метаданных, которые заметила бы перезагрузка, - так что один вызов через
  балансировщик очищает весь парк.
- Изменения API-ключей не требуют интервала перезагрузки: ключ, созданный на одном инстансе, сразу
  работает на остальных (неизвестные хэши не кэшируются), а отозванный или изменённый ключ
  действует на остальных в пределах 30 с TTL кэша ключей.

### Cross-instance метрики

Встроенный дашборд метрик (админ **Dashboard** поверх in-memory агрегатора) показывает метрики того
единственного инстанса, который обслужил запрос; он намеренно без инфраструктуры и не агрегируется между
инстансами. Для общего по флоту вида экспортируйте OpenTelemetry в бэкенд метрик: каждый инстанс отдаёт
один и тот же meter `Weir` (и, для PostgreSQL, meter пула `Npgsql`), поэтому задайте
`OTEL_EXPORTER_OTLP_ENDPOINT` и пусть Prometheus / OTLP-бэкенд агрегирует между инстансами (суммирует
счётчики, объединяет гистограммы для настоящих перцентилей по флоту). В HA-развёртывании этот внешний
бэкенд - источник истины для cross-instance метрик; per-instance дашборд - удобство для одного узла.

## Kubernetes

В `deploy/k8s` лежит kustomize-развёртывание для multi-replica работы на общей БД control plane
(PostgreSQL или SQL Server) и Redis: namespace, ServiceAccount, ConfigMap, пример Secret,
Deployment (3 реплики), отдельные Service для data plane и admin, два nginx Ingress, PDB,
NetworkPolicy и опциональные примеры (HPA, Job импорта endpoint, патч секретов через `*_FILE`).
Пошаговый runbook - [`deploy/k8s/README.ru.md`](../../deploy/k8s/README.ru.md) (English:
[`deploy/k8s/README.md`](../../deploy/k8s/README.md)); главное:

```sh
kubectl apply -k deploy/k8s
kubectl -n weir apply -f deploy/k8s/secret.example.yaml   # после правки копии
kubectl -n weir port-forward svc/weir-admin 8081:8081     # админка на http://localhost:8081

# GitOps-импорт endpoint: создайте два ConfigMap (deploy/k8s/README.ru.md), затем запустите Job.
kubectl -n weir create configmap weir-import-script --from-file=import-endpoints.sh=deploy/import-endpoints.sh
kubectl -n weir create configmap weir-endpoint-seed --from-file=endpoints.json=weir/endpoints.seed.json
kubectl apply -f deploy/k8s/examples/endpoint-import-job.yaml
```


- **Секреты.** Secret не входит в kustomization, чтобы повторный `kubectl apply -k` не сбросил его
  на плейсхолдеры. Deployment читает его через `secretKeyRef`; `examples/secret-files.patch.yaml`
  показывает вариант со смонтированными файлами и `*_FILE`. Строки подключения и ключ JWT в
  ConfigMap не кладутся.
- **Настройки.** Restart-required значения (control plane, data connections, JWT, порты, логи,
  Redis-провайдер, пути плагинов) - переменные окружения из ConfigMap/Secret. Runtime-tunable
  значения (лимиты, таймауты, сжатие, размеры кэша, retention) живут в документе Settings в
  control plane и редактируются на экране **Settings** в админке. Каждая реплика перечитывает этот
  документ на тике `ReloadSeconds` (30 с в ConfigMap), поэтому изменение, сделанное на одном поде,
  применяется на всех в пределах интервала; под, принявший `PUT`, применяет его сразу.
- **Endpoint и ключи.** Правки endpoint в админке/API на любой реплике остальные подхватывают в
  пределах `ReloadSeconds`; очистка кэша изменённых маршрутов идёт тем же тиком. Ключ, созданный на
  одном поде, работает на остальных сразу (неизвестные хэши не кэшируются); отзыв или изменение
  ключа действует в пределах 30 с TTL кэша ключей. Для GitOps запускайте
  `examples/endpoint-import-job.yaml` с `deploy/import-endpoints.sh`: импорт - идемпотентный upsert
  по id или по method + route и не удаляет endpoint, отсутствующие в файле.
- **Пробы и drain.** `startupProbe` проверяет `/health/live`; `readinessProbe` - `/health/ready`
  (control plane и data connections, период 15 с); `livenessProbe` - `/health/live` (без БД).
  `terminationGracePeriodSeconds` равен 950, `preStop` спит 10 с, а `Weir__ShutdownTimeoutSeconds=950`
  позволяет активным стриминговым вызовам (до `RequestTimeoutSeconds=900`) доработать при SIGTERM,
  а не оборваться на 30-секундном дефолте хоста. Контейнер работает от non-root пользователя `app`
  (uid 1654) с read-only корневой ФС и emptyDir в `/tmp` и `/home/app/.aspnet`.
- **Ingress и прокси.** Укажите в `Weir:Network:TrustedProxies` pod CIDR ingress-контроллера, чтобы
  throttle входа, `X-Forwarded-*` и проброшенный клиентский сертификат видели реального вызывающего.
  Оба Ingress держат proxy read/send таймауты выше самой длинной паузы процедуры, а лимит тела -
  выше 32 MiB потолка импорта Weir. Admin Ingress включает cookie affinity, потому что у хаба
  дашборда SignalR нет backplane: negotiate и WebSocket должны попасть на одну реплику. Встроенный
  дашборд показывает метрики реплики, держащей сокет; общий вид по флоту - через OTLP.
- **Масштабирование и производительность.** Держите размер пула, умноженный на число реплик, ниже
  лимита соединений БД; кэш ответов и лимитер общие через Redis (уберите Redis-провайдер и ключи
  секрета, чтобы работать на per-pod Memory-кэше и in-memory лимитере). `examples/hpa.yaml` -
  отправная точка, а не обещание: сначала прочитайте комментарии в нем.
- **Обновление и откат.** Смените тег образа в `kustomization.yaml` (или
  `kustomize edit set image ghcr.io/jrfrigat/weir=...`) и выполните `kubectl apply -k deploy/k8s`;
  `maxUnavailable: 0`, `maxSurge: 1` и readiness-проба держат data plane доступным.
  `kubectl rollout undo deployment/weir` откатывает.

## Docker Swarm

`deploy/swarm/docker-stack.yml` - стек compose v3.8 для `docker stack deploy`; полный runbook -
[`deploy/swarm/README.ru.md`](../../deploy/swarm/README.ru.md) (English:
[`deploy/swarm/README.md`](../../deploy/swarm/README.md)). Главное:

```sh
printf '%s' 'replace-with-a-stable-secret-of-at-least-32-characters' | docker secret create weir_jwt_signing_key -
# ... остальные секреты (control plane, data connection, пароль админа, Redis) перечислены в runbook
docker stack deploy -c deploy/swarm/docker-stack.yml weir
docker stack services weir
docker run --rm --network weir_weir curlimages/curl:8.11.1 -fsS http://weir:8081/health/ready
```


- Сначала создайте внешние секреты через `docker secret create` (ключ JWT, строки подключения
  control plane и данных, пароль админа, строку подключения Redis). Секреты Swarm - это файлы в
  `/run/secrets`; Weir читает их через `*_FILE`-переменные из stack-файла (один раз на старте,
  завершающие переводы строки обрезаются).
- Через routing mesh опубликован только data plane (8080). Admin-поверхность (8081) остается в
  attachable overlay-сети `weir_weir`: добирайтесь до неё разовым контейнером или sticky
  reverse-прокси. Не публикуйте 8081 через mesh без affinity - negotiate и WebSocket SignalR это
  отдельные соединения, они могут попасть на разные задачи, а дашборд у каждой задачи свой.
- `update_config` обновляет задачи по одной в режиме `start-first` и откатывает при сбое;
  `rollback_config` и `docker service rollback` - ручной откат; `stop_grace_period: 950s` вместе с
  `Weir__ShutdownTimeoutSeconds=950` дают долгим стриминговым вызовам доработать.
- Изменения endpoint и настроек доходят так же, как в Kubernetes: общий control plane,
  `ReloadSeconds` для каталога и runtime settings, 30 с TTL кэша ключей для отзывов. Импорт seed -
  одноразовым сервисом с `deploy/import-endpoints.sh` и `ADMIN_PASSWORD_FILE`, указывающим на
  swarm secret (команда есть в `deploy/swarm/README.md`).
- Заметки по производительности совпадают с Kubernetes: пулы соединений на задачу, общие Redis-кэш
  и лимитер, OTLP для метрик флота.

## Заметки

- При старте выполняются миграции control-plane, создаётся админ (если настроен и его ещё нет) и
  загружается каталог эндпоинтов. Целевая БД не обязана быть доступна при старте; подключения к
  данным используются лениво при вызовах эндпоинтов.
