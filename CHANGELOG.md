# Changelog

> [Русский](CHANGELOG.ru.md)

All notable changes to this project are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/), and the project aims to follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [5.0.1] - 2026-12-26

### Changed

- Updated Flare to 0.74.3. Between 0.74.1 and 0.74.3 Flare fixed and then reverted the
  scroll-driven virtual window of `FlareDataGrid` (the simple client-side virtual path is back on
  Blazor `Virtualize`), removing the public virtual-window API; Weir's paged grids never used it,
  so the admin needed no changes.

## [5.0.0] - 2026-12-25

### Added

- `samples/client` CLI (`weir-sample`) now shows the same `call` over all three data-plane transports:
  `--transport http|grpc|ws` (`rest`/`websocket` aliases), `--grpc-url` / `WEIR_GRPC_URL`, derived or
  explicit `--ws-url` / `WEIR_WS_URL`, and `--stream` to observe gRPC chunks, raw HTTP body reads or
  WebSocket fragments. C# examples are in `Transports.cs`: generated gRPC client from
  `src/Weir.Host/Protos/weir.proto` with `x-api-key` metadata, a reusable `ClientWebSocket` session
  with JSON request/reply frames, and raw streaming `HttpClient`; typed CLI commands remain HTTP
  through `FrigaT.Weir.Client`. Samples and transports docs updated with commands and transport flags.
- Kubernetes (`deploy/k8s`, kustomize) and Docker Swarm (`deploy/swarm/docker-stack.yml`) deployment
  kits for multi-replica operation on a shared PostgreSQL or SQL Server control plane and Redis,
  with separate data-plane and admin Services, probes, graceful drain, PDB/NetworkPolicy, example
  HPA and an endpoint-import Job/service built on `deploy/import-endpoints.sh`. Runbooks live in
  `deploy/k8s/README.md`, `deploy/swarm/README.md` and `docs/en/deployment.md`.
- Secrets can be read from files: a `*_FILE` environment variable names a file whose contents become
  the configuration value of the same key (`Weir__Jwt__SigningKey_FILE=/run/secrets/...`) and
  overrides a plain variable. This is how Docker Swarm secrets and mounted Kubernetes Secret
  volumes are consumed; values are never logged and unreadable files fail startup.
- Periodic control-plane refresh (`Weir:ControlPlane:ReloadSeconds`) now re-reads the runtime
  settings document too, so settings changed on one instance apply on every replica within the
  interval; the instance that served the PUT applies them immediately.
- FrigaT.Weir.Client streams POST responses as well as GET: `PostStreamEventsAsync` and
  `PostStreamAsync<T>` read rows as they arrive without `JsonDocument` or buffering the whole body,
  with source-generated `JsonTypeInfo<T>` overloads for GET and POST, a `WeirStreamEventKind.Truncated`
  event, and a clear exception when a typed stream is cut by the gateway row cap. Rows are read from a
  pooled buffer through `Utf8JsonReader.TrySkip` and deserialized from the slice with no per-row copy,
  and objects in `output` or `messages` are no longer mistaken for rows.
- `Weir:ShutdownTimeoutSeconds` configures how long the host drains in-flight requests on SIGTERM,
  so long streaming calls survive a pod stop when set with a matching termination grace period.
  The container image runs as the non-root `app` user (uid 1654) with writable `/app/logs` and
  `/data` (so a fresh named volume for the SQLite control plane inherits the app owner);
  `run-docker-compose.bat` re-owns `/data` before starting, repairing a volume created by an older
  root-run image, and startup reports the database path and the one-time `chown` command when SQLite
  is read-only instead of exposing only the bare SQLite error. Releases publish linux/amd64 and
  linux/arm64 images and CI builds the image on every push/PR.

### Changed

- Updated the SDK pin to 11.0.101 and every NuGet package to its latest stable release:
  Microsoft.Extensions.* and Microsoft.AspNetCore.* 11.0.1, Microsoft.Data.Sqlite 11.0.1,
  Microsoft.Bcl.Cryptography 11.0.1 (clears the transitive NU1903 advisory from SqlClient),
  Dapper 2.1.100, Npgsql 11.0.0, Microsoft.Data.SqlClient 8.0.0, MySqlConnector 3.0.0,
  Microsoft.IO.RecyclableMemoryStream 4.0.1, OpenTelemetry 1.22.0, Serilog.AspNetCore 11.0.1,
  Serilog.Sinks.File 8.0.0, StackExchange.Redis 3.6.0, Grpc 2.85.0, Testcontainers 4.17.0,
  xunit.runner.visualstudio 4.0.2 and Flare 0.74.1. Flare removed FlareLinkTabs in 0.61, so the
  app-bar route tabs use bar-only FlareTabs. The full
  Flare 0.56.0 to 0.74.1 range was rechecked: the admin now takes Flare's unkeyed grid rows,
  cached select/combobox options, top-layer dialogs, drawers and popovers, and palette-role
  Visual Studio chrome; its sortable string and numeric grid columns use FlareTypedColumn, the
  unused Flare.Components.IDE package and stylesheet are gone, the theme is registered once, and
  InfoPopover uses a manual FlarePopover with a FlareIconButton anchor. The Docker Hub description
  now says .NET 11 instead of .NET 10.
- Bootstrap admin creation is idempotent when several replicas start at once on an empty control
  plane: losing the insert race re-checks the admin table and continues instead of failing startup.
- Documentation covers Kubernetes and Docker Swarm deployment, the split between restart-required
  and runtime-tunable settings, the `*_FILE` secret convention and cross-replica key propagation.
- The app bar and page tabs share one flat underline look again: route tabs use bar-only
  `FlareTabs`, page tabs use outlined `FlareTabs`, and Command Center theme tokens make outlined
  tabs frameless with the primary underline and set the app-bar surface, so the flowing Visual
  Studio document-tab stylesheet no longer applies. Below the `sm` breakpoint the brand text and
  repository link are hidden so route tabs stay visible beside the language and account controls.
- The admin markup is built from Flare components only (`FlareTabs`, `FlarePopover`,
  `FlareIconButton`, `FlareStack`, `FlareText`, `FlareAlert`, `FlareCard`, `FlareHidden`): no raw
  layout HTML elements and no custom CSS in Blazor-rendered pages. Layout and typography values use
  Flare parameters and theme tokens; `app.css` keeps only pre-Blazor shell rules. InfoPopover is a
  manual FlarePopover controlled by a FlareIconButton anchor; Settings labels use `FlareText`.
- Admin UI and the Docker sections of the deployment guide are reference lists with commands and
  facts instead of prose.

### Performance

- No change on the data-plane hot path: runtime settings stay a lock-free volatile snapshot and the
  background refresh does one indexed read per tick with a string compare, skipping deserialization
  and the snapshot swap when the document is unchanged.

## [4.0.0] - 2026-11-12

### Changed

- Updated Flare to 0.56.0. The admin console now runs on Flare packages that target .NET 11 as well as
  the current runtime, keep theme and browser-storage JSON trim- and AOT-safe, and carry the component
  fixes and accessibility improvements from 0.54-0.56. Token storage uses source-generated JSON
  metadata instead of reflection.
- Moved the solution to .NET 11: SDK 11.0.100, the net11.0 target, SDK and ASP.NET 11.0 container images,
  and CI on 11.0.x. Microsoft packages move to 11.0.0, and the four Microsoft.Extensions abstractions
  now come from the shared framework. Server projects use runtime async, which measured 5-11% faster
  serialization and 72 bytes less allocation per response; the WASM admin and the browser-safe client
  stay on the compiler async model. Response compression prefers the new zstd coding when a client
  offers it, and the new .NET 11 Blazor analyzers drove small fixes in the admin. The typed client
  continues to ask for Brotli and gzip. .NET 11 requires x86-64-v2 processors, and LSE on Windows Arm64.
  Concurrent streaming at eight clients measured slower than on .NET 10 in our tests, an upstream
  .NET 11 runtime issue; single large responses, startup and zstd improve.
- Considered .NET 11 memory-cache metrics, the new in-memory stream adapters, `Utf8JsonWriter.Reset`
  and SignalR authentication refresh. The first three duplicate existing cache metrics or add risk to
  an already pooled hot path; the last needs the admin token provider to drive Weir's rotating refresh
  tokens. All four stay out for now.
- Updated Microsoft.Data.SqlClient to 7.1.1.

## [3.2.1] - 2026-11-08

### Changed

- Updated Flare to 0.53.0. The admin console benefits from lower allocations when rendering theme
  styles, text, buttons, fields, grid rows and charts. The update also shares concurrent JavaScript
  module imports and refreshes fields when their displayed validation message changes.

## [3.2.0] - 2026-11-06

Bounded response memory, optional Redis caching and live memory monitoring, with the existing
HTTP response envelope and cache-provider compatibility preserved.

### Changed

- The Linux image disables huge pages for pthread stacks and limits glibc allocator arenas, reducing
  resident memory retained outside the managed heap. The defaults can be overridden with GLIBC_TUNABLES.
- Result streaming uses SequentialAccess, pooled UTF-8 output and chunked large text/BLOB reads.
  Full responses use segmented pooled buffers and bounded network writes. Active buffers, individual
  bodies, local cache entries and pending cache stores have explicit admission limits.
- Local response caching bounds entry count as well as payload bytes, fences late fills after purges,
  and retains payload ownership through asynchronous sends. Admin test calls avoid an extra full copy.
- RSS sampling reads the current process directly and reuses one procfs descriptor on Linux, avoiding
  process/thread snapshots and temporary procfs strings on each observation.
- Updated Flare to 0.52.0. Built-in grid, field and dialog captions now follow the console's
  language switch in place, preserving open editors. Both shipped languages load at startup.
  The update also fixes column-filter menu focus, Escape handling and accidental backdrop dismissal.
  Microsoft packages move together to the required .NET 10.0.14 servicing patch.
- Empty states use second-level headings under the page title, without changing their appearance.

### Added

- Optional Redis binary response cache with installation isolation, atomic invalidation, bounded
  asynchronous stores and recovery after unavailable backends. Memory remains the default.
- Per-instance RSS, local cache payload and total environment memory history on the dashboard, with
  three MiB lines and cache budgets. Total memory respects visible container/job limits and can be
  hidden through the chart legend to refit the scale. Sampling continues while idle; both SignalR
  and polling share the five-minute history.
- Opt-in serializer memory benchmarks and sample slow-reader/cancellation options.

### Security

- Pin the transitive System.Security.Cryptography.Pkcs dependency to 10.0.14, fixing the known
  denial-of-service vulnerabilities CVE-2026-84008 and CVE-2026-70162 brought in by SqlClient.

## [3.1.0] - 2026-10-25

A release about the admin console. Nothing in the gateway changed: no new settings, no API change,
no migration. What changed is what the console tells you while you use it.

### Added

- Every list page states what to do when it is empty, and says so differently when it is the filters
  that emptied it. An empty list offers its own action - create an endpoint, a key, a scope, an admin
  account, reload the log - and a list that filters down to nothing says "nothing matches" and offers
  to clear the filters, clearing the page's own filters and the grid's together. Nine grids are
  covered, not only the six list pages: the database object picker and the per-route table on the
  dashboard filter down to nothing just as readily.
- The browser tab, the history entry and the PWA window name the open section - "Endpoints - Weir
  Admin" - in the current language, and back and forward restore the right one. One component
  computes it from the route, so a page cannot leave the previous page's title up, which is what
  Blazor does when a route renders no title of its own.
- While a page loads, it shows the shape of what is coming - a table of placeholder rows, or the
  cards of the settings form - instead of the word "Loading". The bar heights come from measuring a
  live grid, so the top edge of the region does not move when the data arrives. One placeholder per
  region announces itself to a screen reader; the rest are decorative.
- Both dashboard charts name themselves: "Requests per second, last 5 minutes" and "P50 latency in
  milliseconds, last 5 minutes", with a spoken summary of the current, lowest and highest value. They
  used to be called "Chart".
- The settings page tracks unsaved changes. A change raises an "unsaved changes" marker, leaving the
  page asks for confirmation - inside the app and on closing the tab - and saving clears it. The save
  button is pinned to the bottom of the window, so it is reachable from anywhere on a page eleven
  cards long. The marker is computed by comparing values, so changing a field and changing it back
  clears it rather than leaving the page guarded for nothing.
- Enabling or disabling an admin account, and changing its role, ask first, naming the account.
  Acting on the account you are signed in with says plainly what it costs: disabling it ends the
  session you are reading the dialog in, and taking the Admin role off it leaves the console open
  but every administrative action in it refused, with only another admin able to give the role back.

### Fixed

- Switching the console to a language it has not used yet now actually switches it. The strings of a
  language other than the one the app started in live in a file that is fetched on demand, and the
  lookup that triggers the fetch has already returned the English fallback by the time it arrives -
  so choosing Russian used to leave an English console until the page was reloaded by hand. The
  console now waits for the strings and applies them in place, and reloads itself only when they do
  not come; a page holding unsaved work can stop that reload, so the reason is stated on screen with
  a Reload button rather than nothing happening. Switching back and forth after that is immediate.

### Changed

- One way of reporting how an action went, everywhere. A success is a toast; an error belonging to a
  form is an alert beside that form; a page that could not load its data says so in a banner at the
  top. Three actions that used to finish in silence now answer: revoking an access token, resetting
  another admin's password, and changing an admin's role or enabled state. Two inline success alerts
  remain on purpose - the plaintext API key and the new access token - because a toast would vanish
  before either could be copied.
- Each list page now has one filter block: a full-width search box that says what it searches
  ("Search endpoints" rather than "Filter..."), the page's own filters beside it, the active ones as
  chips you can drop one at a time, a clear-all and a result count. The search box used to sit in the
  grid's toolbar, which is right-aligned and does not wrap, so on a narrow window the controls ran off
  the end instead of onto a second line. At 390px wide the block is now a single column with no
  horizontal scrolling.
- The key policy dialog is split into an mTLS tab and a CORS tab, so it fits on screen without
  scrolling. Only the showing is split: one form, one Save, both policies sent together as before.
- The two settings whose explanation did not fit on one line - the import row cap and the binary
  byte cap - carry an [i] beside the label that opens the explanation on click, instead of a line of
  helper text under the field. The text is unchanged; the row of limit fields is now level.
- The admin console has a sound heading outline: one h1 per page and no heading used for its
  appearance. Page section headings, drawer titles and the brand are now what they actually are.

## [3.0.0] - 2026-10-24

### Added

- Client certificates (mTLS), configured per API key. A key can require a client certificate and
  name the ones it accepts, by thumbprint, by issuer thumbprint or by subject pattern; the three
  lists are alternatives, and an empty one does not restrict. The check lives in one place - the
  API-key authenticator - so HTTP, WebSocket and gRPC all apply it, and all three refuse the same
  way: 403 rather than 401, because the key authenticated and only the certificate was unacceptable
  (gRPC answers `PermissionDenied`). The refusal is logged as a security event and audited naming
  the refused key. Server-wide settings live under `Weir:Mtls`: `Mode` (`None`, `Allow`, `Require`),
  trusted authorities by file or thumbprint, revocation mode and an unverified-chain escape for
  development.
- A client certificate is read from the connection when Weir terminates TLS, and from a header when
  a reverse proxy does - which is the common deployment. The header is believed only when the
  request came from a proxy listed in `Weir:Network:TrustedProxies`: it is caller input, and
  accepting it from anywhere would let anyone forge a client certificate with one header. Weir
  refuses to start when the header is configured and no trusted proxies are. Percent-encoded PEM
  (nginx's `$ssl_client_escaped_cert`), plain PEM and bare base64 are all accepted.
- CORS, configured per API key. The data plane now answers CORS itself: a preflight carries no API
  key, so it is resolved from the `Origin` alone against the policies of every enabled key plus the
  server-wide default, while a real request is answered by the policy of the key that sent it. A
  key's own policy replaces the server default rather than adding to it, and a policy that names no
  origin closes cross-origin access for that key alone. `Weir:Cors` grows methods, headers, exposed
  headers, credentials and max-age beyond the origin list it had, and keeps its previous meaning.
  Everything outside the data plane keeps the framework's CORS middleware and the same default
  policy it had before.
- Key policies are created and edited in the admin panel (Keys screen, both locales), validated
  against one shared bounds table, audited, and take effect immediately. Saving a certificate policy
  while mTLS is switched off is allowed - configuring keys first is an ordinary order of work - but
  warns, because such a key is refused every call until mTLS is enabled. The server-wide `Weir:Mtls`
  and `Weir:Cors` values are shown read-only on the Settings screen.

### Changed

- **Breaking for a third-party `IControlPlaneStore`.** The port gains
  `UpdateApiKeyPoliciesAsync`, which replaces a key's certificate and CORS policies and nothing
  else. It has no default implementation on purpose: storing a policy cannot be stubbed with
  something that silently writes nothing, and a compiler error is the loud, immediate way to find
  out. All three shipped stores implement it; the schema adds two nullable columns to `ApiKeys`
  (SQLite v17, PostgreSQL v16, SQL Server v16), with no default, so a key that predates them states
  no policy and behaves exactly as it did.
- **Breaking for code that constructs `ApiKeyAuthenticator` itself.** Its constructor takes the
  client-certificate gate as well. Code that resolves the authenticator from the container is
  unaffected.

- **The data plane answers CORS itself**, where the framework's middleware answered before. Paths
  outside `/api` and `/ws` keep that middleware and the policy they had, so an admin surface relying
  on `Weir:Cors` is untouched. On the data plane one detail changes for a deployment that already
  used `Weir:Cors`: a preflight is now answered by Weir, and with no `AllowedHeaders` configured it
  echoes the headers the preflight asked for rather than allowing any header.

- Update Flare from 0.48.0 to 0.51.0: the grid filter menu closes on an outside click without
  applying the filter, tab arrow keys keep working when the JavaScript module fails to load,
  description lists fit into a narrow parent, and alerts draw on the Visual Studio status
  containers like snackbars.

## [2.3.1] - 2026-10-20

### Changed

- Flare 0.48.0 improves drawer and dialog focus, narrow-screen layout and tooltips, and retries a
  JavaScript module import after a loading failure.

### Fixed

- With Flare 0.48.0, selecting an option inside an editor drawer or dialog works with the mouse.
  Escape closes an open select first; a second press closes the drawer and returns focus to its trigger.

## [2.3.0] - 2026-10-20

### Changed

- Update Flare from 0.42.0 to 0.47.0 and use its explicit theme registration. The admin inherits
  chart interaction improvements, popup placement fixes and keyboard/focus fixes for dialogs,
  menus and tabs, while keeping the Command Center theme and its Visual Studio base. Align the
  Microsoft.Extensions, ASP.NET Core and WebAssembly packages on the required 10.0.13 servicing patch.

### Fixed

- With Flare 0.47.0, switching the UI language updates grid column headers immediately, and
  numeric fields step once per arrow key press.
- Keep the destination page's screen-fit preference when a navigation notification arrives after
  its first render, so switching to a list page does not collapse its grid until a reload.

## [2.2.0] - 2026-10-07

### Added

- **The widgets sample can demonstrate streaming.** `sqlserver/schema.sql` gains `dbo.StreamWidgets` and
  `endpoints.seed.json` its `stream` route (delivery mode Stream), so `weir-sample stream` has an
  endpoint to check on the basic sample, not only on the demo database; `postgres/schema.sql` gains
  `stream_widgets` for parity.
- **The client package can read a response as it arrives.** `FrigaT.Weir.Client` gains a streaming API:
  `StreamEventsAsync` yields each row - and each result-set boundary - the moment its bytes are complete,
  and `StreamAsync<T>` yields the same as typed rows. Only `data` is reported: `output` and `returnValue`
  are written after the result sets. Until now every method waited for the whole body, which left a caller
  that wanted to show data during a long procedure with nothing to use. See
  [docs/en/client.md](docs/en/client.md#streaming-a-response).

## [2.1.0] - 2026-10-07

### Added

- **A binary column can be capped, so one large BLOB stops deciding how much memory a response needs.**
  The new runtime setting `MaxBinaryBytes` (0 = unlimited) bounds how many bytes of a single binary
  value are read into memory. A value over the cap is read through a pooled buffer and the response is
  marked `truncated`; under the cap nothing changes. Editable on the Settings page.
- **A list page keeps its chrome and scrolls only the rows.** Endpoints, Audit and Logs opt into a
  screen-fit content region: the page header, the filters and the pager stay put and only the grid
  scrolls. Every other page keeps its ordinary whole-page scrolling.
- **The console warns before a session lapses.** Within two minutes of the access token's expiry the app
  bar shows how long is left. The token is still refreshed reactively on a 401 - the warning only tells
  the user.
- **The sample client has a demo tour.** `weir-sample demo` walks the demo endpoints - a list, a single
  row, an order built from a table-valued parameter, its detail, and output-only statistics - and
  finishes with the streaming check, so one command shows the whole surface and ends on a procedure
  whose rows arrive batch by batch. See [samples/README.md](samples/README.md#demo-mode).

### Changed

- **An enabled cache must have a TTL between one second and one year.** `TtlSeconds` was unbounded, and a
  zero or negative value reached the response cache's options and threw on a live request. The range now
  lives in a `CacheBounds` table shaped like `SettingsBounds`, validated at save time and bounded in the
  endpoint editor, and the property documents it.
- **A pure `Output` and an omitted `InputOutput` parameter bind the same way.** Both are handed to the
  driver as null, which sends the default and lets the procedure fill the output; an omitted
  `InputOutput` no longer falls back to its `DefaultValue`.
- **The dashboard's sparklines draw at the metric ring's one-second resolution.** Flare's chart update
  animation works since 0.34, so the 5-second buckets that stood in for it are gone.

## [2.0.0] - 2026-09-28

### Added

- **The endpoint API and the admin surface can be served on separate ports.** `Weir:Ports` names one
  for each (`AdminPort`, `DataPlanePort`) and `MainPort` for whichever of the two was not given one
  (default: the port already in use, read from `ASPNETCORE_URLS`). With neither set nothing changes:
  one listener, every surface, exactly as before. With either set Weir binds both listeners itself, so
  `ASPNETCORE_URLS` no longer applies - the start logs that - and each surface answers only on its own
  port, which is what lets an edge proxy publish the API and keep the admin console private.
  `/health` answers on both. The surface is decided from the port a request arrived on, never from the
  `Host` header a client supplies, and a request of the wrong surface gets a bodiless 404. Ports are
  read at startup, like the file logging settings. See
  [Configuration](docs/en/configuration.md#weirports) and
  [Deployment](docs/en/deployment.md#splitting-the-two-surfaces-onto-separate-ports).

- **The sample client checks that a response really streams.** `weir-sample stream` calls an endpoint
  and records when each piece of the body arrives, then says whether it streamed, was buffered, or was
  cut off mid-way - run it once against Weir and once through the proxy in front of it. The demo
  database gains `sales.StreamBatches` (`GET /api/stream`), which sends batches of rows a set pause
  apart, so the difference is visible. See [samples/README.md](samples/README.md#streaming-check).
- **The audit page is a live feed.** New audit entries are pushed over the dashboard hub (a new `audit`
  event) as they are stored, and the admin Audit page prepends them instead of being refreshed by hand.
  `IControlPlaneStore.AppendAuditAsync` now returns the stored entry - the id and timestamp the store
  assigned - because a pushed entry has to carry the id the page orders and de-duplicates by
  (`INSERT ... RETURNING Id` / `OUTPUT INSERTED.Id`: one statement, no extra round-trip). Publishing is
  best-effort: it does nothing when no dashboard is connected and never fails the audit write. Keyset
  paging is untouched - "load older" still seeks from the oldest row on screen.

### Changed

- **A streamed response sends `X-Accel-Buffering: no`.** Measured with nginx in front of Weir: its
  proxy buffering passes chunks on as they arrive, but its gzip filter held a JSON body to the end.
  The header unbuffers the response in nginx without touching the proxy's configuration. Buffered and
  cached responses do not carry it. `WeirEngine.StreamsResponse` tells a host which responses stream.
- **A streamed response no longer holds rows back across a pause.** Rows a procedure produced before a
  pause used to wait in the writer until the flush threshold filled - the next burst of rows, or the
  end of the call - so a procedure sending small batches a second apart delivered its whole body at the
  end. The writer now sends what it has whenever the reader must wait for the database: on a row read
  that does not complete at once, and at every result-set boundary. The boundary flush is unconditional
  because SqlClient's `NextResultAsync` waits out a pause synchronously and returns a completed task.
  Throughput on a 100 000-row result is unchanged.
- **The buffered response's stream comes from a pool.** `WeirEngine` fills the buffered body and each
  cache fill from one `RecyclableMemoryStreamManager` (`Microsoft.IO.RecyclableMemoryStream`), so a
  response past one 128 KB block no longer allocates a fresh large-object-heap buffer per request and
  leaves it to the GC. The manager's free pools are bounded (16 MB of blocks, 32 MB of large buffers)
  because the library's default keeps every returned buffer without limit. The body is still handed to
  the client in a single write: the handover reads the pooled stream through `GetBuffer()`, which
  materialises its blocks into one buffer - the buffer a plain `MemoryStream` held all along.
  `ToArray()` on the cache path still copies, because the cached bytes must outlive the pooled stream.
- Flare 0.42.0 (from 0.32.0). The Command Center theme names Visual Studio as its parent theme
  (`ITheme.Base`, which replaced `ITheme.StyleFamilyId` in 0.42): since Flare 0.34 the Visual Studio
  stylesheets are scoped to that theme's class, and the parent class reaches the element that holds the
  page, so the Endpoints page tabs draw as Visual Studio document tabs and menus take the theme's
  shadow. `FlareMenu`'s `Activator` is a typed slot since Flare 0.39 - its context carries the popup's
  `aria-haspopup`, `aria-expanded` and `aria-controls`, which the caller spreads onto the element that
  takes focus - so both menus in the console spread them on their button, and the account menu names its
  context because `AuthorizeView` already binds one (`Context="menu"`). `index.html` passes the theme to
  `flare-bootstrap.js`, which since 0.35 assumes none on a first visit. `FlareProgress` is
  `FlareProgressLinear`, and the endpoint test drawer's checkbox names its `TValue`. Text buttons are
  2px narrower on each side (Flare 0.36 applies the theme's text padding), and a closed drawer can no
  longer be tabbed into.
- The admin on a phone: the drawers (endpoint editor, endpoint test, request log detail) fit the
  screen instead of starting off its left edge, the route tabs in the top bar scroll sideways so the
  language picker and the account menu stay reachable, and the dashboard's metrics card and charts
  stack instead of squeezing the charts into a sliver.
- Dependencies: Microsoft.Extensions / ASP.NET Core 10.0.12, OpenTelemetry 1.19.0 / 1.19.1, Dapper 2.1.89,
  Microsoft.Data.SqlClient 7.1.0, SQLitePCLRaw 3.0.5, StackExchange.Redis 3.3.1, Testcontainers 4.15.0,
  Microsoft.NET.Test.Sdk 18.10.1, MinVer 8.0.0, Microsoft.SourceLink.GitHub 10.0.401.

### Documentation

- [Deployment](docs/en/deployment.md#streaming-through-the-proxy): what nginx does and does not do to
  a streamed response, as measured, and what to set - `proxy_read_timeout` above the longest pause,
  and how Nginx Proxy Manager's stripped `Accept-Encoding` disables Weir's compression.
- [Endpoints](docs/en/endpoints.md#response-delivery): what the database decides before Weir sees a
  row - SQL Server's TDS packets and `RAISERROR ... WITH NOWAIT`, and PL/pgSQL functions that build
  their whole result before returning.

## [1.9.0] - 2026-09-06

### Added

- **An endpoint declares which transports serve it: HTTP, gRPC, WebSocket, in any combination.**
  `EndpointDefinition.Transports` is a flags value (1 HTTP, 2 gRPC, 4 WebSocket) defaulting to HTTP
  alone, so an endpoint defined before this release is served exactly as it was; the control-plane
  migration adds the column with that default (SQLite v16, PostgreSQL v15, SQL Server v15). An endpoint
  that names no transport is refused at save time - `Enabled: false` is how an endpoint is taken out of
  service. Set it per endpoint in the admin UI or through the admin API.
  <br>A transport decides framing and how the API key travels, and nothing else: parameter binding, the
  response envelope, required scopes, resource grants, rate limits, the request log and the audit entry
  are identical on all three, because WebSocket and gRPC share one call path (`DataPlaneDispatcher`)
  with the HTTP handler's authorization checks. A route an endpoint does not name answers 404 on that
  transport, and the generated OpenAPI document omits an endpoint that does not name HTTP.
- **A WebSocket session at `/ws`.** The API key is checked on the handshake, so an unauthenticated
  caller never gets a socket, and every call on the session runs as that key. A request frame names a
  route and a method and carries `body` and `query`; the reply is the response envelope wrapped with
  the caller's correlation id, streamed out as rows are read, with the status written last. A session
  is ordered - one request is answered before the next is read - and a frame larger than
  `Weir:DataPlane:MaxRequestBodyBytes` closes it with 1009. See
  [docs/en/transports.md](docs/en/transports.md) for the frame contract.
- **A gRPC service, `weir.v1.WeirGateway`** ([weir.proto](src/Weir.Host/Protos/weir.proto)), with a
  unary `Invoke` and a server-streaming `InvokeStream` whose chunks concatenate to exactly what the
  unary call returns. The payload is the same JSON envelope rather than a generated message per
  endpoint: endpoints are metadata added at run time, so there is nothing to generate from at build
  time. The API key travels in call metadata; failures are gRPC statuses mapped from the HTTP-shaped
  ones, with the original code in the detail. On a stream, a failure part-way through ends the call
  with a status instead of a truncated body.
  <br>gRPC needs HTTP/2, which shares a port with HTTP/1.1 only over TLS (by ALPN). On a cleartext
  port Kestrel serves HTTP/1.1 and refuses HTTP/2 with `HTTP_1_1_REQUIRED`, so a deployment without TLS
  gives gRPC its own Kestrel endpoint with `"Protocols": "Http2"`. No Weir setting is involved.

### Changed

- **The dashboard hub sends changes rather than a fixed beat.** The dashboard has always run on the
  SignalR hub (the timer in the page is only the fallback for a lost socket), but the server pushed a
  full snapshot every two seconds whether or not anything had moved. It now reads the in-memory
  aggregator once a second and sends only when the result would change the screen, with a keepalive
  every five seconds. An idle gateway updates every five seconds instead of every two; a busy one
  updates every second. A newly connected dashboard is pushed to immediately. Uptime is excluded from
  the change test - it moves every second by definition - and the keepalive is what advances it.
  <br>The page no longer claims to be LIVE while it is not: the marker followed "a hub object exists",
  which stayed true after the connection had closed for good and the page had fallen back to polling.
  It now follows the connection, polls while the socket is reconnecting, and stops polling once it is
  back.
- **Flare 0.32.0** (from 0.29.0). 0.31.0 splits `FlareDataGrid`'s size, paging and sticky header into
  three independent parameters and moves two defaults with them: `PageSize` is `0` (every row on one
  page) instead of `10`, and `Height` (default `400px`) now bounds the whole component in every mode,
  where before it applied only to a grid with `Scroll` set. Weir never set `Scroll`, so `Height` had
  never applied here, and all nine admin grids came out as a 400px box with an internal scrollbar.
  Every grid now states what it wants: `Height="auto"` - the page scrolls, not the grid - and
  `PageSize="50"`, which also settles pagination that used to be ten rows on six grids and fifty on
  three.
  <br>The other breaking changes in the range miss Weir: `FlareText.AnchorId` is gone (no deep-linked
  headings here), `Css.Classes.Transfer` / `Css.Classes.Rte` moved into their own packages (the admin
  names no Flare class), and `SmartPosition` is gone from the tooltip and popover (never set;
  collision-aware placement is now unconditional).
  <br>What the console gains: every floating panel escapes its clipping ancestor into the browser's top
  layer (0.30.0), so the DataGrid menu filter keeps its Clear/Apply row on screen inside a scrolling
  grid; a sticky header keeps its divider once the body moves; a dialog taller than the window scrolls
  its content; and a field derives `inputmode`, so a phone opens the right keyboard for the numeric
  fields in Settings and the endpoint editor.
- The admin's Overview tab is named Dashboard (`дашборд` in Russian), in the navigation and in the page
  heading.
- The admin app bar is 43px tall rather than 50px.

### Fixed

- **A metrics time series is bucketed by the clock rather than by the moment it is read.**
  `TimeRing.Snapshot` anchored its bucket grid to "now", so every read cut the same seconds into
  different buckets and every value of a five-minute series shifted a little - on a dashboard fed twice
  a second, a chart that reshaped itself continuously while the data was unchanged. The newest bucket
  was also always partly elapsed while a rate divided it by the full bucket width, so the most recent
  point understated the current rate and climbed for the rest of the bucket.
  <br>Buckets are now aligned to absolute time and only whole ones are reported: two reads inside one
  bucket return an identical series, and the series advances by exactly one complete point per bucket.
  The newest point is therefore up to one bucket old; the live figures beside the chart still read to
  the present second. The ring keeps one bucket of slack beyond the five-minute window (315 seconds) so
  the aligned grid still covers it, and the percentile window is pinned to 300 seconds rather than to
  the ring's capacity.
- **The dashboard's sparklines hold still.** `StickyDomain` keeps the value axis from being refitted on
  every update, `YMin="0"` pins the floor - neither throughput nor latency has anything below zero to
  show - and the five-minute series is bucketed at 5 seconds rather than 15, so the line advances a
  sixtieth of its width at a time instead of a twentieth. `AnimateUpdates` is set but currently has no
  effect: Flare rebuilds the chart's SVG nodes instead of patching their attributes, so its transition
  never observes the change (filed upstream).

## [1.8.0] - 2026-09-04

### Added

- **Connection pooling is configurable per data connection, in Weir's own terms.** Both shipped drivers
  already pool - a request has always borrowed a connection and waited for a free one when the pool was
  full - but saying anything about it meant hand-writing driver keywords into the connection string, and
  the two drivers spell them differently. `Weir:DataConnections:{name}:Pool` states it once:
  `Enabled` (false gives every request its own physical connection, for a server that holds per-session
  state), `MinSize`, `MaxSize` and `AcquireTimeoutSeconds`. Each connector translates it onto its own
  driver, and a property left null writes nothing, so a connection string that already sizes its pool
  keeps that size. Sizing a connection whose pooling is off is refused at startup rather than half
  applied - it says the operator expects a pool that will not exist. The configured pool is reported
  read-only (never the connection string) by `GET /admin/api/connections`.
  <br>Worth knowing, because it is the one place the intent can be defeated: `MaxConcurrentRequestsPerConnection`
  is a bulkhead in front of the pool and it is fail-fast, so a request over that limit gets HTTP 503
  instead of queueing. Leave it at zero for requests to wait on `MaxSize` instead.
- **The PBKDF2 work factor for admin passwords is a setting**, `Weir:Admin:PasswordIterations`
  (default 100,000, values under 10,000 refused at startup). It was a constant, and OWASP's floor has
  moved several times - a number compiled into the binary ages without anyone noticing. Raising it needs
  no migration: the count is stored inside each hash, so existing passwords keep verifying at their own
  and move up when next changed. The decoy hash that keeps a sign-in for a missing account as expensive
  as a real one is now built at the configured factor too, which is the part that would have quietly
  broken otherwise - at the old constant, raising the setting would have made real accounts measurably
  slower than missing ones and let response times say which usernames exist.

### Changed

- **The endpoint test drawer says what comes back.** OUTPUT parameters were already kept out of the form
  (there is nothing to send), but nothing said they existed, so the reader had no way to know the call
  returns them - and an INPUT-OUTPUT parameter looked exactly like a plain input, with no hint that the
  procedure overwrites whatever is typed. The drawer now lists the endpoint's output parameters with
  their types, and an input-output field says it is returned in `output`.
- **The windowed latency histograms are stack-allocated.** `TimeRing.WindowHistogram` returned a fresh
  array; a snapshot takes five of them per route, so a dashboard refreshing twice a second across a
  hundred routes made a thousand short-lived arrays a second, all dead before the next tick. It fills a
  caller-provided span now, and the buckets number in the teens, so the caller stack-allocates.
- Documented the sign-in throttle's trade-off for operators: failures are counted per caller address, so
  everyone behind one NAT or proxy shares a budget - which is the deliberate side of not letting anyone
  lock a named admin out at will - and Weir must see the real address for it to work at all.

### Fixed

- **A failed load on the Logs or Audit page reported itself.** Neither caught `HttpRequestException`, so
  an admin API that was unreachable took the exception to the error boundary and blanked the page,
  losing the filters the reader had set and saying nothing about what happened. Both now keep the page
  and raise an error snackbar, like every other page in the console.

## [1.7.0] - 2026-09-04

### Added

- **The generated OpenAPI document now describes an endpoint's output parameters.** They are deliberately
  absent from the request schema - the procedure writes them, the caller does not - which left the
  response as the only place a generated client could learn they exist, and there they were an untyped
  `"output": {}`. An endpoint that declares output or input-output parameters now narrows the shared
  envelope's `output` object to exactly those properties, named and typed. The narrowing is an `allOf`
  over `ResponseEnvelope` rather than a copy of it, so the envelope stays defined once and an
  endpoint-specific schema cannot drift from it.

### Fixed

- **An endpoint with a table-valued parameter failed whenever the caller left it out.** SqlClient takes
  exactly one representation of "TVP with no rows" - a null value - and the connector was sending
  `DBNull.Value`, which it rejects outright ("Table-valued parameters cannot have the value DBNull"). An
  empty row list has the same problem from the other side: a record sequence with no elements is refused
  as well. So an optional TVP was not optional, and the error named the driver rather than the parameter.
  Guarded by `TableValuedParameterTests`.
- **TVP row keys are matched to the column names case-insensitively.** SQL Server ignores identifier case,
  and a client that serializes its body with the `System.Text.Json` web default sends `{"sku": ...}` at a
  column declared `Sku`. The lookup was case-sensitive, so every cell of every row bound NULL - silently,
  until a NOT NULL table type turned it into a failure far from its cause. An absent column still binds
  NULL, so an optional one keeps its table-type default.
- **A page load no longer signs the user out when the access token expires.** The admin issues several
  API calls at once, so an expired token returns several 401s at the same instant, and each of them started
  its own refresh exchange. Refresh tokens are rotated on use, so the second exchange presented a token the
  first had already revoked: it failed, and the failure path clears the session. The exchange is serialized
  now, and a request that finds the stored access token already renewed past the one it sent replays with
  that instead of exchanging again. Guarded by `BearerHandlerTests`, which holds two requests inside the
  handler at once and fails on the second exchange.
- **A settings value out of any sane range is refused instead of stored.** `MaxRows` could be set to
  `int.MaxValue` and the request timeout to something measured in years: both sides checked only that a
  value was not negative. The accepted range of every numeric setting now lives in one table,
  `SettingsBounds`, which the admin form constrains its inputs with and the admin API validates against -
  a limit is not enforced by the page that edits it, and `PUT /admin/api/settings` is reachable without
  one. Zero still means "unlimited" or "disabled" everywhere it did. The real thing this prevents is
  arithmetic: a limit that overflows when something multiplies or converts it stops being a limit.
- **The last-used throttle no longer leaks an entry per key.** Persisting a "last used" timestamp on every
  authenticated request would put a write on the hot path, so each store keeps one timestamp per API key
  and admin token and writes at most once a minute. Nothing ever removed those entries: a key used once
  left one behind for the life of the process. The shared `TouchThrottleCache` sweeps entries that are
  older than twice the window - by then the next touch for that key passes on age alone, so dropping them
  changes no behaviour - and only once the map has grown past a thousand keys, so a small deployment never
  pays for the sweep.
- **The admin listing no longer reads every account's password hash.** `GetAdminsAsync` selected
  `PasswordHash` into a view that has no place for it, on the SQLite and PostgreSQL stores; the SQL Server
  one had already dropped it.

### Changed

- **Flare 0.29.0** (from 0.26.2), and the admin needed no edit to take it. The three breaking changes
  in the range miss Weir: `DataGridExportColumn` is renamed and the admin exports nothing,
  `.flare-datagrid__wrapper--virtual` is renamed and the admin overrides no Flare CSS, and the five
  new required `InputTokens` heights are supplied by `Flare.Theme.VisualStudio`, which Weir takes as a
  package rather than building a theme of its own.
  <br>What the admin gets: every field is one height per size instead of a height set by whatever its
  well happened to hold (0.27.0) - measured on the login page, both fields land on the theme's `Md`
  step of 46px, and the ramp `--flare-input-height-xs..xl` is present; a select and a combobox draw
  the same chevron at the same size; a rich tooltip sizes to its own text rather than to its trigger,
  and a hidden tooltip or a closed speed dial no longer reserves the room it uses when open, which is
  where a phone was picking up a sideways scrollbar (0.29.0).
  <br>Also newly available, and not adopted here yet: `FillHeight` on layout content, tabs and the data
  grid for a screen-fit page without application CSS, `FlareDataGrid.Scroll` for a few thousand rows
  with one scrollbar and no pager, standalone `FlareCsv` export, and `ChartScaleMode.FitAll` so
  switching a series off in the dashboard chart stops moving the axis.
- Issue documents moved out of `docs/issues` and into `.claude/issues`, which is not committed, in step
  with how Flare keeps its backlog. `docs/` now holds only what ships with the product.

## [1.6.2] - 2026-08-31

### Changed

- Flare 0.26.2.

## [1.6.1] - 2026-08-31

### Changed

- **Flare 0.26.1, and Weir's drawer workaround is gone.** 0.26.1 fixes the containing-block defect
  1.6.0 had to work around: an open `FlareDrawer` no longer carries an identity `transform`, so it
  stops being the containing block for the `position: fixed` overlays inside it and Flare's viewport
  coordinates are measured against the viewport again. The one-line override in
  `wwwroot/css/app.css` is removed, and the admin is back to overriding nothing of Flare's.
  <br>Verified rather than assumed: with no override loaded, a probe fixed at the origin inside the
  settled drawer reads `x: 0`, and the parameter row's direction dropdown opens flush with its control
  (delta 0) instead of 896px past the right edge of the window.
  <br>The upstream fix also reached four places the report had not: the RTL drawer states, the
  application navigation drawer (`FlareLayoutDrawer`) in its floating and temporary variants, a FAB
  menu action at rest, and the scroll-to-top button. None of those are used here, but the drawer
  variants are one editor away.

## [1.6.0] - 2026-08-31

### Added

- **Dictionary endpoints: a lookup list straight from a table or a view.** The commonest reason to
  write a stored procedure at all is "give me this lookup", and that procedure carries no logic -
  every table that needs one needs its own, and each one has to be edited again when the table gains
  a column. An endpoint can now name a table or a view and describe the read instead: which columns
  come back, which filters the caller may apply, what the free-text search covers, how rows are
  ordered and how they are paged. Weir composes the `SELECT` from that metadata.
  <br>Nothing a caller sends becomes SQL. Table and column names come from the endpoint, which only
  an admin can write; every value from the request is bound as a parameter. The caller chooses among
  what is configured - which filter, which sort column - and can never name a column the endpoint has
  not declared. `sort` is checked against that allow-list and refused with a 400 that lists what is
  sortable, rather than being concatenated into the statement and hoped about.
  <br>Reserved query keys are `search`, `page`, `pageSize`, `sort` and `sortDir`; everything else is
  matched to the endpoint's own filters. Nine operators are available (`Equals` through `In`), a null
  filter value becomes `IS NULL` rather than the never-true `= NULL`, an empty `In` matches nothing
  rather than everything, and `Contains` / `StartsWith` escape the pattern metacharacters in the
  caller's term so a search for `100%` is a search and not a wildcard. Paging without an ordering is
  refused when the endpoint is saved: the database is free to return a different subset for two
  identical calls, so page 2 would repeat or skip rows from page 1.
- **Import endpoints: a batch of rows written into a table.** `POST` an array and the rows land in
  the configured table, in batches, inside one transaction. `Insert`, `Upsert` (a `MERGE` on SQL
  Server, `ON CONFLICT DO UPDATE` on PostgreSQL) and `Replace`, which empties the table first and is
  always transactional whatever the flag says - outside one there would be a window with no data in
  it. The rows are the only part of the request that carries data: which table they land in, which
  columns exist and which JSON property feeds each column are all fixed by the endpoint, so a caller
  can neither reach a column the endpoint does not declare nor write to a different table by naming
  one. A row that fails validation fails the request and the problem body names the row
  (`rows[1]`), so a caller sending thousands can find the one that broke.
- **`FrigaT.Weir.Client`, a typed .NET client.** Callers were each writing the same envelope reader,
  and the interesting half of it - unwrapping `problem+json` so a database failure shows the SQL error
  text instead of "400 Bad Request" - is the half most likely to be skipped. The package covers the
  data plane: typed rows, scalars and multi-set results; `GetPageAsync` / `GetAllAsync` for dictionary
  endpoints; `ImportAsync` / `ImportChunkedAsync` for import endpoints; `WeirApiException` with an
  `IsTransient` that separates "try again" from "the request is the problem", and a
  `WeirValidationException` carrying the per-field messages. `AddWeirClient` registers it over a
  pooled `HttpClient` and validates its options at startup, so a missing address fails the host rather
  than the first call that needs it. Runs anywhere an `HttpClient` does, Blazor WebAssembly included.
- **Table and column introspection.** `IDbConnector` gains `ListTablesAsync` and
  `DescribeColumnsAsync`, both with default implementations that return nothing, so a connector
  written before this keeps compiling and simply offers no tables to browse. The columns report
  whether the database fills the value itself - identity, computed, defaulted - which is what lets an
  import leave those out: writing to one either fails outright or defeats the mechanism that was the
  point of declaring it.
- **The admin panel builds both.** The Database tab lists tables and views beside procedures;
  "Create endpoint from this object" opens a table as a dictionary read with its columns already
  loaded and the value and label columns guessed from the primary key and the first text column.
  The editor gained the operation picker, a dictionary section (projection, search columns, filters,
  ordering, paging) and an import section (target columns, mode, key columns, batching, limits), and
  offers only the object types the chosen operation can actually use.
- **`MaxImportRows`**, a system setting with the usual runtime editing and admin-panel surface. An
  endpoint may set a lower limit of its own; the smaller of the two always applies, so this is the
  ceiling nothing may raise.
- **Endpoint definitions are checked before they are stored.** An operation whose policy is missing,
  an upsert with nothing to match on, a key column the payload never carries, a page over rows in no
  particular order: each would otherwise surface as a failed call at run time, on a request that did
  nothing wrong. They are now a message in the editor.

### Fixed

- **The parameter editor could not set a direction, and had no way to mark a parameter required.**
  The direction dropdown opened empty. It was not empty: it was rendered one drawer-width off the
  right of the screen, because Flare styles an open drawer as `transform: translate(0, 0)`, which
  paints the same as no transform but still makes the drawer a containing block for its
  `position: fixed` descendants - so every anchored overlay inside the endpoint editor was placed at
  viewport coordinates the browser measured from the drawer's own left edge. Six selects in the same
  drawer were each off by exactly the same 896px. Worked around here until Flare ships the one-line
  fix (filed as `drawer-fixed-containing-block`); the parameter row also gained labels on every
  control and the missing **Required** switch.

### Changed

- **Flare 0.26.0** (from 0.17.0). Twenty-one content slots were renamed to `XxxContent` in 0.25.0 -
  `Icon`, `Header` and `Actions` here - and 0.23.0 turned `flare-components.js` into an ES module the
  services import themselves, so the script tag the host page had been carrying since the beginning is
  now a syntax error in the browser and is gone.
- `IDbConnector`'s two new members and `DbExecutionRequest`'s new fields are additive: an existing
  connector compiles and behaves exactly as before, and an endpoint stored before this release keeps
  calling its procedure, since `Operation` defaults to `Invoke`.

## [1.5.1] - 2026-08-16

### Fixed

- **A shutdown could still discard the entire audit queue, and say nothing.** Draining the queue on
  stop was added so that a redeploy would not take the tail of the audit with it, but the drain lived
  in `ExecuteAsync`, and a `BackgroundService` schedules that method rather than running it inline. On a
  machine short of CPU, a host that starts and stops in quick succession cancels the scheduled work
  before the delegate is ever invoked: the read loop then never runs a single line, the execute task
  reports itself cancelled, `StopAsync` sees a completed task and returns, and everything queued goes
  out with the process. Same loss as before, one layer further down, and just as silent - the entries
  were never refused, so nothing counted them. `StopAsync` now writes whatever is still queued itself,
  once the read loop is known to be finished; when the loop did run this finds an empty queue and does
  nothing. Reproduced on two CPUs under Linux, where it struck roughly one run in five, and confirmed
  over 25 consecutive clean runs on the same setup.

### Added

- **An audit entry that fails to persist is now counted, not only logged.** The auditor already counted
  entries it refused - a full queue - as `DroppedCount`, but an entry it accepted and then failed to
  write was reported to the log and nowhere else. Those are different losses and both matter for a
  compliance record: a drop means Weir never took the entry, a write failure means it took it and lost
  it. `WriteFailureCount` reports the second. This is also what made the bug above legible: the writes
  happen inside a catch that deliberately swallows, so one bad entry cannot stall the queue, and
  without a counter a run that persisted nothing looked exactly like a run with nothing to persist.

## [1.5.0] - 2026-08-16

### Added

- **The raw JSON request body in the endpoint test console is checked as it is written.** The Raw JSON
  toggle used to open a plain text area, where a body the endpoint cannot accept looked exactly like one
  it can and the first sign of a typo was the server's 400. It is a JSON editor now, with line numbers,
  and it answers three questions in place. Completion offers the endpoint's own parameters, each tagged
  with its type and - when the request does not carry it in the body - its source, so a body is written
  from what the endpoint actually takes rather than from memory. Markers underline a problem the moment
  it exists: where the text stops being JSON, a root that is not an object, a property naming no
  parameter (a warning, since the gateway ignores it), and any required parameter left out. Accepting a
  completion inside a half-typed key replaces the quotes around it rather than nesting a second pair.
  The read-only JSON views - the test response, and the three on the request-log page - wrap long lines
  now instead of scrolling sideways.

### Changed

- **Flare 0.11.0 through 0.17.0.** Six releases of Flare's token mandate, in which the core stops
  deciding on every theme's behalf how an interaction state looks and hands each one to the theme as a
  token. Weir's Command Center theme takes its `DesignTokens` from the Visual Studio reference
  wholesale, so each "a custom theme must now set N more members" break passes it by; what it gains is
  that the selected row's wash and the switch's focus halo are painted from the Command Center palette,
  where before they were core constants no theme could reach. Three fixes land visibly in the admin: the
  chevron on a select opens *and* closes the list (on a searchable one it could only ever open), a menu
  opened with the pointer no longer highlights its first item as though it had been chosen, and a
  dropdown grows to its content instead of truncating values longer than its field. One matters on a
  phone: a wide data grid used to be clipped rather than scrolled, so the columns past the viewport were
  unreachable by touch, and the endpoints grid now scrolls by exactly what it needs.

- **Dependencies moved to their current releases.** The .NET 10 packages - ASP.NET Core components, the
  SignalR client, JWT bearer, `Microsoft.Data.Sqlite` and the `Microsoft.Extensions.*` abstractions -
  move to 10.0.11 as one set, which Flare forces rather than merely invites: its
  `Microsoft.AspNetCore.Components.Web` floats to the newest patch of the major, so a pin left behind is
  a package downgrade and a restore error. Also `MySqlConnector` 2.6.2, `StackExchange.Redis` 3.1.13,
  the OpenTelemetry instrumentation 1.17.0, `Microsoft.SourceLink.GitHub` 10.0.400, and the test
  tooling: test SDK 18.9.0, Testcontainers 4.14.0, and the xunit Visual Studio runner 4.0.0 (a major
  version, which still discovers the suite against xunit 2.9.3).

### Security

- **A high-severity advisory on SSH.NET is closed.** Testcontainers 4.14.0 brings SSH.NET 2026.0.0 in
  place of 2025.1.0, clearing GHSA-q939-rpr3-3284. The package reached only the test project's
  dependency graph, Testcontainers being a test-only dependency, so no shipped artifact ever carried it.

## [1.4.0] - 2026-07-19

### Added

- **Response compression is now a per-endpoint choice, not an app-wide one.** Whether a JSON body is
  worth compressing is a property of the endpoint - a large result array pays for the CPU many times
  over on the wire, a single row or scalar does not - but the generic compression middleware decides by
  MIME type for the whole app, and the data plane's routes are dynamic, so it could not vary per
  endpoint even in principle. The data plane is now excluded from that middleware and compresses itself:
  `ResponseCompressionMode` in **Settings** sets the default (`Auto` compresses the `MultiRow` shapes
  and skips the small ones), and `Delivery.Compression` overrides it per endpoint (`On` / `Off` /
  follow-settings), the same shape as the delivery mode. The coding (Brotli or gzip) is still negotiated
  from the caller's `Accept-Encoding`, and a `304 Not Modified` still carries no body and so no coding.
  The cache holds uncompressed bytes, so a cache hit is compressed as it is served (caching the
  compressed form is a later optimisation). No migration: the field rides in the endpoint's existing
  delivery-policy JSON.

- **A successful admin action now confirms itself with a toast.** Saving or deleting an endpoint,
  adding or deleting a scope, revoking a key and creating an admin used to reload the list silently, so
  a success looked the same as a no-op. Each now shows a brief success snackbar (Flare's
  `ISnackbarService`, which shipped in 0.10.0). This is the success half of the same story as the
  swallowed-error fix below: a failure shows its reason inline and stays until dealt with, a success
  announces itself and fades. Pages that already confirm in place (settings, the created-key panel) keep
  what they had.

- **The seconds-valued admin fields read back their value in human units.** Cache TTL, the per-endpoint
  command timeout, the request timeout and the circuit-breaker reset are configured in seconds, because
  the value maps straight onto HTTP `max-age` and the runtime settings - but a large second-count is
  awkward to read. Each such field now shows a live helper line (`3600` -> `1 h`, `86400` -> `1 d`) as
  you type. The stored and transmitted value is unchanged; only the label is friendlier.

### Changed

- **Flare 0.10.0, and the admin's icons move to the new typed icon system.** Flare 0.10.0 replaces its
  string-named icon font with typed, tree-shakeable inline-SVG icons: `<FlareIcon Name="key" />` becomes
  `<FlareIconView Value="@MaterialDesign3Icons.Regular.Key" />`, and component icon parameters
  (`FlareMenuItem.Icon`, ...) take a typed `FlareIcon` value instead of a name string. Every admin icon
  is migrated. A wrong icon is now a compile error rather than a silently blank glyph. This also lets the
  admin **drop the self-hosted Material Symbols web font** (`material-symbols.css` and its ~200 KB woff2):
  nothing renders through the font any more - the admin's own icons and Flare's own chrome are all inline
  SVG - so the PWA no longer downloads it.

### Security

- **A flood of random API keys was a database-exhaustion DoS reachable with no credential.** A resolved
  key is held in a short-lived cache, so a legitimate client queries the control-plane store once; an
  unknown key is never cached, so every request bearing one hit the store again. An anonymous caller
  could therefore turn each request into a lookup just by making up keys. A per-caller-address budget
  now caps how many unresolved keys one caller may present per minute (`Weir:DataPlane:ApiKeyFailureThreshold`,
  default 20, zero disables); past it the caller is refused with 429 before the lookup, so the store
  sees a bounded number of misses per caller however hard it pushes. A valid key never counts against
  the budget and is never blocked by it. The budget is per address, so behind a proxy it needs
  `Weir:Network:TrustedProxies` to be per-client - the same condition the sign-in throttle already has.
  Surfaced in the admin **Settings** page.

- **`/api` could be enumerated without a key.** The data plane resolved the route before authenticating,
  so an anonymous caller learned which endpoints exist from the status alone: 404 for one that does not,
  401 for one that does - and the 404's body named the route back. Authentication now comes first, so an
  unauthenticated caller gets the same 401 whatever it asks for. A caller with a key still gets a useful
  404 for a typo, which is the only audience that answer was ever for.

### Fixed

- **The admin panel swallowed failed saves and deletes on three pages.** Creating or saving an endpoint,
  creating or revoking a key, and adding or deleting a scope reported nothing when the server refused:
  the drawer or dialog closed as if it had worked, or the raw failure fell through to the generic Blazor
  error boundary. Each now catches the refusal and shows the server's own reason (the RFC 7807 problem
  `detail` - a route conflict, a duplicate name, the last-admin guard) in a `FlareAlert`, keeping the
  editor open so it can be corrected and retried. The pages that already did this (admins, account,
  settings) now read the reason through the same one helper.

- **The endpoint and request-log grids did not paginate, while the audit grid did.** Both now page in
  the grid at the same size the audit log uses, so a large deployment's endpoint list and a busy log no
  longer render every loaded row at once.

- **An endpoint edited on one instance went on being served from the old cached body by every other
  one.** The admin API evicts the cache of the instance that happens to serve the edit, and only that
  one; the others reloaded the new definition on their next catalog poll but kept answering from
  responses rendered under the old one until the TTL ran out. The reload is where the news arrives, so
  it now evicts the cached responses of every route whose definition changed with it, bounding the
  staleness by `Weir:ControlPlane:ReloadSeconds` instead of the TTL. Deleting or disabling an endpoint
  evicts too: the route stops resolving, so its entries were unreachable rather than wrong - until it
  came back inside the TTL, and a cache keyed by route handed the returning endpoint the old one's
  bodies. The documentation claimed the split cache costs hit ratio and not correctness; it no longer
  says that, because it was not true.

- **A force-purge emptied one cache out of N.** The **Purge cache** action and
  `POST /admin/api/cache/purge` evicted the instance that answered the call, and the rest went on
  serving what they had already rendered until the TTL ran out - so the CI/CD use the feature exists
  for (a migration reseeds a table, purge, callers see the new data at once) quietly did not work
  behind a load balancer, which is where you cannot address the other instances anyway. A purge is now
  recorded in the control plane and each instance acts on it at its next catalog reload, so one call
  through the balancer purges the fleet within `Weir:ControlPlane:ReloadSeconds`. The stamp is kept in
  its own table rather than on the endpoint: a purge is not an edit, and piggybacking it on
  `UpdatedAt` would have propagated correctly while telling the admin panel someone had changed the
  endpoint. Adds a `CachePurges` table (SQLite v14, PostgreSQL and SQL Server v13); the migration is
  additive and needs no action.

- **Every graceful shutdown threw away the queued audit and request-log entries, and said nothing.**
  Both sinks keep a channel so writing never blocks the request thread, and both read it with the
  host's stopping token - so the moment shutdown began the reader abandoned whatever was still queued.
  Audit is a compliance record; losing its tail on every redeploy is not a detail. Worse, it was the one
  loss the drop counter could not see: that counter only fires when the queue is full, so a full queue
  was reported and a redeploy was silent. Both now stop accepting, drain what they already took, and
  count an entry that arrives after the channel closes. The host's shutdown timeout still bounds the
  drain.

- **A rate-limited request advertised no `Retry-After`.** The 429 set the header and then wrote the
  problem+json body through a helper that clears the response first, so the header a client reads to
  know when to come back was dropped every time. The helper now sets it after the clear, so both the
  per-key rate limit and the new flood guard carry the header they promise.

## [1.3.0] - 2026-07-17

### Added

- **Response delivery is now a setting rather than an accident.** Streaming and buffering trade memory
  against error semantics - a streamed response cannot be taken back, so a database failure part-way
  through a result set aborts the connection instead of returning a clean problem+json - and which one
  you got used to depend on whether the endpoint happened to log its result. Now:
  - `ResponseDeliveryMode` (`Auto` / `Stream` / `Full`) and `ResponseFlushBytes` in system settings,
    both live-editable in the admin panel.
  - `Delivery.Mode` and `Delivery.FlushBytes` per endpoint, each null by default, meaning "follow the
    setting" - the same shape as `Logging.SlowThresholdPercent`.
  - `Auto` is the default and resolves per endpoint from `ResultMode`: buffer where the result is
    declared small (`SingleRow` / `Scalar` / `NonQuery`), where atomic errors cost memory not worth
    counting, and stream where rows are coming. Endpoints already streamed, so nothing moves for them.

  The mode decides only for endpoints that are neither cached nor capturing their result: both of
  those need the whole body before they can store or log it, so they buffer regardless - and the
  endpoint editor says so next to the field when it applies. Control-plane migration adds a
  `DeliveryJson` column defaulting to `{}`, so an endpoint that predates it behaves exactly as before.

  Both flush-bytes fields warn when a value would undo the point of the threshold: at or above 85000
  the writer's buffer becomes a large-object allocation on every call - the exact cost the flushing
  avoids - and below 1024 most rows cost a write of their own instead of batching.

- **The admins page can now change a role and disable an account.** Both routes existed and neither was
  reachable from the panel: it rendered Role and Status as read-only chips and offered only "Reset
  password", so offboarding a departing admin meant a hand-written call - against the project's own rule
  that a setting is surfaced where it is administered. When the server refuses (the change would leave
  nobody able to administer the control plane) the page shows its reason rather than a button that
  quietly does nothing.

### Changed

- **Flare 0.8.0: the Import button joins its toolbar, and the Media package reference is gone.** 0.8.0
  splits `FlareFileUpload` into `FlareFileUploadZone` and `FlareFileUploadButton` (the `FileUploadVariant`
  enum with it) and gives the button `FlareButton`'s own vocabulary - the capability Weir filed an issue
  for. The endpoints toolbar's Import is now `Variant="Outlined" Size="Sm"` like every button beside it:
  measured 24px tall on a 79px baseline with a 4px radius and 13px text, identical to all four peers,
  where it used to be a fixed 36px that matched nothing.

  File upload also moved from `Flare.Components.Media` into `Flare.Components`, so the package reference
  and the `flare-media.css` link both go - upload was the only thing Weir used Media for, and the
  stylesheet link added a day earlier to fix the button is already unnecessary.
- **Flare 0.6.0 -> 0.7.0, and the admin now overrides none of Flare's internals.** 0.7.0 adds
  `FlareDrawer.ContentPadding`, which is the capability Weir filed an issue for: the drawer's content was
  full-bleed while its header was inset, so every form in a drawer had to restyle
  `.flare-drawer__content` from outside. The three drawers ask for `FlareSpacing.Large` instead, and that
  was the last such override - `app.css` is down to the boot splash, Blazor's error bar and the offline
  banner, all of which live outside the render tree and genuinely cannot be Flare components.

  0.7.0's other breaking changes miss Weir, and each was checked rather than assumed: the drawer's
  default width going 280px -> 360px does not reach ours, which pass `Width` explicitly (measured: 672px,
  unchanged); `InputTokens.FocusBorder` / `FocusBorderBottom` are gone but the Command Center theme never
  set them; `FlareSliderZone` is removed and there is no slider here. Padding measured identical to the
  old override at 24px, verified with the override deleted from the CSSOM so a stale copy could not
  answer for it.
- The logs timing bar passes raw millisecond durations to `FlareMeter` again, and sets no `Format`:
  Flare 0.6.0 scales the grow factors internally and makes label values follow `ShowValues`, so both
  workarounds are gone. Verified on a real 0.5531 ms call - factors `83.475` / `16.525`, full track.
- Dropped the `.flare-switch` token block from the admin CSS. Flare's VisualStudio theme has set those
  exact thumb tokens since 0.2.0, so it had been dead through four version bumps.
- Cache stores no longer run before the response is written, and no longer take every bucket lock in the
  backing dictionary to read a size. An in-process cache runs the store inline, so storing first made the
  caller wait through admission and any eviction it triggered - work for the next caller's benefit. And
  `GetCurrentStatistics()` was called on every store for `CurrentEstimatedSize`, but it also builds the
  entry count from `MemoryCache.Count`, which locks every bucket. A running total answers the common
  "there is plainly room" case; the cache's own figure is still consulted near the bound.
- A buffered response releases its bulkhead permit before the client downloads it. The reader and
  connection are closed by then, so `MaxConcurrentRequestsPerConnection` was counting slow readers as
  database work. The streaming path still holds it - its reader is live - which is the trade that mode
  carries.

### Security

- **The sign-in throttle keyed on the socket address, which is the proxy's behind the reverse proxy the
  deployment docs mandate - so every admin shared one bucket.** Five bad passwords from an anonymous
  caller locked every admin out of every instance for the lockout window, repeatable forever, and brute
  force was barely slowed because all attackers shared the bucket too. Phase 14 made this worse rather
  than better: persisting the throttle turned a per-process annoyance into a shared, restart-surviving
  one. New `Weir:Network:TrustedProxies` (addresses or CIDR networks, validated on start) turns on
  forwarded headers, and the throttle, the security log, `RequireHttps` and the OpenAPI server URL all
  start seeing the real caller and scheme. Off unless proxies are named, deliberately: `X-Forwarded-For`
  is caller-supplied, so honouring it from an untrusted source would be worse than the bug - an attacker
  would put a fresh address in every request and never be throttled at all.
- **The dashboard hub pushed raw driver error text to viewers, around the redaction written to stop
  exactly that.** `GET /admin/api/connections/health` gives full admins the driver's message and viewers
  a bare "unreachable", because that text discloses server, database and login names. The Phase 11
  broadcaster re-probed and sent the result to `Clients.All` - and the hub is `[Authorize]`, not
  `AdminOnly`, so viewers were included. Since Phase 11 replaced the dashboard's polling with the hub,
  the redaction was bypassed on the very path it was written for. Connections now join a role group on
  connect and health is sent per group: viewers still see which connection is down and how slow it is,
  without the driver text.

### Fixed

- **The endpoints Import control rendered a raw browser file input.** Flare ships one CSS bundle per
  component package and `index.html` links them by name; the upload component lived in
  `Flare.Components.Media`, whose bundle was never linked. Without it the rule that hides the native
  input did not apply, so "Choose file / No file chosen" sat in the toolbar next to an unstyled label.
  Present since the control was adopted, and invisible to the build - a missing stylesheet is not a
  compile error.
- **The streaming path did not stream.** `Utf8JsonWriter` over a stream writes nothing until it is
  flushed - it accumulates in an internal buffer that starts at 256 B and doubles on plain heap arrays -
  and `WeirResponseWriter` flushed once, after the last row. So the whole envelope was built in memory
  and handed over in a single write: time-to-first-byte equalled the full query duration, and at the
  default 100k row cap tens of megabytes sat per in-flight request, most of it churning through the
  large-object heap. The engine's own comment said "rows are written to the client as they are read";
  it is true now. The row loop flushes once 32 KB are pending, which caps the writer's buffer instead
  of letting it grow to the payload. Measured on a 4000-row reader: one 297 KB write before, chunked
  after. This also makes the buffered path's pre-sized `MemoryStream` effective for the first time, and
  needs no package - the recorded "response buffers are not pooled" gap pointed at a different buffer
  than the one that dominated.

  Two consequences worth knowing. Once bytes are on the wire `Response.HasStarted` is true, so a
  database error part-way through a result set now aborts the connection instead of returning a clean
  `400 problem+json` - the honest behaviour of a gateway that has already sent half a response, and the
  abort path was already there for it. And a slow client now stalls the row loop while holding its
  bulkhead permit and reader, so `MaxConcurrentRequestsPerConnection` counts requests including slow
  readers, not just database work; Kestrel's minimum data rate is what bounds that.
- **Disabling or demoting the last enabled admin locked everyone out for good.** Neither route checked
  that an Admin would remain, and both are `AdminOnly` - so nobody was left who could undo it. A restart
  did not rescue you either: the bootstrap account is only created when the admins table is empty, and a
  disabled row still fills it, leaving the database by hand as the only way back. Both routes now refuse
  with 409 while they would strand the control plane, and allow the change as soon as another enabled
  Admin exists, so handing over still works.
- `AdminSecurityOptions` documented itself as locking a **username**, in memory, per instance. It has
  keyed on the caller address, in the control plane, shared across instances since Phase 14. The doc
  described the design the IP-keying hazard hid behind.

## [1.2.0] - 2026-07-17

### Added

- **Per-endpoint control over coalescing.** `CachePolicy.CoalesceRequests` decides whether callers that
  arrive while a response for the same cache key is already being produced wait for it, or each run the
  procedure for themselves. On by default, so nothing changes unless it is turned off, and an endpoint
  stored before this release picks the default up on its own. It only means anything while caching is
  on: the cache key is what identifies two calls as asking the same question, so without one there is
  nothing to wait on. Editable in the endpoint editor's **Caching** section.

### Fixed

- **A cache fill is no longer cancelled by the client that happened to start it.** A client hanging up
  used to kill the query it had started, and every caller queued behind it went off and re-ran the same
  thing - the work was thrown away exactly when it was nearly done. A fill now counts who is waiting and
  runs its query on its own lifetime: one caller leaving is just that caller leaving, and the query is
  dropped only once the last of them has gone, so it lives exactly as long as somebody still wants the
  answer.
- **A cache-filling query no longer holds its starter's request open.** The query is now detached from
  the request that starts it. Previously the starter awaited it inline, so its own request could not
  return until the query finished - a client that hit the gateway timeout would have waited out the whole
  query instead of getting its `504`. Every caller, including the starter, now waits on the fill with its
  own token.
- Because a fill is only cancelled once nobody is left waiting, a failure a waiter can still see is one
  the database really produced. It is now shared with everyone waiting rather than making each of them
  retry a query that is going to fail again.

### Changed

- **A buffered response starts at the size the endpoint's last one came to.** A cached or captured body
  was assembled in a `MemoryStream` that started empty and doubled as rows arrived, so a large response
  was copied through every intermediate size and each intermediate over ~85 KB landed on the large object
  heap. An endpoint's responses are usually about the same size, so the previous one is a good guess. It
  stays a hint - the stream still grows if the guess is low, and the buffer is right-sized before it is
  cached - and it does not bother below 4 KB.
- **Flare 0.4.0 -> 0.6.0**, and the OpenTelemetry core to 1.17. Neither Flare release moves anything here,
  and both were checked rather than assumed - the admin's geometry measures identical across all three
  versions.
  - 0.5.0 removes 89 fallbacks from Flare's component CSS, so a custom theme that leaned on a core
    default now renders nothing for that property. Weir's Command Center theme takes its design tokens
    from the in-box Visual Studio theme wholesale and overrides only colours, so it leans on nothing.
  - 0.6.0 puts `FlareSlider`, `FlareProgress` and `FlareMeter` on one `TrackSize` scale: `FlareProgress
    .Size` becomes `TrackSize` instead of a pixel `int`, `Thickness` is gone, and `FlareMeter` gains a
    size. Weir sets none of them, so both take the `Md` default, which is what they already drew. Weir
    uses no slider, no renamed theme class (`Md3Theme` / `Fluent2Theme`) and no obsolete API.

  The OpenTelemetry instrumentation packages stay on 1.16, which is their own release cadence.

## [1.1.0] - 2026-07-16

### Added

- **The admin console speaks English and Russian.** A resx catalogue behind a generated `AdminStrings`
  class, a `LanguageService` that resolves the language and stores the choice, and a `LocalizedPage` base
  that re-renders on a switch. The picker sits in the top bar and on the sign-in card, since signing in
  happens before there is a session. The language is a per-browser preference kept in `localStorage` and
  applied before the first paint, so it survives a reload and an offline start; with nothing stored it
  follows the browser and falls back to English. Switching is instant and never touches the control
  plane, so two admins on one deployment can each read the console in their own language. Number and date
  formatting follows the language too.
- **The logs screen links to the endpoint an entry came from.** A request-log entry that resolved to a
  known endpoint offers **Test endpoint** and **Edit endpoint**, which open the test console or the
  editor directly. Parameters and result gain copy and view controls, with the full JSON in a dialog.
- **The timing breakdown moved into the logs drawer**, where the rest of a call's detail lives. It had
  been on the dashboard overview, where it swallowed the row click; clicking a row now opens the logs
  filtered to that endpoint. The logs grid gains per-column filters.

### Fixed

- **Route templates never worked.** A route with a capture - `orders/{id}` - was registered, listed in
  the admin and described in the generated OpenAPI document, but the catalog resolved routes with an
  exact dictionary lookup, so `GET /api/orders/123` returned `404`. `ParameterSource.Route` had nothing
  feeding it either, so even a match would have bound nothing. Routes are now matched segment by segment:
  a literal route wins over a template that would also match, and between two templates the one with more
  literal segments wins. Two routes no request could tell apart are reported as a collision at startup.
- **Output parameters with no configured `Size` got a zero-byte driver buffer**, which truncated
  `nvarchar(max)` and similar max-capable output values. They now default to the max-size buffer.
- **A control plane migrated on Windows refused to start in a Linux container.** Migration checksums
  hashed the script's raw bytes, so CRLF and LF produced different values for the same script. Checksums
  are now computed over the LF form, and an older CRLF-era record is quietly rewritten to it.
- **Instances sharing a control database did not serialize their migrations.** The PostgreSQL advisory
  lock key was derived from `string.GetHashCode`, which is randomized per process, so every instance
  computed a different key. SQL Server's `sp_getapplock` also treated return code 1 - granted after
  waiting - as failure, aborting a waiting instance during a rolling deploy. SQL Server migrations now
  run inside a transaction, matching PostgreSQL.
- **The per-phase timing breakdown counted streaming twice**: the database phase spanned the whole
  execute-and-stream block while the streaming phase measured part of the same span.
- **Switching the admin's language orphaned its grid state.** Flare keys a column's filter and sort by
  its title unless given an id, and no grid set one - so with localized titles, filtering a grid and then
  switching language left it filtered while the filter box read empty. Every column now carries a stable
  id.
- A batch of audit findings: races in the SQL Server upserts, personal access tokens surviving a password
  change, introspection / health / circuit-breaker errors handing exception text to clients, CORS
  allowing any method, PostgreSQL timeout classification reading the wrong exception, and an uncapped
  import batch.

### Changed

- **Concurrent callers for one cache key now cost one database call, not one each.** They each used to
  miss and each execute the same procedure, so the cache only began absorbing load once the first
  response had been stored - the moment it helps least, because none of them can hit it yet. The first
  caller now runs the procedure and the rest wait for its bytes.
- **BREAKING (third-party cache implementations): the cache store moved off the response path.**
  `IResponseCache.SetAsync` now takes a built `CachedResponse` and returns nothing, where it used to take
  raw bytes and return the entry it had built. The engine computes the entity tag itself, so it can set
  `ETag` and answer `If-None-Match` without waiting for the store, and hands the entry to the cache
  without awaiting it. It is passed `CancellationToken.None`: the entry outlives the request that
  produced it, so one client giving up must not discard a payload others are waiting on.
- **Hot-path work**, from an audit of the data plane: the metrics rings no longer take a process-wide
  lock per request; validation regexes are cached, so the sixteenth configured pattern no longer falls
  off `Regex.Cache` and recompiles on every request; a table-valued parameter's content token is built
  only when the cache key or parameter capture will read it, instead of walking every cell on every
  request; column names are pre-encoded once per result set instead of being re-escaped per row; and the
  route key, claim dictionary, scope check, vary-by sort and per-request service lookups stop allocating.
- **Flare 0.2.0 -> 0.4.0**, and the logs timing bar is now a `FlareMeter` - the component this project
  had filed an issue for. 0.4.0's breaking change (`FlareZone` split into `FlareZone` and
  `FlareMeterSegment`) does not reach Weir, which uses no slider, progress zone, pagination or rating.
- **The admin no longer hand-rolls browser interop.** Clipboard, downloads, token storage, file upload
  and the PWA update check all go through Flare's services; `IJSRuntime` is gone from the admin. Token
  storage now JSON-encodes its values under the same keys, so **upgrading forces a one-time re-login**.
- Runtime, Flare and test tooling bumped (.NET and Microsoft.Extensions 10.0.9 -> 10.0.10,
  Microsoft.NET.Test.Sdk 18.8.1, Spectre.Console 0.57.2, Microsoft.SourceLink.GitHub 10.0.301).
- `NU1900` no longer fails the build. It means the vulnerability-advisory source could not be reached,
  which is not a defect in the code being built - the same reasoning that already excluded NU1901-NU1904.

### Security

- The response cache is now bounded. It always computed a size per entry, but the backing memory cache
  was created without a size limit, which makes that size inert - so entries only ever left on TTL and an
  endpoint with a high-cardinality `VaryByParameters` could grow the cache until the process ran out of
  memory. A new runtime setting, `ResponseCacheMaxBytes` (default 128 MiB; zero means unlimited, now an
  explicit opt-out rather than an accident), caps the total bytes cached payloads may occupy; it is seeded
  from `Weir:DataPlane` and editable on the admin **Settings** screen. Once full, the least recently used
  entries are evicted to make room, and a payload larger than the cap is never cached. The response cache
  owns a private, bounded memory cache: a size limit applies to a whole `MemoryCache` instance and, once
  set, makes every entry declare a size, so bounding the shared instance would break its other consumers
  (for example the API-key authenticator).

## [1.0.5] - 2026-07-13

### Changed

- Flare (the admin UI component library) updated 0.1.9 -> 0.2.0. The release adds `FlareSlider` colored
  zones and keyboard events across the field family, restores the field focus indicator, and improves the
  in-box theme fidelity (Fluent / Material state layers, the Visual Studio switch geometry). Its breaking
  changes are theme-authoring only (new required `InputTokens` / `StateTokens` fields when a theme
  constructs those tokens directly); Weir's Command Center theme derives from the in-box Visual Studio
  theme via `with`, so it inherits them and needed no change.

### Added

- A **sample CLI client and load tester** under `samples/client/Weir.Sample.Client` (`weir-sample`),
  built on Spectre.Console. It calls the sample endpoints over HTTP with an API key, exactly as an
  external consumer would. Two command families: the widgets sample (`samples/sqlserver/schema.sql`) -
  `list`, `get`, `create`, `import` (table-valued parameter) - and the demo / orders sample
  (`samples/sqlserver/demo-database.sql`, `weir-demo.endpoints.json`) - `products`, `product`, `orders`,
  `order` (two result sets), `create-order` (table-valued parameter, output params + return value) and
  `customer-stats` (output params); plus a generic `call` that prints the raw envelope. Launched with just
  a URL and key (no command) it opens an **interactive shell** that stays open for request-after-request
  use; given a command up front it runs one-shot for scripts / CI. A `load` command drives concurrent
  requests against any endpoint (`--concurrency`, `--duration` or `--requests`, `--warmup`) and reports
  throughput and latency percentiles (p50 / p90 / p95 / p99) plus a status-code breakdown, preflighting one
  request so a bad URL / key / route fails fast. Not packed or shipped in the image; documented in
  `samples/README.md`.
- **Forced cache purge** for cached data-plane responses, from the admin UI and over the admin API for
  CI/CD. The Endpoints grid gains a **Purge cache** action (shown when caching is enabled) that clears one
  endpoint's cached responses. `POST /admin/api/endpoints/{id}/cache/purge` does the same by id, and
  `POST /admin/api/cache/purge` invalidates in bulk with `AND`-combined, case-insensitive filters: `route`,
  `connection` (a database on a server), `schema`, `object` (procedure / function name) and `provider`
  (the connector behind an endpoint's connection); with no filter it purges every endpoint. Both return
  `{ matchedEndpoints, purgedRoutes }`, are `AdminOnly`, and are audited under `cache.purge`. Purging clears
  rendered responses only - it never changes an endpoint definition - and the cache refills on the next call.

## [1.0.4] - 2026-07-13

### Changed

- NuGet package ids are now prefixed `FrigaT.Weir.*` (for example `FrigaT.Weir.Core`). The bare `Weir`
  id prefix is reserved on nuget.org by another owner, which silently blocked every publish. Only the
  package ids change: assemblies, namespaces, project references and the container image stay `Weir.*` /
  `weir`, so a consumer runs `dotnet add package FrigaT.Weir.Abstractions` and still writes
  `using Weir.Abstractions`.

## [1.0.3] - 2026-07-13

### Added

- A **SQL Server control-plane provider** (`Weir.ControlPlane.SqlServer`, `Provider=SqlServer`), the third
  `IControlPlaneStore` backend alongside SQLite and PostgreSQL. It mirrors the PostgreSQL provider in
  T-SQL (bounded `nvarchar` keys, `bit`/`IDENTITY`, `UPDATE ...; IF @@ROWCOUNT = 0 INSERT` upserts,
  `OFFSET/FETCH` pagination) and serializes migrations across instances with `sp_getapplock`, so - like
  PostgreSQL - it is valid for high-availability deployments (the host does not reject it under
  `Weir:HighAvailability`). Verified end-to-end against a live SQL Server and covered by a
  Testcontainers.MsSql integration test.

## [1.0.2] - 2026-07-13

### Added

- Published-artifact presentation. Every packable library now embeds a shared brand README and the
  Weir mark, so the nuget.org pages render a description and an icon instead of warning that the
  readme is missing; the release workflow syncs `build/dockerhub-overview.md` as the Docker Hub
  repository overview and short description; and both READMEs carry a Docker Pulls badge. The NuGet
  changes apply from the next published version, since versions already on nuget.org are immutable.

### Fixed

- The Docker Hub image namespace is `frigat/weir`: the Docker Hub account is `frigat`, not the GitHub
  owner `jrfrigat`. Corrected in the Docker Hub overview and the NuGet package README; the release
  workflow already derives the image from the `DOCKERHUB_USERNAME` variable.

### Changed

- The internal design mockups (`design/`, the weir-http and weir-http2 HTML prototypes with their
  screenshots and support scripts) and the two-plane architecture ADR
  (`docs/adr/0001-two-plane-architecture.md`) are removed from the repository.

## [1.0.1] - 2026-07-12

### Added

- The release workflow also pushes the container image to Docker Hub alongside GHCR, in the same
  build. The Docker Hub tags and the Docker Hub login are included only when the `DOCKERHUB_USERNAME`
  repository variable is set, so a release keeps working with GHCR alone when Docker Hub is not
  configured.

### Fixed

- The GHCR image name is lowercased in the release workflow. `github.repository` preserves the
  repository's case (`jrfrigat/Weir`) and GHCR rejects an uppercase repository path, so the image
  push failed with "repository name must be lowercase".

## [1.0.0] - 2026-07-12

### Security

- The local Claude Code config directory (`.claude/`) is now git-ignored. Its `launch.json` carries a
  machine-specific dev connection string (with a password), so it must not be committed; the demo
  `docker-compose.override.yml` was already ignored for the same reason.
- Admin sessions now use short-lived access tokens plus refresh tokens. The access-token default drops
  from 60 to 30 minutes; sign-in also returns a long-lived, revocable refresh token, stored only as a hash
  in a new `AdminRefreshTokens` table (SQLite and PostgreSQL). `POST /admin/api/auth/refresh` exchanges it
  for a fresh access token and rotates the refresh token (the used one is revoked); `POST /admin/api/auth/logout`
  revokes it on sign-out; and a password change revokes all of an admin's refresh tokens (on top of the
  existing token-version bump). The admin PWA refreshes transparently: its HTTP handler renews an expired
  access token and replays the request once. Expired and revoked tokens are pruned in the background.

- The admin sign-in throttle is now persisted in the control plane instead of per-instance memory, so a
  lockout survives a restart and is shared across every instance in an HA deployment (an attacker can no
  longer reset their failed-attempt count by waiting for a redeploy or hitting a different node). Backed by
  a new `LoginThrottle` table (SQLite and PostgreSQL migrations) with an atomic record-failure step, an
  async `ILoginThrottle`, and background pruning of stale rows. Throttling stays keyed by source IP.

- Admin JWTs are now revocable. Each token carries a `ver` claim stamped from the account's token
  version, and every request re-checks it against the store; changing an admin's password (which bumps
  the version) or disabling the account rejects all previously issued tokens immediately, instead of
  leaving them valid for up to the full access-token lifetime. Backed by a new `AdminUsers.TokenVersion`
  column (SQLite and PostgreSQL migrations) and `IControlPlaneStore.FindAdminByIdAsync`.
- Personal access tokens are bounded: a per-admin cap (`Weir:Admin:MaxTokensPerAdmin`, default 20) and an
  optional deployment policy requiring every token to have an expiry (`Weir:Admin:RequireTokenExpiry`).

- Cache-key correctness (data disclosure): a `VaryByParameters` entry that named a table-valued or
  output parameter previously keyed the response cache on NULL for every caller, so distinct requests
  could collide onto one entry and serve one caller another caller's data. The binder now records a
  content token for table-valued parameters (so varying by a TVP keys on its rows), and `CacheKey`
  refuses to build a key when a vary-by name did not produce a keyable value (disabling caching for
  that call rather than risking a collision).
- Introspection routes (`GET /admin/api/introspect/{connection}/objects` and `.../parameters`) now
  require the `AdminOnly` policy - they were reachable by read-only viewers and open real database
  connections. The connection-health route redacts driver exception text (which can disclose server /
  database / login names) for non-admin callers while still showing status.
- The shipped default data connection no longer sets `TrustServerCertificate=True`; the dev-only value
  moved to `appsettings.Development.json` so a promoted `appsettings.json` does not disable TLS
  certificate validation.
- Safe-by-default data-plane limits: `Weir:DataPlane:MaxRows` and `RequestTimeoutSeconds` now default
  to non-zero values, and new `MaxTvpRows` (table-valued-parameter row cap) and `MaxRequestBodyBytes`
  (enforced by Kestrel) guard against unbounded bodies. `Weir:Security:DefaultApiKeyRateLimitPerMinute`
  applies a default limit to keys that set none, and the per-key rate limiter now evicts stale windows.
- Startup options validation (`ValidateOnStart`) for the data-plane limits, audit queue, admin lockout
  and JWT lifetime, so misconfiguration fails fast instead of surfacing as runtime errors.
- Admin sign-in throttling is keyed by source IP rather than username, so a bad-password flood cannot
  lock a real admin out; login verifies against a decoy hash for missing accounts to remove the
  username-enumeration timing oracle; throttle state is bounded to prevent unbounded memory growth.
- Passwords (bootstrap and API-created) must be at least 8 characters; unknown roles are rejected
  rather than silently promoted to `Admin`; revoking or creating an API key immediately evicts the
  authentication cache; in Production the JWT signing key must be at least 32 characters.

### Changed

- Dependencies updated to their latest stable versions ahead of the first release, including major
  bumps: Microsoft.Data.SqlClient 6 -> 7, Npgsql 9 -> 10, Serilog.AspNetCore 8 -> 10, Serilog.Sinks.File
  6 -> 7, StackExchange.Redis 2 -> 3, Microsoft.NET.Test.Sdk 17 -> 18 and xunit.runner.visualstudio
  2 -> 3, plus patch/minor bumps across Dapper, the ASP.NET Core packages and Testcontainers. No code
  changes were required beyond moving the Testcontainers image name into the builder constructor.
- The package and repository URLs now use the canonical lowercase repository path
  (`github.com/jrfrigat/weir`).
- Admin audit entries now carry a description of what changed, not just the action category. A settings
  change lists each changed field with its old and new value; endpoint create / update / delete / import
  and both sync routes name the affected endpoint (method, route and object) or summarize the parameter
  changes; and the endpoint import and "try it" invoke routes, previously unaudited, are now recorded, so
  every administrative action lands in the audit log.
- The endpoint editor now exposes the full caching policy in a **Caching** section: enable/disable,
  TTL, vary-by-parameter selection (toggle the endpoint's parameters that should form the cache key)
  and vary-by-API-key. The policy was always stored and honoured; it is now editable in the UI instead
  of only via import. Endpoint cache and logging config, like the runtime settings, is read from an
  in-memory snapshot on the request hot path (the endpoint catalog and `IRuntimeSettings`), loaded from
  the control plane at startup and refreshed in memory when saved from the admin panel, so a data-plane
  call never reads configuration from the database.
- The endpoint editor's **Database** tab now shows the mapped endpoint's method and route for each
  database object (a clickable chip that opens the endpoint), instead of a bare "linked" marker.
- New app icon. One mark is now used everywhere: a "W" gateway where databases (three hollow rings on
  top) flow down through the W and merge onto a gateway rail (the stacked bars at the bottom), in the
  Command Center palette (cyan `#4fd6c9` to accent `#4ea1ff` on the dark `#131416` surface), replacing
  the previous water-weir art and its unrelated blue palette. The favicon (`favicon.svg`) is the source
  of truth; the installed-app icons (192 / 512 / maskable / apple-touch), the README banner, the brand
  logo (`assets/logo.svg`) and the GitHub social-preview image (`assets/social-preview.svg` / `.png`)
  were all regenerated to match it, and the app bar and login card now render the same mark as an inline
  SVG (`WeirMark`) sized for on-surface display, replacing the borrowed Material `hub` glyph. The
  manifest and `theme-color` stay aligned to the app background.
- Overlay drawers (Edit endpoint, the test console, the request-log detail) now inset their content
  horizontally to match the header, like a FluentUI2 / Visual Studio 2026 panel. Flare's default left
  the drawer content edge-to-edge (`padding: spacing-4 0`), so fields ran into the panel edge.
- The PWA "new version available" notice is now a Flare snackbar toast (bottom-right, in the app
  theme), matching the Flare Gallery pattern, instead of a full-width top banner: a single **Update**
  action activates the waiting service worker and reloads onto the new build. The host now serves the
  PWA control files (`service-worker.js`, `service-worker-assets.js`, `register-sw.js`, the manifest)
  with `Cache-Control: no-cache` so a browser cannot keep serving a stale worker and miss the update.
- Overview and per-endpoint latency percentiles (p50 / p95 / p99) are now windowed, not lifetime. The
  latency histogram moved into the per-second ring, so it decays over a trailing five-minute window and a
  slow spike no longer pins p95 forever; all three percentiles are read from one self-consistent windowed
  histogram per snapshot. Lifetime counters (total calls, errors, cache hits, mean) are unchanged.
- The audit log supports keyset (seek) pagination. `AuditQuery` accepts an `AfterId` cursor and the
  admin `GET /admin/api/audit` an `afterId` query parameter; passing the last id of a page fetches the
  next page with `WHERE Id < @AfterId ORDER BY Id DESC`, which stays fast as the table grows and never
  skips or repeats rows when entries are inserted between fetches (offset paging still works when no
  cursor is given). The admin Audit screen now has a "Load older" control that walks pages by cursor.
- The PostgreSQL connector now draws connections from a pooled `NpgsqlDataSource` cached per connection
  string (the driver's recommended pooling entry point) instead of constructing a fresh `NpgsqlConnection`
  per call, on both the data-plane execute path and the admin introspection reads. The connector disposes
  its data sources on shutdown.
- The streaming JSON writer now uses typed `DbDataReader` getters (`GetInt32` / `GetInt64` / `GetDouble`
  / `GetDecimal` / `GetDateTime` / `GetGuid` / ...) instead of the boxing `GetValue` on the row hot path.
  Each column's value-writer kind and name are resolved once per result set from its field type and reused
  for every row; unknown or provider-specific types fall back to the previous boxed path, so the emitted
  JSON is byte-for-byte identical.
- Response compression (Brotli / gzip, negotiated from `Accept-Encoding`) is enabled for the data-plane
  JSON result sets and problem+json errors.
- Every admin mutation is now audited: endpoint create / update / delete / import, scope upsert / delete,
  admin create and password reset, and settings changes join the already-audited key and token actions
  and sign-ins, each recording the acting admin and the affected resource. The data-plane forbidden and
  rate-limit paths, and admin sign-in failures / lockouts, are also logged as security events.
- Destructive admin actions now confirm before running: deleting an endpoint, revoking an API key and
  deleting a scope each open a `Discard`/`Delete`-style confirm (via `IDialogService`) naming the target,
  so a stray click can no longer drop config or break a live caller.
- The scopes table shows how many keys carry each scope and how many endpoints require it, matching the
  Command Center design and surfacing whether a scope is safe to delete.

### Fixed

- A truncated (row-capped) response is no longer written to the response cache; it was previously
  cached for the full TTL, so later callers silently received partial data as if complete.
- SQLite control-plane migrations now run each migration and its version bump in one transaction, so a
  crash mid-migration rolls back cleanly and re-runs instead of leaving the schema half-applied (which
  could break a non-idempotent `ALTER TABLE ADD COLUMN` on the next start). Every SQLite connection now
  applies `PRAGMA busy_timeout` (configurable) so concurrent writers wait for the lock instead of
  failing with `SQLITE_BUSY`, and `PRAGMA foreign_keys=ON` to enforce referential integrity.
- Broken switch/toggle rendering. Under the Visual Studio / Command Center theme the switch showed a
  circular thumb taller than its rail (the ball bulged out of the track), because the theme's design
  reference sets a compact FluentUI2-size rail (40x20) but kept the Material Design thumb sizes (a 24px
  "on" thumb in a 20px rail). Weir now sets FluentUI2-consistent thumb tokens so the handle fits the
  rail (a proper Fluent toggle). Filed upstream as a Flare theme bug; the workaround is removed once the
  VS theme ships consistent switch tokens.
- Admin data grids that render nothing. Several admin screens (keys, scopes, admins, account tokens,
  the dashboard endpoint feed and the endpoint editor's Database object browser) declared their
  `FlareColumn`s as bare children of the grid instead of inside its `<Columns>` fragment, which Flare
  silently ignores - the grid produced rows with no cells, so the page looked empty even though the data
  loaded. Every grid now wraps its columns correctly, so the Database tab and the key/scope/admin lists
  populate as expected.
- Response cache keys are now collision-resistant: values are type-tagged and every keyed segment is
  length-prefixed, so distinct binary values (previously all "System.Byte[]") and delimiter-bearing
  strings no longer collapse to one key and serve the wrong caller's cached response.
- Editing or deleting an endpoint now evicts its cached responses (new `IResponseCache.RemoveByPrefixAsync`)
  instead of serving stale JSON until the TTL expires.
- Duplicate enabled routes are logged on catalog load instead of one endpoint silently disappearing.
- Connectors drain any unread result sets before completing, so output parameters and the return value
  are captured even when a response is row-capped (`"truncated": true`).
- The dashboard requests-per-second is scaled by actual uptime during the first minute; time-series
  windows are clamped to the ring capacity so a long window no longer double-counts; latency
  percentiles are computed from a self-consistent counter snapshot.
- Control-plane stores no longer leak a connection object when opening fails, translate a duplicate
  method+route into HTTP 409, throttle last-used writes on the hot auth path, and normalize audit
  timestamps to UTC for correct range queries.
- Data-plane requests with a chunked body (no `Content-Length`) are read instead of silently dropped;
  driver and configuration error text is no longer echoed to callers; a mid-stream failure aborts the
  connection instead of emitting a truncated `200 OK`.
- Admin PWA hardening: a malformed stored token can no longer brick the app, `returnUrl` is validated
  against open redirects, the dashboard refresh timer no longer touches a disposed component, and a
  401 for an authenticated request signs the session out.
- Endpoint "Test" drawer now shows the response: it was binding the JSON to a non-existent `Code`
  attribute on `FlareCodeBlock` (the parameter is `Value`), so a successful invoke rendered an empty
  Response panel. The pretty-printed envelope now appears as expected.

### Added

- A "view source" GitHub link in the admin app bar, on the right just before the account menu, opening
  `github.com/jrfrigat/weir` in a new tab. Rendered as authored brand art (`GitHubIcon`), since Material
  Symbols carries no brand glyphs.
- Release-oriented documentation: the README now carries CI / license / .NET badges and an **Install**
  section (pull `ghcr.io/jrfrigat/weir` or add the library packages), the Deployment doc documents the
  published GHCR image, and CONTRIBUTING documents the tag-driven release pipeline and exactly what ships
  to NuGet versus the container image. All bilingual (English and Russian) where applicable.
- The release workflow now publishes NuGet packages via **Trusted Publishing** (OIDC), exchanging a
  GitHub token for a short-lived NuGet key through `NuGet/login` instead of storing a long-lived
  `NUGET_API_KEY` secret (it reads the account name from a `NUGET_USER` repository variable). It also
  creates the GitHub Release from the tag (auto-generated notes plus the packed `.nupkg` files).
- Data-plane request log. Every call is recorded off the hot path (route, method, object, connection,
  timing, database time, rows, cache hit, status and caller), viewable on a new admin **Logs** screen
  with keyset paging and slow-only / errors-only filters. A call is flagged **slow** when it exceeds its
  endpoint's rolling average by a threshold percentage; the threshold is a global setting
  (`SlowRequestThresholdPercent`) that an endpoint can override. Per endpoint, request **parameters** and
  the response **result** can be captured (off by default, since they can hold PII; the result capture is
  size-capped) and are shown in a per-call detail panel that also lists the endpoint's average for
  context. The **Dashboard** endpoint feed and the **Endpoints** list link straight into the log filtered
  to one endpoint. Backed by a new control-plane `RequestLog` table (SQLite and PostgreSQL) with
  background writing and retention pruning (`RequestLogRetentionDays`), a per-endpoint logging policy
  stored with the endpoint, and the global request-log settings surfaced in the admin Settings screen.
- Endpoint filtering by scope and by key, in the admin endpoint list. The list can be narrowed to
  endpoints that require a chosen scope, and/or that a chosen API key could actually reach (the key must
  hold every required scope and carry a resource grant that matches the procedure - the same rule the
  data plane enforces on a live call). Export and the generated OpenAPI document both honour the active
  filter, and the OpenAPI route accepts `?key=` / `?scope=` so a consumer can be handed a document
  describing exactly the surface their key can call (the document title notes the audience).
- A shared page-header component gives every admin screen the same title, description and action-button
  layout, so the heading row no longer shifts position or size from page to page.
- Connector-execution and data-plane end-to-end tests, plus a PWA smoke test. The e2e tests spin up a
  real PostgreSQL database with Testcontainers and exercise the full data path - the connector executing a
  table-valued function and streaming rows, and the engine binding parameters, executing, streaming the
  JSON envelope and serving a cache hit with a matching ETag. They are Docker-gated (opt-in via
  `WEIR_CONTAINER_TESTS=1`) so a local run without Docker still passes. The PWA smoke test validates the
  web manifest, its declared icons, the service worker and the index wiring, guarding against a
  non-installable build.

- High-availability guardrail and cross-instance metrics story. A new `Weir:HighAvailability` flag
  asserts a multi-instance deployment: when set, the host refuses to start on the single-node SQLite
  control plane and requires the shared PostgreSQL control plane, so instances cannot silently diverge on
  per-node metadata. The deployment docs now document the cross-instance metrics model - the built-in
  dashboard is per-instance, and a fleet-wide view comes from exporting the `Weir` (and `Npgsql`) meters
  over OTLP to Prometheus / an OpenTelemetry backend that aggregates across instances.

- Distributed rate limiter (Redis) for HA. Setting `Weir:RateLimit:RedisConnectionString` switches the
  per-API-key limiter from the default in-memory (per-instance) limiter to a Redis-backed one that counts
  requests in a shared per-key, per-minute window, so one limit applies across every instance instead of
  N times over. It fails open (allows the request) with a logged warning if Redis is briefly unreachable.
  The limiter interface is now async; the in-memory limiter is unchanged in behaviour.

- Control-plane backup/export. A new AdminOnly, audited `GET /admin/api/export` returns a portable JSON
  snapshot of the configuration - endpoint definitions, scopes, runtime settings, and the non-secret
  inventory of API keys and admin accounts (no key or password hashes). The admin **Settings** screen has
  a "Generate export" action that downloads it. Secrets are excluded by design, so it is a configuration
  and inventory backup; full disaster recovery still uses a database-level snapshot of the control store.

- Control-plane migration checksums. Each applied migration's SHA-256 is recorded in a new
  `SchemaMigrations` table; on startup the store verifies every already-applied migration against the
  shipped script and fails fast with a clear error if one was edited or the history was tampered with
  (shipped migrations must never change). Databases created before this feature have their checksums
  backfilled on first start. Implemented for both SQLite and PostgreSQL.

- Database-error classification in telemetry. Each connector maps a driver failure to a provider-agnostic
  category (timeout / deadlock / constraint / connection / other) from its error codes; the engine records
  it on the call context and the OpenTelemetry observer emits a `weir.db.errors` counter tagged by route
  and category and adds the category to the failure span. The `Npgsql` meter is now also subscribed by the
  OTLP exporter, surfacing PostgreSQL connection-pool telemetry (idle / busy connections, saturation).

- Per-connection resilience for the data plane: a concurrency bulkhead and a circuit breaker, one per
  data connection. The bulkhead caps how many executions may run at once against a connection and rejects
  excess fast with HTTP 503 (never queueing onto a saturated database); the breaker trips after a run of
  connection failures and short-circuits with HTTP 503 until a reset window elapses and a probe succeeds.
  Client-side outcomes (validation errors, cancellations, bulkhead rejections) never trip the breaker.
  Both are runtime settings on the admin **Settings** screen (`MaxConcurrentRequestsPerConnection`,
  `CircuitBreakerFailureThreshold`, `CircuitBreakerResetSeconds`), seeded from `Weir:DataPlane` and applied
  without a restart.

- Per-endpoint toggle to suppress SQL informational messages. When an endpoint sets `SuppressMessages`,
  the response envelope's `messages` array is always empty, so chatty `PRINT` / notice / info diagnostics
  never reach callers (the property stays present for a stable envelope). Editable in the endpoint editor
  and backed by a new `Endpoints.SuppressMessages` column (SQLite and PostgreSQL migrations).

- Conditional GETs and cache validators for cache-eligible reads. `WeirEngine.ExecuteAsync` now returns
  response metadata (cache-hit, a strong `ETag` derived from the exact response bytes, `max-age` and the
  truncated flag) and exposes the tag before the body is written. The data plane sets `ETag` and
  `Cache-Control: private, max-age=<ttl>` on cache-eligible GET responses and answers a matching
  `If-None-Match` (including `*` and weak `W/` tags) with a body-less `304 Not Modified` before streaming.
  Truncated (row-capped) and non-cache-eligible responses carry no validator, so a partial body is never
  revalidated against a complete one.

- The admin PWA is now installable and update-aware. It ships app icons (192, 512, a maskable variant
  and an apple-touch icon) and a populated web manifest, so browsers offer the install prompt (previously
  the manifest declared no icons and none existed). A new version of the app surfaces a "reload" banner
  instead of leaving the cache-first service worker serving a stale build until every tab closes, and an
  offline banner appears when the browser goes offline. The layout now wraps pages in an error boundary
  that recovers on navigation, the dashboard has a heading (so focus-on-navigate works), and the admins
  list has an empty state.

- Real-time admin dashboard over SignalR. A secured hub (`/hubs/dashboard`, authenticated admins only)
  and a background broadcaster push a metrics snapshot every couple of seconds and a connection-health
  update on a slower cadence, so the dashboard no longer polls four HTTP endpoints every three seconds
  per open tab; broadcasts are skipped when no dashboard is connected. The Blazor client subscribes with
  automatic reconnection and falls back to the previous polling if the hub is unreachable. The JWT
  handler accepts the token from the `access_token` query parameter for the WebSocket handshake.

- File logging via Serilog, configured from `Weir:Logging`: a rolling file sink whose directory,
  rolling interval, size limit, retained-file count / time limit, format (human-readable text or
  compact JSON) and minimum level are all configurable, plus an optional console sink. Each request
  emits one structured summary line and carries a correlation id (`X-Correlation-ID`, generated when
  absent and echoed back) attached to every log event for the request. Security events - failed
  sign-ins, lockouts, scope/grant denials, rate-limit hits and settings changes - are logged. The
  logging configuration is surfaced read-only on the admin Settings screen.

- Audit retention: a background service prunes audit entries older than the runtime
  `AuditRetentionDays` setting (editable on the Settings screen; zero keeps history forever), bounding
  the audit table's growth. `IControlPlaneStore.PruneAuditAsync` implements it for SQLite and
  PostgreSQL. The data-plane audit queue now counts and warns about dropped entries under load instead
  of dropping them silently.

- Runtime system settings, editable from the admin panel and persisted in the control plane. A new
  **Settings** screen (and `GET` / `PUT /admin/api/settings`) tunes the data-plane row cap, request
  timeout, table-valued-parameter row cap and the default per-key rate limit without a restart; the
  values overlay the `appsettings.json` seed, survive restarts and reach every instance sharing a
  control plane. Restart-required values (the request body cap) are shown read-only. Updates require
  the Admin role and are audited. Backed by a single-row `Settings` table with SQLite and PostgreSQL
  migrations, an `IRuntimeSettings` service, and `IControlPlaneStore.Get/SaveSettingsJsonAsync`.

- Personal access tokens for admin accounts - long-lived, revocable tokens for scripted / CI-CD access
  to the admin API (for example, re-syncing an endpoint's parameters on deploy). An admin creates and
  revokes their own tokens under **Account -> Access tokens** or via `POST` / `DELETE
  /admin/api/account/tokens`. A token (`weadm_...`, sent as a `Bearer` header) authenticates as its
  owning admin with that admin's current role; only a SHA-256 hash and a short prefix are stored, and
  the admin API accepts either a token or a login JWT. Backed by a new control-plane table with SQLite
  and PostgreSQL migrations.

- `POST /admin/api/endpoints/sync` now accepts `schema` and `object` query filters in addition to
  `connection`, so a CI/CD job can re-sync a specific database (a named connection), a schema, or a
  single procedure by name without needing the endpoint's id.

- Admin UI redesigned as a dark, dense "Command Center" ops console - top-nav tabs, a live status
  ribbon, a monospace service-metrics readout, FlareChart sparklines and a live feed on the
  dashboard; data grids, right-side editor / test drawers and a create-key dialog on the other screens.
  - Rebuilt entirely on Flare components (`FlareLayout`/`FlareLinkTabs` shell, `FlareDataGrid`,
    `FlareDrawer`, `FlareDialog`, `FlareDescriptionList`, `FlareChart`, `FlareCode`/`FlareText.Mono`,
    fields, chips) with no bespoke design-system CSS or SVG - only the pre-Blazor boot splash and the
    Blazor error bar remain.
  - A single fixed theme: the **Visual Studio 2026** geometry recoloured with a **Command Center**
    palette (cyan on near-black), dark-only. No runtime theme or light/dark switcher - the ops console
    has one look. The signed-in user's name in the app bar is a menu (Account / Sign out).
  - Flare packages updated to 0.1.9; the dashboard throughput / latency sparklines now use `FlareChart`
    (`Sparkline` + `Area`), removing the last hand-authored SVG from the admin. The service-metrics rail
    is content-width beside full-width charts (`FlareStack.StretchLast`).
  - Adopted 0.1.8 overlay features: the create-key dialog carries a close button and guards accidental
    dismissal (Escape / scrim / close) of a partly-filled form with a "Discard key?" confirm via
    `IDialogService` (`FlareDialogProvider`); icon-only controls such as the TVP remove-column button now
    carry a `FlareTooltip`.
  - Adopted 0.1.9 first-class parameters and retired the last two Style-only escape hatches: the dashboard
    sparklines use `FlareChart`'s new fixed-pixel `Height` in `Sparkline` mode (`Height="120"`), dropping
    the `.flare-chart--sparkline` app-CSS height override; the app bar uses `FlareLayoutAppBar.Height`
    plus the `--flare-layout-appbar-bg` token (and the now-default bottom border) instead of inlining
    height / background / border. The admin no longer reaches into any Flare component's internals.

- Plugin system for extending a running image without rebuilding it:
  - `IWeirPlugin` entry point in `Weir.Abstractions` - a plugin registers services (most commonly an
    `IDbConnector`) into the host.
  - Plugin loader that loads assemblies listed in `Weir:Plugins:Paths`, isolating each plugin's
    private dependencies while sharing the Weir contract assemblies with the host.
  - A connector still works the compile-time way (reference the package, call `AddWeirX()`); the same
    code serves both the custom-host and drop-in models.
  - Sample MySQL connector (`samples/connectors/Weir.Connectors.MySql`) as a reference for authors,
    and an "Extending" guide (English and Russian).

- Production hardening:
  - The host refuses to start in Production without a stable `Weir:Jwt:SigningKey`.
  - Security response headers on every response (`Content-Security-Policy`, `X-Content-Type-Options`,
    `X-Frame-Options`, `Referrer-Policy`) plus HSTS outside Development; optional in-process HTTPS
    redirect via `Weir:Security:RequireHttps`. The default CSP is Blazor-admin compatible.
  - Admin sign-in lockout after repeated failures (`Weir:Admin:MaxFailedLogins` / `LockoutMinutes`).
  - Data-plane guards: a response row cap (`Weir:DataPlane:MaxRows`, marks `"truncated": true`) and
    an overall request timeout (`Weir:DataPlane:RequestTimeoutSeconds`, returns HTTP 504).
  - Kubernetes-style health endpoints: `/health/live` (process up) and `/health/ready` (dependencies).
  - Periodic endpoint-catalog reload (`Weir:ControlPlane:ReloadSeconds`) so instances in an HA
    deployment pick up metadata changes made elsewhere.
  - Concurrent PostgreSQL control-plane migrations are serialized with a session advisory lock.

- Per-API-key resource grants - a key can be limited to specific procedures by connection
  (server + database), schema and object, each level exact or `*` ("any"); a key can hold many
  grants and is allowed if at least one matches. A key with no grants stays unrestricted. Grants are
  edited under **Procedure access** when creating a key and are enforced on the data plane (403).
- Per-API-key rate limiting - enforces `RateLimitPerMinute` and returns HTTP 429 with a
  `Retry-After` header when exceeded.
- Per-connection health checks - each data connection is probed (SELECT 1) and surfaced at `/health`
  (as Degraded when unreachable), at `GET /admin/api/connections/health`, and on the dashboard.
- OpenTelemetry OTLP export - enabled by setting `OTEL_EXPORTER_OTLP_ENDPOINT`.
- Configurable CORS for browser data-plane clients via `Weir:Cors:AllowedOrigins`.
- Schema introspection - discover stored procedures / functions and auto-fill an endpoint's
  parameters from the database ("Discover from database" in the endpoint editor).
- Admin "try it" console - invoke an endpoint through the engine from the admin UI.
- Admin UI overhaul (enterprise, Aspire-style):
  - Redesigned dashboard - data-connection health cards up top (green / red status and the error
    text inline when a database is unreachable), compact metric tiles (adds p50 / p99 and uptime),
    smaller side-by-side charts, and a full per-endpoint telemetry table.
  - Endpoints page rebuilt on a single filterable data grid (sort, per-column filters, quick search,
    status pills) that unifies the database's objects with their endpoints: each row shows whether an
    endpoint is created, its route, sync changes inline (a **Changes** column, no separate result
    panel), and per-row actions (Test / Edit / Sync / Delete, or **Create** for an unmapped object
    pre-filled from it). The former database explorer and its separate page are folded in and removed.
  - A weir-branded favicon; the sidebar stays fixed while only page content scrolls; tidier account /
    sign-out footer.
  - Form-based test console - one typed input per parameter (with a row editor for table-valued
    parameters) instead of hand-written JSON, a Raw JSON toggle, and query / header / claim
    parameters are exercised too (admin invoke routes each value to its parameter source).
  - Account page - a signed-in admin can change their own password (verifies the current one) and
    see their role; the Admins page shows role and status badges and lets an Admin reset a password.
  - Every screen composed from Flare components (the shell is `FlareLayout` + `FlareLayoutDrawer` +
    `FlareNavMenu`; forms use `FlareField` / `FlareNumericField` / `FlareSelect` / `FlareCheckbox`;
    lists use `FlareDataGrid`; status uses `FlareChip`) so the admin tracks the Visual Studio light /
    dark theme with no bespoke design-system CSS -- `app.css` now holds only the pre-Blazor boot
    splash and the Blazor error bar. The Material Symbols icon font is self-hosted (no external CDN,
    works within a `font-src 'self'` CSP and offline).
  - Endpoint editor now round-trips precision / scale / default value / validation / header / claim,
    and Discover fills table-valued parameter columns.
- Sync from database - refresh one endpoint (row **Sync**) or every endpoint (**Sync all from
  database**) so their parameters match the current procedure signatures. The merge keeps each
  parameter's binding config and only updates the database-derived shape, adding new parameters and
  removing ones the database no longer declares; table-valued parameters and their columns are
  discovered too.
- Import / export of endpoint definitions (JSON) for promoting between environments.
- OpenAPI 3.0 document generated from endpoint metadata (`GET /admin/api/openapi.json` and an
  "OpenAPI" download in the admin UI) for generating typed data-plane clients.
- PostgreSQL data-plane connector (`Weir.Connectors.PostgreSql`) - invokes functions and stored
  procedures via Npgsql with output / INOUT parameter and notice-message support.
- PostgreSQL control-plane store (`Weir.ControlPlane.PostgreSql`) - a shared metadata store for
  high-availability deployments. Selectable via `Weir:ControlPlane:Provider` (`Sqlite` or `Postgres`).
- Opt-in data-plane auditing - each call is recorded as an audit entry through a non-blocking
  background writer. Enable with `Weir:Audit:DataPlane`.
- Transient connection-open retry in the SQL Server and PostgreSQL connectors - only the open is
  retried (before any command runs), so procedures are never invoked more than once.
- Release workflow (`.github/workflows/release.yml`) - on a `v*` tag, packs and publishes the
  library and connector NuGet packages and builds and pushes the host container image to GHCR.
- Samples (`samples/`) - SQL Server and PostgreSQL "widgets" schemas plus an importable
  `endpoints.seed.json` covering result sets, output parameters, return values and a TVP.
- Role-based access control for the admin UI - accounts are `Admin` (full access) or `Viewer`
  (read-only). Every change requires the `Admin` role; read-only endpoints stay open to viewers.
- PostgreSQL control-plane integration tests (Testcontainers) - opt-in via `WEIR_CONTAINER_TESTS=1`
  and run in CI, exercising migrations and the full store round-trip against a real database.

## [0.1.0] - 2026-07-10

Initial release.

### Added

- **Data plane**: metadata-driven HTTP endpoints that invoke SQL Server stored procedures /
  functions and stream the result as JSON directly from the data reader.
- **Response envelope**: a single consistent shape - `data` (array of result sets), `output`,
  `returnValue`, `rowsAffected`, `messages`. Errors use RFC 7807 problem+json.
- **Parameters**: body / query / route / header / claim / const sources, table-valued parameters
  (TVP), output and input-output parameters, return value, and per-parameter validation.
- **Caching**: per-endpoint result cache configured from the admin UI (TTL plus vary-by parameters).
- **Multi-connection**: one instance routes to many servers / databases / schemas via named
  connections.
- **Control plane**: SQLite store for endpoints, API keys, scopes, admin users and audit, behind
  `IControlPlaneStore` with idempotent migrations.
- **Security**: API keys with scopes for clients; local admin accounts with a bootstrap admin and
  JWT sessions for the admin UI.
- **Telemetry**: OpenTelemetry meter and activity source plus an in-memory aggregator that powers a
  built-in dashboard.
- **Admin PWA**: Blazor WebAssembly app built on Flare (Visual Studio 2026 theme) - login, live
  dashboard with charts, and CRUD for endpoints, keys, scopes, admins and audit.
- **Packaging**: multi-stage Dockerfile, docker-compose stack, and GitHub Actions CI.

### Security

- Pinned SQLitePCLRaw to 3.0.3 to resolve the NU1903 advisory on the transitive 2.1.11 native
  library; verified at runtime by the SQLite-backed tests.

[Unreleased]: https://github.com/jrfrigat/weir/compare/v3.2.1...HEAD
[3.2.1]: https://github.com/jrfrigat/weir/compare/v3.2.0...v3.2.1
[3.2.0]: https://github.com/jrfrigat/weir/compare/v3.1.0...v3.2.0
[3.1.0]: https://github.com/jrfrigat/weir/compare/v3.0.0...v3.1.0
[3.0.0]: https://github.com/jrfrigat/weir/compare/v2.3.1...v3.0.0
[2.3.1]: https://github.com/jrfrigat/weir/compare/v2.3.0...v2.3.1
[2.3.0]: https://github.com/jrfrigat/weir/compare/v2.2.0...v2.3.0
[2.2.0]: https://github.com/jrfrigat/weir/compare/v2.1.0...v2.2.0
[2.1.0]: https://github.com/jrfrigat/weir/compare/v2.0.0...v2.1.0
[2.0.0]: https://github.com/jrfrigat/weir/compare/v1.9.0...v2.0.0
[1.9.0]: https://github.com/jrfrigat/weir/compare/v1.8.0...v1.9.0
[1.8.0]: https://github.com/jrfrigat/weir/compare/v1.7.0...v1.8.0
[1.7.0]: https://github.com/jrfrigat/weir/compare/v1.6.2...v1.7.0
[1.6.2]: https://github.com/jrfrigat/weir/compare/v1.6.1...v1.6.2
[1.6.1]: https://github.com/jrfrigat/weir/compare/v1.6.0...v1.6.1
[1.6.0]: https://github.com/jrfrigat/weir/compare/v1.5.1...v1.6.0
[1.5.1]: https://github.com/jrfrigat/weir/compare/v1.5.0...v1.5.1
[1.5.0]: https://github.com/jrfrigat/weir/compare/v1.4.0...v1.5.0
[1.4.0]: https://github.com/jrfrigat/weir/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/jrfrigat/weir/compare/v1.2.0...v1.3.0
[1.2.0]: https://github.com/jrfrigat/weir/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/jrfrigat/weir/compare/v1.0.5...v1.1.0
[1.0.5]: https://github.com/jrfrigat/weir/compare/v1.0.4...v1.0.5
[1.0.4]: https://github.com/jrfrigat/weir/compare/v1.0.3...v1.0.4
[1.0.3]: https://github.com/jrfrigat/weir/compare/v1.0.2...v1.0.3
[1.0.2]: https://github.com/jrfrigat/weir/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/jrfrigat/weir/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/jrfrigat/weir/compare/v0.1.0...v1.0.0
[0.1.0]: https://github.com/jrfrigat/weir/releases/tag/v0.1.0
