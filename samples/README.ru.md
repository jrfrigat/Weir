# Примеры Weir

[English version](README.md)

Небольшой самодостаточный пример "widgets", который демонстрирует результаты из нескольких строк,
результат из одной строки, выходные параметры, возвращаемое значение и табличный параметр (SQL Server).

## Файлы

- `sqlserver/schema.sql` - таблицы, хранимые процедуры и табличный тип для SQL Server.
- `postgres/schema.sql` - та же предметная область для PostgreSQL (массовый импорт через jsonb вместо TVP).
- `endpoints.seed.json` - определения endpoint для примера SQL Server, готовые к импорту.
- `sqlserver/demo-database.sql` - более полный самодостаточный демо-скрипт для SQL Server: создаёт
  базу `WeirDemo` со схемой `sales`, процедурами / функциями / табличным типом, покрывающими все
  возможности Weir (см. ниже).
- `weir-demo.endpoints.json` - определения endpoint под `demo-database.sql`, готовые к импорту.
- `client/` - CLI-клиент и нагрузочный тестер (`weir-sample`), который вызывает endpoint widgets по
  HTTP, как это делал бы любой внешний потребитель (см. [CLI-клиент](#cli-клиент)).

## Полная демо-база (SQL Server)

`sqlserver/demo-database.sql` - готовый, повторно запускаемый скрипт, который строит базу `WeirDemo`,
покрывающую весь функционал: результаты из нескольких и из одной строки, скалярную функцию,
табличную функцию, output и input-output параметры, возвращаемое значение процедуры, табличный
параметр, несколько result set, вызов без result set, информационные (PRINT) сообщения и обработку
ошибок через THROW.

1. Выполните скрипт на вашем SQL Server:
   `sqlcmd -S <server> -E -i sqlserver/demo-database.sql` (или запустите в SSMS).
2. Добавьте в Weir подключение к данным с именем `demo`, указывающее на `WeirDemo`, провайдер
   `SqlServer`, например `Weir__DataConnections__demo__Provider=SqlServer` и
   `Weir__DataConnections__demo__ConnectionString="Server=<server>;Database=WeirDemo;Trusted_Connection=True;TrustServerCertificate=True"`.
3. В панели администратора откройте **Endpoints** и через **Import** загрузите `weir-demo.endpoints.json`.
4. Создайте API-ключ и вызывайте endpoint, например:
   - `GET /api/products` и `GET /api/products/by-id?id=1`
   - `GET /api/products/search?maxPrice=20`
   - `GET /api/products/price?id=1` (скалярная функция)
   - `GET /api/customers/orders?id=1` (табличная функция)
   - `POST /api/orders` с телом
     `{ "customerId": 1, "items": [ { "ProductId": 1, "Quantity": 2 }, { "ProductId": 4, "Quantity": 10 } ] }`
     - в ответе `output` содержит `orderId` и `total`, а `returnValue` - число позиций.
   - `GET /api/orders/detail?orderId=1` (два result set в `data`)
   - `GET /api/customers/stats?customerId=1` (значения только в `output`)
   - `POST /api/inventory/adjust` с телом `{ "productId": 1, "delta": -5 }`
   - `GET /api/ping` (PRINT-сообщения появляются в `messages`)
   - `GET /api/stream?batches=5&rowsPerBatch=500&delayMs=1000` (пачки строк с паузой между ними; см.
     [Проверка потоковой передачи](#проверка-потоковой-передачи))

## Шаги

1. Создайте тестовую базу данных и выполните скрипт схемы для вашего движка.
2. Запустите Weir с подключением к данным с именем `default`, указывающим на эту базу (см. руководство
   по конфигурации). Для SQL Server задайте `Provider` подключения `SqlServer`; для PostgreSQL - `PostgreSql`.
3. Войдите в панель администратора, откройте раздел **Endpoints** и с помощью кнопки **Import** загрузите
   `endpoints.seed.json`. Пять примеров endpoint появятся сразу.
4. Создайте ключ API (с любой областью действия или без неё), затем вызывайте endpoint, например:
   - `GET /api/widgets`
   - `GET /api/widgets/by-id?id=1`
   - `POST /api/widgets` с телом `{ "name": "Bolt", "price": 1.50 }`
   - `POST /api/widgets/import` с телом
     `{ "items": [ { "Name": "Nut", "Price": 0.25 }, { "Name": "Washer", "Price": 0.10 } ] }`
   - `GET /api/stream?batches=5&rowsPerBatch=500&delayMs=1000` (пачки строк с паузой между ними; см.
     [Проверку потоковой передачи](#проверка-потоковой-передачи))

## CLI-клиент

`client/Weir.Sample.Client` - небольшое консольное приложение (`weir-sample`) на
[Spectre.Console](https://spectreconsole.net/), которое вызывает endpoint widgets, умеет нагружать
любой endpoint и показывает один и тот же `call` через HTTP, gRPC и WebSocket. Типизированные команды
ходят через поставляемый пакет-клиент [`FrigaT.Weir.Client`](../docs/ru/client.md)
(`src/client/Weir.Client`), а ключ передают в `X-Api-Key`: прогон sample проверяет именно тот пакет,
который взял бы настоящий потребитель, и печатает то, что этот пакет сделал из ответа шлюза. Удобно для
быстрого smoke-теста или замера пропускной способности после изменений.

### Интерактивный режим

Передайте URL хоста и API-ключ как аргументы (без команды) - откроется интерактивная оболочка, которая
остаётся открытой, так что можно отправлять запрос за запросом без перезапуска. Из каталога
`samples/client/Weir.Sample.Client`:

```sh
dotnet run -- --url http://localhost:8080 --api-key weir_...
```

Затем вводите команды в приглашении `weir>` (`help` покажет список, `exit` выходит):

```text
weir> list                                    # GET /api/widgets, таблицей
weir> get 1                                   # GET /api/widgets/by-id?id=1
weir> create Bolt 1.50                        # POST /api/widgets; печатает новый id
weir> import --item Nut:0.25 --item Washer:0.10   # массовая вставка через табличный параметр
weir> call widgets/by-id?id=1                 # вызвать любой маршрут, напечатать сырой envelope
weir> load -c 32 -d 15                        # нагрузка на endpoint widgets
weir> stream-list --batches 3 --delay 1000    # строки потокового маршрута по мере прихода
weir> exit
```

URL и ключ также читаются из `WEIR_URL` / `WEIR_API_KEY`, поэтому один `dotnet run` (с заданными
переменными) открывает оболочку.

### Одиночный режим (one-shot)

Укажите команду сразу - она выполнится один раз и приложение закроется, что удобно для скриптов и CI.
URL и ключ берутся из `--url` / `--api-key` или из окружения:

```sh
export WEIR_URL=http://localhost:8080
export WEIR_API_KEY=weir_...              # API-ключ, созданный в панели администратора
dotnet run -- list
dotnet run -- create Bolt 1.50
dotnet run -- import --item Nut:0.25 --item Washer:0.10
dotnet run -- help                        # полный справочник команд и опций
```

### Транспорты (REST, gRPC, WebSocket)

Один CLI покрывает все три двери data plane через команду `call`; типизированные команды выше остаются
на HTTP через `FrigaT.Weir.Client`.

- `--transport http` (по умолчанию, алиас `rest`): HTTP-вызов через `FrigaT.Weir.Client`, `X-Api-Key`.
- `--transport grpc`: сгенерированный клиент `WeirGateway` (`Grpc.Net.Client` +
  `src/Weir.Host/Protos/weir.proto`), API-ключ в метаданных `x-api-key`.
- `--transport ws` (алиас `websocket`): сессия `ClientWebSocket` на `/ws`, ключ на рукопожатии,
  переиспользуется между вызовами в интерактивном режиме.
- `--stream`: показывает gRPC-чанки (`InvokeStream`), чтение тела HTTP
  (`HttpCompletionOption.ResponseHeadersRead`) или фрагменты WebSocket по мере прихода.
- `--grpc-url` / `WEIR_GRPC_URL`: адрес gRPC; по умолчанию явный `--url`, иначе
  `http://localhost:5001`. Открытому gRPC нужен отдельный HTTP/2-порт; см.
  [Транспорты](../docs/ru/transports.md).
- `--ws-url` / `WEIR_WS_URL`: URL WebSocket; по умолчанию `--url` со схемой ws/wss и путём `/ws`.
- Флаги `transports` эндпоинта должны включать выбранную дверь: `1` HTTP, `2` gRPC, `4` WebSocket,
  `7` все три.

```sh
export WEIR_URL=http://localhost:8080
export WEIR_API_KEY=weir_...
export WEIR_GRPC_URL=http://localhost:5001
dotnet run -- call products                                      # HTTP
dotnet run -- call products --transport grpc                     # gRPC Invoke
dotnet run -- call products --transport ws                       # кадр WebSocket
dotnet run -- call "products/by-id?id=2" --transport grpc        # query-map для gRPC/WebSocket
dotnet run -- call inventory/adjust -X POST -b '{"productId":1,"delta":0}' --transport ws
dotnet run -- call products --transport grpc --stream            # чанки InvokeStream
dotnet run -- --url http://localhost:8080 --api-key weir_... --transport ws   # оболочка с ws по умолчанию
```

C#-примеры лежат в `Transports.cs`: `GrpcGateway` (protobuf-клиент и метаданные), `WebSocketGateway`
(JSON-кадры запроса/ответа через `ClientWebSocket`) и `HttpRawGateway` (потоковое чтение через
`HttpClient`). Ошибки приходят по правилам транспорта: код статуса gRPC с detail, кадр ошибки
WebSocket со статусом и объектом error, problem+json для HTTP.

### Команды demo / orders

Команды `list` / `get` / `create` / `import` работают с примером widgets (`endpoints.seed.json`). Есть
второе семейство команд для более полной демо-базы (`sqlserver/demo-database.sql`, импортируется из
`weir-demo.endpoints.json`) - продукты, заказы и клиенты в схеме `sales`:

```text
weir> products                                   # GET /api/products (таблица)
weir> product 3                                  # GET /api/products/by-id?id=3
weir> create-order 1 --item 1:2 --item 4:10      # POST /api/orders (табличный параметр)
weir> order 1                                    # GET /api/orders/detail (заголовок + позиции)
weir> orders 1                                   # GET /api/customers/orders (табличная функция)
weir> customer-stats 1                           # GET /api/customers/stats (output-параметры)
```

`create-order` принимает id клиента и одну или несколько пар `--item ProductId:Quantity`; в ответе
показываются id и сумма заказа (output-параметры) и число позиций (возвращаемое значение процедуры).
`order` отображает оба result set (заголовок заказа и его позиции). Любой другой демо-маршрут -
`products/search`, `products/price`, `inventory/adjust`, `ping`, ... - доступен через универсальную
команду `call`.

#### Режим demo

`demo [customerId]` прогоняет весь тур выше одной командой и завершает проверкой потоковой передачи,
поэтому один запуск показывает все возможности и заканчивается процедурой, строки которой приходят
пачками:

```sh
dotnet run -- demo
dotnet run -- demo 1        # тур по эндпоинтам клиента 1
```

Каждый шаг независим: упавший шаг печатает ошибку, и тур продолжается, поэтому частично настроенный
хост всё равно покажет то, что умеет. Код возврата команды - это вердикт шага streaming (0 - стримится,
1 - буферизован, 2 - неопределённо).

### Нагрузочное тестирование

Для проверки памяти на больших ответах `load --skip-preflight` отключает предварительный разбор
полного ответа на клиенте. Измеряемое чтение переиспользует буфер 16 KiB на worker. `--read-delay 3`
задерживает каждые суммарные 16 KiB чтения независимо от сетевой фрагментации. `--cancel-after 1000`
отменяет измеряемое окно через секунду; прогрев идет отдельно. Клиент хранит список задержек и его
отсортированную копию для перцентилей, поэтому его память не является RSS сервера. Измеряйте host
отдельно. См. [память и большие ответы](../docs/ru/memory.md).

```sh
dotnet run -- load --route export -c 8 -n 8 --skip-preflight --read-delay 3
dotnet run -- load --route export -c 8 -d 10 --skip-preflight --cancel-after 1000
```

Команда `load` запускает конкурентные запросы к одному endpoint и выводит пропускную способность и
перцентили задержки (p50 / p90 / p95 / p99), а также разбивку по кодам статуса. Она работает заданное
время (`--duration`) или заданное число запросов (`--requests`), с необязательным прогревом.

```sh
# 32 воркера в течение 15 секунд, прогрев 2с (результаты прогрева отбрасываются):
dotnet run -- load --route widgets -c 32 -d 15 -w 2

# Фиксированные 50 000 запросов при concurrency 64:
dotnet run -- load --route widgets -c 64 -n 50000

# Нагрузка на POST-endpoint с телом:
dotnet run -- load --route widgets -X POST -b '{"name":"Load","price":1.00}' -c 16 -d 10
```

Перед стартом выполняется один preflight-запрос, поэтому неверный URL, ключ или маршрут приводят к
быстрой ошибке, а не к потоку одинаковых сбоев. Инструмент - однопроцессная проверка для удобства, а не
замена распределённому стенду для бенчмарков.

### Проверка потоковой передачи

Команда `stream` проверяет, что ответ действительно стримится по всей цепочке - база, Weir и всё, что
стоит между Weir и клиентом. Она вызывает `GET /api/stream` - и `dbo.StreamWidgets` из примера widgets,
и `sales.StreamBatches` из демо-базы отдают пачки строк, каждая - отдельный result set, с паузой между
ними - и записывает, когда приходит каждая часть тела. Потоковый ответ приходит всплесками, разнесёнными
на паузу; ответ, который кто-то задержал, приходит одним всплеском в конце.

```sh
# Напрямую к Weir, затем через прокси - и сравнить:
dotnet run -- stream --url http://localhost:8080 --batches 5 --rows 500 --delay 1000
dotnet run -- stream --url https://weir.example.com --batches 5 --rows 500 --delay 1000

# То же со сжатием (засекаются сжатые байты, как они пришли по сети):
dotnet run -- stream --url https://weir.example.com --compress

# Любой другой endpoint вместо демо-процедуры:
dotnet run -- stream --route "reports/export?year=2026"
```

Команда печатает заголовки, от которых зависит стриминг (`Transfer-Encoding`, `Content-Encoding`,
`X-Accel-Buffering`, `Server`), таблицу всплесков и вердикт: **Streamed** (код 0), **Buffered** (1),
**Cut off** (1 - тело оборвалось посередине, обычно из-за таймаута чтения у прокси, который короче
паузы) или **Inconclusive** (2 - ответ был слишком коротким, чтобы судить). Если ответ буферизуется,
проверьте режим отдачи endpoint'а, кэш и логирование результата, затем прокси; см.
[Потоковая передача через прокси](../docs/ru/deployment.md#потоковая-передача-через-прокси).

`stream` отвечает на вопрос «идёт ли ответ потоком», а **`stream-list` показывает данные, пока он
идёт**. Та же команда к тому же endpoint'у с теми же опциями: тело разбирается по мере прихода, и строка
печатается в тот момент, когда её байты долились - со временем прихода и пометкой начала новой пачки,
так что видно, как процедура выдаёт строки, а не только её тайминги. В конце тот же вердикт, что и у
`stream`. Опция `--compress` к ней не применяется (сжатые байты разобрать нельзя).

```sh
dotnet run -- stream-list --url https://weir.example.com --batches 5 --rows 500 --delay 1000
```

## Замечание о формате seed-файла

`endpoints.seed.json` хранит перечисления в виде чисел (внутренний формат Weir): например,
`objectType: 0` - это хранимая процедура, а `dbType: 18` - табличный параметр. Запоминать эти числа
не нужно: создавайте endpoint в панели администратора и используйте кнопку **Export**, чтобы получить
файл в том же формате.
