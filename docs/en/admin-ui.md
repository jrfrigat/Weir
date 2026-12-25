# Weir - Admin UI

> [Русский](../ru/admin-ui.md) - [Getting Started](getting-started.md) - [Security](security.md)

Blazor WebAssembly PWA served by the Weir host at `/`; admin API under `/admin/api`. Every route
except `/login` requires a signed-in admin. Installable PWA; see [Install](#install-pwa).

## Dashboard

- **Data connections**: one card per target database: health state, provider, probe latency, inline
  error when unreachable.
- **Service**: requests per second, total requests, errors, error rate, in-flight requests, p50 / p95
  / p99 latency, cache hit ratio, process uptime.
- **Throughput and latency**: two charts over the recent window.
- **Endpoints**: per-endpoint table (route, object, count, error rate, p50 / p95 / p99, cache hit,
  last call). Row click opens **Logs** filtered to that route.
- **Updates**: real-time over the SignalR hub `/hubs/dashboard`; periodic HTTP polling when the hub
  is unreachable.
- **Hub authentication**: access token in the `access_token` query parameter; WebSocket cannot send
  an `Authorization` header.
- **Proxy for the hub**: exclude the `/hubs` query string from access logs and from `Referer`
  forwarding. Without this rule, keep the hub private; the dashboard falls back to polling.
- **Empty data plane**: zero metrics and flat charts until the first data-plane request; connection
  cards still report reachability.
- **Memory chart**: process resident memory (RSS), local response-cache payload, and optional total
  environment memory (physical RAM limited by container/job limit), in MiB.
  - Cache payload is already part of process memory; the lines are independent.
  - Cache payload excludes cache metadata, active response buffers and free buffer pools.
  - Entry count, configured cache budget and active buffer reservations appear separately.
  - With Redis and no local cache layer, local cache payload is zero; Redis server RAM is not
    included.
  - Unknown observations are gaps. Every series toggles through the legend; hiding total memory
    refits the axis.
  - Sampling: 1 s; history: 5 min per instance; SignalR and polling show the same history; restart
    starts a new history.

## Endpoints

- **Connection selector** (top right): lists stored procedures and functions of the selected
  connection.
- **Mapped status**: `endpoint`, `disabled`, or `no endpoint`.
- **Columns**: endpoint route (method + path), database object, changes since the last **Sync**,
  actions.
- **Actions with endpoint**: **Test**, **Edit**, **Sync**, **Delete**; **Purge cache** when caching
  is enabled.
- **Actions without endpoint**: **Params**, **Create** (pre-filled editor with discovered
  parameters).
- **Grid**: column sort, per-column filter, quick filter across all columns; shows mapped endpoints
  even when database introspection fails.

### Endpoint editor

Covers route, object, result mode, timeout, enabled flag, required scopes, parameters (source,
direction, type, size, precision / scale, TVP columns), caching and logging.

- **Caching**: enable/disable, TTL, cache-key inputs (toggle parameters as **vary by**; optional
  **vary by API key**; empty selection = one shared response per endpoint).
- **Logging**: per-endpoint request-logging policy; see [Logs](#logs).
- **Save**: reloads the server catalog immediately; no restart.

### Toolbar and editor actions

- **Test**: form console with one typed input per parameter (numbers, dates, checkboxes, TVP row
  editor); **Raw JSON** exposes the generated body; values route to query, header, claim and body
  sources; response shown formatted.
- **Discover from database**: fills parameters and TVP columns from the target object.
- **Sync** / **Sync all**: reconciles endpoints with current procedure signatures; keeps parameter
  binding config, updates database-derived shape, adds new parameters, removes dropped ones; report
  lists changes; missing objects are flagged, not deleted.
- **Filter**: narrow by required **scope** and/or **key** reachability (key must hold all required
  scopes and a matching resource grant). Count shows matching/total; **Export** and **OpenAPI**
  honor the active filter.
- **Export** / **Import**: endpoint definitions as JSON between environments; export writes the
  current filtered set.
- **OpenAPI**: OpenAPI 3.0 document from endpoint metadata; with a key or scope filter active,
  only that surface is emitted and named in the title.

## API keys

- List, create and revoke keys.
- Create dialog: name, scopes, procedure-access grants.
- Plaintext key: shown once after creation; not retrievable later.
- **Procedure access**: grants limit callable procedures by connection (server + database), schema
  and object; `*` matches any; empty list allows every procedure subject to scopes. See
  [Security](security.md).

## Scopes

Define and delete named permissions attached to keys and required by endpoints.

## Admins

- List and create admin accounts.
- Roles: `Admin` (full access) or `Viewer` (read-only), shown as badge with enabled / disabled
  status.
- `Admin` can reset another account's password inline. See [Security](security.md).

## Account

Reachable from **Account** in the account menu (top right, under the username).

- Username and role.
- Password change: verifies current password; available to every role.
- **Access tokens**: long-lived tokens for admin API calls from scripts and CI/CD.
  - Create: name and optional expiry; secret shown once.
  - Usage: `Authorization: Bearer weadm_...`.
  - Revoke at any time.
  - See [Security](security.md) for role mapping and CI/CD example.

## Audit

Recent audit entries, newest first: admin sign-ins and changes to endpoints, keys, scopes, admins,
settings. Details list changed fields and old/new values (`settings.update`), method/route/object
(`endpoint.upsert`), added/updated/removed parameters (`endpoint.sync`), and similar.

## Logs

Data-plane request history, newest first: time, method, route, target object, status, total
duration, database time, rows returned, calling key.

- **Slow flagging**: warning marker when duration exceeds the endpoint's rolling average by the
  threshold percentage; threshold is a global setting with per-endpoint override. **Slow only** and
  **Errors only** filter the grid.
- **Drill-in**: endpoint row on **Dashboard**, or **Logs** action on **Endpoints**, opens this page
  filtered to that endpoint.
- **Detail**: row click opens a panel with full timing (including endpoint average) and, for
  endpoints with capture enabled, request **parameters** and response **result**.
  - Capture is disabled by default (may contain PII); enabled per endpoint in **Logging**.
  - Result capture is size-capped.

## Settings

Runtime system settings, editable without restart; Admin role required; changes audited.

- **Data-plane limits**: row cap, request timeout, TVP row cap.
- **Response cache**: total payload budget and related cache limits; least-recently-used entries
  evict when full; zero means unlimited; changing clears the cache.
- **Rate limiting**: default per-key request limit when the key sets none.
- **Audit**: retention days; background pruning; zero keeps history forever.
- **Request log**: master switch, global slow threshold (percent above endpoint average), retention
  days.

Read-only, restart-required values shown on the same screen: request body-size cap and file-logging
configuration (directory, rolling, retention, format, level). Set in `Weir:DataPlane` and
`Weir:Logging`; applied at startup. See [Configuration](configuration.md).

## Install (PWA)

- Install control: browser address bar or browser menu.
- Update notice: snackbar toast (bottom-right, app theme) with **Update**; one click activates the
  new build and reloads.
- Offline banner: shown when the browser loses connectivity; last loaded data stays visible.
- Host requirements: serve `service-worker.js`, `service-worker-assets.js`, `register-sw.js` and the
  manifest with `Cache-Control: no-cache`; apply the same rule on any reverse proxy or CDN in front
  of Weir.

## Language

- Available languages: English and Russian.
- Picker: **translate** menu in the top bar and on the sign-in card.
- Storage: per-browser preference in `localStorage`; applied before first paint; survives reload and
  offline start.
- Default: browser language, then English.
- Switching: instant, no reload; does not touch the control plane; per-browser setting.
- Strings: `src/Weir.Admin/Resources/AdminStrings.resx` (English fallback) and
  `AdminStrings.ru.resx`, exposed through generated `AdminStrings`; rendering components derive from
  `LocalizedPage`.
- Add a language: add `AdminStrings.<code>.resx`, add code and native display name to
  `LanguageService.SupportedCultures`, rebuild.

## Theme

- **Theme**: single fixed theme; Visual Studio 2026 geometry; **Command Center** palette (cyan on
  near-black); dark mode default; light palette supported.
- **Startup**: applied by Flare theme service before first paint; no flash.
- **Layout**: fixed top navigation and status bar; scrolling content only.
- **Tokens**: `src/Weir.Admin/Theming/CommandCenterTheme.cs`.
  - `Layout.AppBarBg`: app-bar surface (`--flare-color-surface-container-low`).
  - `Tabs`: transparent outlined strip background, border and active background; zero radius;
    primary active color, indicator color and underline.
  - `CommandCenterPalette`: dark and light color-scheme roles.
- **Route tabs**: `FlareTabs` in `BarOnly` mode in the app bar; active index derived from the route;
  tab click navigates. Below `sm`, brand text and repository link are hidden through `FlareHidden`
  so route tabs remain visible beside language and account controls.
- **Page tabs**: `FlareTabs` with `TabsVariant.Outlined`; same flat underline treatment as route
  tabs (no Visual Studio flowing document-tab frame).
- **Components**: admin markup uses Flare components and Flare layout/typography parameters
  (`FlareStack`, `FlareText`, `FlareIconButton`, `FlarePopover` manual trigger, `FlareAlert`,
  `FlareCard`, `FlareTabs`, `FlareHidden`).
- **Custom CSS**: none in Blazor-rendered admin markup. `src/Weir.Admin/wwwroot/css/app.css` holds
  only pre-Blazor shell rules (boot splash, Blazor error bar, offline banner) using Flare color
  tokens; brand SVGs live in `Shared/WeirMark.razor` and `Shared/GitHubIcon.razor`.
