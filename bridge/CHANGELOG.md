# Changelog

All notable changes to the bridge, the `abp-mcp` npm package, are documented here. It is versioned separately
from the `AbpMcp` NuGet package, with tags `bridge-vX.Y.Z`.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.7.0] — 2026-12-23

The first npm release since 0.6.0. Version 0.6.1 was prepared but never published, so 0.7.0 is the release that carries
its fixes from a security review of gateway mode and `run_code` (under Fixed). Its version now matches the AbpMcp 0.7.0
server.

### Security

- **`cross-spawn` 7.0.6 → 7.1.2** in the lockfile ([#140](https://github.com/tekthar/abp-mcp/pull/140)), the version
  the `.mcpb` bundle ships. It fixes three Windows-only command and argument injections when spawning batch files
  (GHSA-ghv9-86vm-4v8m, GHSA-w3gc-668g-rf8f, GHSA-m6qr-m48x-3xhh). `cross-spawn` comes in through the MCP SDK's stdio
  client, which the bridge does not use, and the bridge starts its own processes with `node:child_process`, so its
  behaviour does not change. Installs from npm already resolve 7.1.2 within the SDK's `^7.0.5` range.
- **`hono` 4.13.16 → 4.13.28** in the lockfile ([#147](https://github.com/tekthar/abp-mcp/pull/147)), the version the
  `.mcpb` bundle ships. It fixes eight advisories in `hono`. `hono` comes in through the MCP SDK's HTTP server support,
  which the bridge does not load, so its behaviour does not change. Installs from npm already resolve 4.13.28 within the
  SDK's `^4.11.4` range.

### Changed

- **`@napi-rs/keyring` 2.1.2 → 2.1.3** ([#143](https://github.com/tekthar/abp-mcp/pull/143)), the optional OS-keychain
  store for OAuth tokens. On Linux it moves to version 6 of the `secret-service` crate; its Windows fix for target
  entries and its new `error.code` do not affect the bridge, which stores plain service/account entries and treats any
  keychain error as "no keychain".

### Fixed

- **The profile's filter now covers the tools an AbpMcp host's `mcp_call_tool` and `mcp_call_tools` would run.** It
  decided on the outer name only, so a tool the profile denies (or the read-only preset hides) ran when wrapped in
  one of them, directly, through `call_tool` or from `run_code`. The bridge now decides on every tool name such a call
  carries and refuses the whole call when one is hidden, missing or padded. The audit log and the `run_code` journal
  record the names as `targets`.
- **`run_code` sends nothing once the run is cancelled, past its deadline or over.** A script that kept going after a
  failed call (a `try`/`catch` loop) could keep writing to the host after Claude cancelled the run, and the answer that
  listed those writes was dropped. A `tools/call` whose request was already cancelled is no longer sent at all.
- **`run_code` can no longer stall or end the bridge.**
  - Its teardown runs no script code and cannot throw, so many pending lookups can no longer end the process with an
    unhandled rejection.
  - Deep recursion ends in a catchable stack overflow inside the script; a host stack overflow that still escapes
    (deeply nested source) is contained and keeps the journal.
  - A runtime that cannot be freed takes the shared QuickJS module with it instead of leaking its memory into later
    runs; repeated overflows no longer disable `run_code` for the rest of the process.
  - Strings a script hands the bridge are size-checked before they are copied, searches and describes count against a
    new limit of 50 per run, and the bridge's own search caps its query.
  - Result shaping has a depth and size ceiling, so a deep return value no longer blocks the bridge long after the
    deadline.
- **The `run_code` answer is bounded and complete.** Logs and the error are cut like the result, the answer is compact
  JSON, and a return value JSON cannot represent becomes `null` instead of losing the journal. A call aborted in
  flight, and a host error that can follow a commit (no error code, or `[INTERNAL]`), are journaled `unknown`.
- Concurrent searches with an empty tool cache share one `tools/list` instead of sending one each.

## [0.6.0] — 2026-11-06

Gateway mode and `run_code` for apps with many tools, and a fix for Linux machines without a desktop keyring.

### Fixed

- **Linux without a desktop keyring: the sign-in no longer disappears at reboot.** On Linux, `@napi-rs/keyring`
  falls back silently from the Secret Service (gnome-keyring, KWallet, KeePassXC) to the kernel keyutils keyring,
  which is cleared at every reboot. On a server or WSL without a Secret Service, the bridge used that keyring and
  deleted its file copy, so every reboot meant signing in again. The bridge now pins the keychain to the Secret
  Service; without one it keeps refresh tokens in its owner-only file. On such a machine, run `abp-mcp login` once
  after upgrading: a token the old version kept in the kernel keyring is not carried over (it would not survive the
  next reboot anyway).

### Added

- **Gateway mode** ([#120](https://github.com/tekthar/abp-mcp/issues/120)): `tools.gateway` (or `ABP_MCP_GATEWAY=on`) lists only the pinned tools plus
  `search_tools`, `describe_tools` and `call_tool`, so an app with hundreds of tools no longer fills Claude's context
  with their schemas. Search is keyword ranking over the tools the profile allows; `call_tool` follows the same
  filter, read-only preset, audit log and retry rules as a listed tool. Works with any MCP host. The Claude Desktop
  extension has "Tool gateway" and "Pinned tools" settings.
- **`run_code`** ([#121](https://github.com/tekthar/abp-mcp/issues/121)): with the gateway on, Claude can run a short JavaScript function that calls several tools
  and returns only its result. It runs in a QuickJS (WebAssembly) sandbox with no network, file or Node access, under
  time, memory, call-count and code-size limits, and its result is cut to about 24,000 characters while staying valid
  JSON. The answer lists every call the script made as ok, error, refused or unknown, so a failed run never hides a
  write that already happened. New dependencies: `quickjs-emscripten-core` and `@jitl/quickjs-wasmfile-release-sync`
  (MIT, 0.32.0).

## [0.5.1] — 2026-11-06

### Fixed

- **Windows: refresh tokens longer than Credential Manager allows are kept in the file store** ([#116](https://github.com/tekthar/abp-mcp/issues/116)).
  Credential Manager holds at most 2560 bytes per secret (1280 characters as UTF-16), and ABP's OpenIddict refresh
  tokens are longer. The bridge only warned and dropped the token, so every new process, including the one Claude
  starts, was "not signed in". It now keeps such a token in the owner-only file store, removes any older keychain
  entry, and says once where it went. `login` and `doctor` name the store the profile's token is actually in.
- **`login` no longer blames the server for a token it could not store** ([#116](https://github.com/tekthar/abp-mcp/issues/116)). It says "the server issued a
  refresh token, but it could not be stored (…)" instead of "the server issued no refresh token".
- **`auth.authority` no longer drops the scope and the resource** ([#117](https://github.com/tekthar/abp-mcp/issues/117)). With an authority set, the bridge
  skipped the host's RFC 9728 metadata, so the sign-in asked for no scope and sent no `resource`. The token then had
  no audience the host accepts and no refresh token. The authority now only chooses the authorization server. The
  scopes, plus `offline_access`, and the `resource` still come from the host's metadata, and the bridge warns when the
  host does not list the authority.
- **No sign-in without a scope** ([#117](https://github.com/tekthar/abp-mcp/issues/117)). With no `auth.scope` and none advertised, `login` stops before opening
  the browser, and `doctor` fails the "Authorization server" step, both saying to set `auth.scope`.
- **A rejected token is reported as one** ([#117](https://github.com/tekthar/abp-mcp/issues/117)). A 401 for a token obtained moments ago now reads "the host
  rejected the access token just issued (HTTP 401: …): check auth.scope and the token's audience" instead of "not
  signed in". `login`'s "listing tools failed" message no longer ends in a doubled period.

### Changed

- `profiles add` does not ask for an authorization server URL when the host publishes its sign-in metadata. For a
  host that publishes none, the prompt says that is why it asks ([#117](https://github.com/tekthar/abp-mcp/issues/117)).

## [0.5.0] — 2026-11-06

A security release: upgrade from 0.2.0 or earlier (and from the deprecated `@tekthar/abp-mcp-bridge`). The version
jumps from 0.2.0 to 0.5.0 to line up with the `AbpMcp` server release it ships alongside; there are no 0.3 or 0.4
bridge releases.

### Security

- **Discovered OAuth URLs now follow the same https rule as the profile's URLs**
  ([GHSA-834p-c9gj-q699](https://github.com/tekthar/abp-mcp/security/advisories/GHSA-834p-c9gj-q699)). Before, only a
  profile's `url` and `auth.authority` were checked. The `resource_metadata` URL from the host's 401 challenge,
  `authorization_servers[0]`, and the `token_endpoint`, `authorization_endpoint` and `revocation_endpoint` from the
  authorization server's metadata were used as given. A malicious or compromised host could have them receive a
  password, refresh token or client secret over plain http, or have a `file:` or custom-scheme URL passed to the OS
  URL handler. Each of these URLs must now be https, or http on a loopback host, and the bridge refuses anything else
  with an error naming the field. In addition:
  - The browser opener refuses every URL that is not https (or http on loopback) before it reaches the OS handler.
  - The protected-resource metadata's `resource` must match the profile's URL (same origin, same path or a parent
    path; RFC 9728 section 3.3), and a document without `resource` is refused.
  - The authorization server metadata's `issuer` must match the issuer it was fetched for (RFC 8414 section 3.3).
  - Token and revocation requests no longer follow redirects, so credentials cannot be redirected elsewhere.

### Added

- `doctor`: a "Protected-resource metadata" step for profiles without `auth.authority`, failing when neither the 401
  challenge nor the RFC 9728 well-known locations name the metadata (see docs/oauth.md) ([#108](https://github.com/tekthar/abp-mcp/issues/108)).
- `doctor`: names tools refused for every caller because they require an undefined permission, from `/mcp/_explain`
  (AbpMcp 0.4.1+) ([#108](https://github.com/tekthar/abp-mcp/issues/108)).
- `doctor`: shows whether the host sets server instructions ([#104](https://github.com/tekthar/abp-mcp/issues/104)), and an open sign-in pause shows the time left
  ([#107](https://github.com/tekthar/abp-mcp/issues/107)).
- A `tools/list` that fails with `-32603` now hints that the host should run AbpMcp 0.4.1 or later ([#108](https://github.com/tekthar/abp-mcp/issues/108)).

### Changed

- The app's `serverInfo` and instructions now reach Claude when the bridge could not connect before starting:
  `initialize` waits up to 20 s for the app session, including a first browser sign-in. On timeout it answers with the
  bridge's own info and says the app's instructions are missing ([#104](https://github.com/tekthar/abp-mcp/issues/104)).
- A `tools/call` whose MCP session could not be opened is retried once on a fresh session (it was never sent). A call
  that may have reached the host is still never re-sent ([#108](https://github.com/tekthar/abp-mcp/issues/108)).
- With `auth.redirectHost: localhost`, the sign-in callback also listens on `::1`, for browsers that resolve
  `localhost` to IPv6 ([#105](https://github.com/tekthar/abp-mcp/issues/105)).
- Passwords and client secrets are masked in logs whatever their length; values under six characters wherever they
  stand on their own ([#105](https://github.com/tekthar/abp-mcp/issues/105)).
- Release: the `.mcpb`, the npm tarball and a draft GitHub Release are built and checked before `npm publish`, which
  now uses trusted publishing (no token) and is skipped when the version already exists ([#106](https://github.com/tekthar/abp-mcp/issues/106)).

### Fixed

- A failed audit write (`ABP_MCP_AUDIT=1`) no longer turns a tool call that ran on the app into an error. Auditing is
  best-effort: one warning, a one-minute pause after each failure, and a rotation blocked by another process
  (`EPERM`/`EBUSY`) is skipped while appending continues ([#102](https://github.com/tekthar/abp-mcp/issues/102)).
- Two bridges on one profile (Claude Code and Claude Desktop) no longer delete each other's refresh token: after
  `invalid_grant` the bridge renews once with a newer stored token, and only deletes the token that was rejected
  ([#103](https://github.com/tekthar/abp-mcp/issues/103)).
- When several requests fail on the same expired session, the bridge opens one new session instead of closing the one
  another request just opened, and closes a replaced session only after its requests settle, which avoids spurious
  `BRIDGE_CALL_OUTCOME_UNKNOWN` ([#103](https://github.com/tekthar/abp-mcp/issues/103)).
- A `tools/call` that arrives during a background sign-in check now opens the browser instead of failing with "not
  signed in" ([#103](https://github.com/tekthar/abp-mcp/issues/103)).
- `install --claude-code --scope` accepts only `user`, `project` or `local`; other values never reach the command line
  ([#105](https://github.com/tekthar/abp-mcp/issues/105)).
- Windows: the file-stored refresh token is restricted to the current user by SID, so Entra ID and domain accounts
  work ([#105](https://github.com/tekthar/abp-mcp/issues/105)).

### Documentation

- Hosts should run AbpMcp 0.4.1 or later ([#108](https://github.com/tekthar/abp-mcp/issues/108)). New sections in docs/bridge.md: startup, several bridges on one
  profile, the audit log, and what `doctor` checks.
- Tests for the remaining #82 acceptance criteria: `install`, debug logging through the real CLI, `doctor` with an open
  breaker, `paths.ts`, `auth.tokenFile`, and no second retry after a second 401 ([#107](https://github.com/tekthar/abp-mcp/issues/107)). The authenticated
  end-to-end tier against a real ABP host is still open.

### Tests

- An authenticated end-to-end tier against the Library sample running as docs/oauth.md describes, with the stub
  authorization server issuing RS256 JWTs: browser sign-in and silent renewal after the access token expires, a user
  without `Library.Members.Delete` who neither sees nor can call `Member_Delete`, `doctor` passing every step, and
  discovery passing the https, `resource` and `issuer` checks against the metadata `AddMcp` serves. It runs in the
  `Bridge` workflow ([#112](https://github.com/tekthar/abp-mcp/issues/112)).

## [0.2.0] — 2026-11-06

### Changed

- **Renamed to `abp-mcp`.** The package is now published unscoped as `abp-mcp`, and the command is `abp-mcp` instead
  of `abp-mcp-bridge`: `npx -y abp-mcp --profile <name>`. `@tekthar/abp-mcp-bridge` 0.1.0 is deprecated. Run
  `install --claude-code` or `install --claude-desktop` again to point an existing registration at the new name.
  Profiles, stored sign-ins and settings carry over unchanged.

## [0.1.0] — 2026-11-06

The first release ([#82](https://github.com/tekthar/abp-mcp/issues/82)), published as `@tekthar/abp-mcp-bridge`.

### Added

- **Stdio-to-HTTP proxy**: Claude Code and Claude Desktop start the bridge, which forwards `initialize`, `tools/list`
  and `tools/call` to an AbpMcp endpoint and passes `notifications/tools/list_changed` through. Claude is told the
  profile's stage, and production profiles ask it to confirm every write.
- **Profiles**: one per environment in `profiles.json`, validated with errors that name the offending key, or defined
  through `ABP_MCP_*` environment variables.
- **Sign-in**: browser (authorization code + PKCE, loopback redirect on a list of ports), password (deprecated in
  OAuth 2.1, kept for apps without browser sign-in), client credentials, static token, or none. Discovery through
  RFC 9728, OpenID Connect and RFC 8414, and the RFC 8707 `resource` parameter.
- **Token handling**: renewal a minute before expiry, rolling refresh tokens stored again on each use, one retry
  after a 401, and a 15-minute sign-in pause after rejected credentials so a wrong password cannot lock the account.
- **Credential storage**: refresh tokens in the OS keychain, or an owner-only file where there is none. Passwords and
  client secrets only in the OS keychain, and only with `login --save-password` / `--save-secret`.
- **Tool filters**: `read-only` preset by HTTP method from `/mcp/_discover` (default for production; fails closed),
  `allow`, `deny` and `include` globs, enforced on list and on call.
- **No replay**: a call is sent again only when the app refused it before running anything (401, or 404 for an
  expired session). A call whose connection failed after it was sent returns `BRIDGE_CALL_OUTCOME_UNKNOWN`.
- **Commands**: `login`, `logout`, `profiles list|add|remove`, `doctor [--tools]`, `install --claude-code` and
  `install --claude-desktop`.
- **Claude Desktop extension** (`.mcpb`) with keychain binaries for Windows, macOS and Linux.
- **Redacted logging** (`ABP_MCP_DEBUG`, `ABP_MCP_LOG_FILE`) and an optional audit log (`ABP_MCP_AUDIT`).
