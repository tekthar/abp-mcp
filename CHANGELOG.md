# Changelog

All notable changes to `abp-mcp` are documented here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Until v1.0.0 lands, breaking changes can ship in any minor or pre-release version — the surface is still being shaped by real usage.

## [Unreleased]

### Changed

- **MCP SDK `ModelContextProtocol.AspNetCore` 2.4.0 → 2.4.1.** It fixes three serialization bugs. Tool results with
  annotated content blocks (and resource links with icons) failed to serialize and reached clients as a generic error.
  A nullable property that a tool's `outputSchema` lists as required was dropped from `structuredContent` when it was
  `null`. Image and audio data in sampling messages was base64-encoded twice. AbpMcp now depends on 2.4.1 or later.
  SDK 2.5 is held back: on net10.0 it depends on `Microsoft.Extensions.*` 11, which would move every ABP 10.x host onto
  Microsoft.Extensions 11, so it waits for the net11 move.

### Sample

- The sample pins `Microsoft.Bcl.Cryptography` 10.0.16. On ABP 10.7.1, `Microsoft.IdentityModel.Tokens` 8.19.2 brings
  in 10.0.2, which GHSA-jhxf-6qff-p2jg (high) covers, so NuGet audit failed the sample's restore. A host on that ABP
  gets the same NU1903 warning (an error with warnings as errors), and the same pin clears it.

## [0.7.0] — 2026-11-29

Catching up with MCP 2026-07-28 ([#132](https://github.com/tekthar/abp-mcp/issues/132)): tools now carry titles and
behaviour hints, `tools/list` is sorted and cacheable per caller, and a direct call's text block no longer escapes
Arabic or HTML.

### Added

- **Tool titles and behaviour hints** (MCP `ToolAnnotations`), so clients can tell a list from a delete and decide what
  to run without asking. The hints follow the HTTP verb of the parallel REST action: `GET` is read-only and
  idempotent, `PUT` idempotent, `DELETE` destructive and idempotent, and `POST` and the other verbs claim none of
  these; `openWorldHint` is false, since an application service acts on the host's own data. The title is made from the
  service and method names (`MemberAppService.GetListAsync` becomes "Member: get list"). Override any of them with the
  new `[McpTool]` properties `Title`, `ReadOnly`, `Destructive`, `Idempotent` and `OpenWorld` (in
  AbpMcp.Abstractions; `ReadOnlyHint` and the other `…Hint` properties tell whether one was set), or, from an add-in,
  with the same-named `ToolDescriptor` properties. A read-only override makes the tool non-destructive and idempotent;
  a destructive one makes it not read-only; `ReadOnly = true` with `Destructive = true` fails startup with
  `AbpMcpConfigurationException`. A dynamic tool with no verb claims nothing unless it says so. The hints are hints only:
  the unit of work and the permission check do not change. `mcp_search_tools` and `mcp_describe_tools` are read-only;
  `mcp_call_tool` and `mcp_call_tools` claim nothing, since they run whatever tool they are given.
- `mcp_describe_tools` returns each tool's `title` and `annotations`, as `tools/list` advertises them, and
  `mcp_search_tools`'s `read_only` follows the same hint. `/mcp/_discover` reports each tool's `title` and `hints`.
- **`AbpMcpOptions.ToolListCacheDuration`** (default 60 seconds), the `ttlMs` of every `tools/list` result. A negative
  value throws `ArgumentOutOfRangeException`.

### Changed

- **`tools/list` is sorted by name** (ordinal), gateway tools included, so it is the same on every request, as
  2026-07-28 asks; this also keeps a client's prompt cache warm. It is marked `cacheScope: "private"`, because it is
  filtered per caller, with `ttlMs` from the option above. A client may therefore keep showing a tool that was just
  disabled or whose permission was revoked until its cache expires; calling it is refused at once, as before.

### Fixed

- **A direct call's text block escaped every non-ASCII character** and every `<`, `>`, `&`, `'` and `+` as a
  six-character escape, so Arabic or HTML results were up to six times longer for the model reading them and counted
  that much against client output limits. The text is now written with the relaxed encoder the gateway tools already
  used. `structuredContent` is unchanged. Characters above the Basic Multilingual Plane, such as most emoji, are still
  escaped, by both paths.

## [0.6.1] — 2026-11-10

Fixes from a security review of the 0.6.0 gateway tools, and MCP SDK 2.4.0. No API changes.

### Fixed

- **`mcp_search_tools` does bounded work.** The tool needs no permission, but its query had no length limit and every
  distinct word was scored against every registered tool, so one large query could hold the host's CPU for seconds and
  kept running after the client cancelled. The query is now at most 512 characters (advertised as `maxLength`; longer
  is a `VALIDATION_ERROR`), at most 32 distinct words are scored, and the search stops when the request is cancelled.
- **Each `mcp_call_tool` and `mcp_call_tools` call runs in a DI scope of its own**, as a separate `tools/call` request
  would. Before, every call of a batch shared the request's scope, so a call that changed a request-scoped `DbContext`
  and then refused (an ownership check after loading the entity, for example) had its change saved by the next call of
  a `parallel` batch. Hosts that write only through ABP repositories were not affected.
- `mcp_call_tools` starts no further call once its request is cancelled; a call that fails outside the error mapping
  (a failed kill-switch read, an authorization handler that throws) is reported as `INTERNAL` without discarding the
  results of the calls that already ran; and a result as deep as a direct call can return no longer makes the batch
  envelope fail after every call ran.
- Tool names inside `mcp_call_tool` and `mcp_call_tools` must be exact: a padded name is refused instead of trimmed into
  a tool a client-side filter never saw. Invalid UTF-16 in a gateway argument is a `VALIDATION_ERROR`.

### Changed

- **MCP SDK `ModelContextProtocol.AspNetCore` 2.3.1 → 2.4.0** ([#126](https://github.com/tekthar/abp-mcp/pull/126)).
  On the server it fixes notifications and cancellation being dropped when a request is cancelled, and it ends open
  `subscriptions/listen` requests when the transport stops delivering messages. The rest of the release (an experimental
  Skills package, OAuth fixes in the SDK's client, MCP Apps property matching) does not touch the paths abp-mcp uses.
  AbpMcp now depends on 2.4.0 or later.

## [0.6.0] — 2026-11-06

On-demand tools and gateway tools for large tool sets: a host can keep most of its tools out of `tools/list` and let
the agent find, describe and call them on demand, with the same permission checks as a listed tool.

### Added

- **On-demand tools and gateway tools** ([#119](https://github.com/tekthar/abp-mcp/issues/119)), so a large tool set no
  longer fills the agent's context before the first message. A tool marked on demand is left out of `tools/list`;
  while at least one is, `tools/list` advertises four gateway tools instead: `mcp_search_tools(query, limit?)` (keyword
  search over every tool the caller may use, with a one-line description, HTTP method, read-only flag and listing per
  match, no schemas), `mcp_describe_tools(names)` (description and input and output schemas, as `tools/list` would
  advertise them), `mcp_call_tool(name, arguments)` and `mcp_call_tools(calls, mode)` (up to 20 calls in one request;
  `sequential` stops at the first error, `parallel` runs them all). Mark tools with `[McpTool(Listing =
  McpToolListing.OnDemand)]` (the new `McpToolListing` enum is in `AbpMcp.Abstractions`), or from the host with
  `AbpMcpOptions.ToolListing.OnDemand("Jira*", "*_Delete")` and `.Listed("Jira_GetIssue")`; a `Listed` pin wins over
  `OnDemand` patterns, and the host's patterns win over the attribute. Search and describe apply the same permission and
  kill-switch filter as `tools/list`, so a tool the caller cannot use is never found or described, and every gateway call
  goes through the dispatcher like a direct `tools/call`. Add-ins can set the new `ToolDescriptor.Listing` for their own
  tools. The gateway tool names are reserved: a tool with one of them fails startup with
  `AbpMcpConfigurationException`. Nothing changes for a host that marks no tool on demand.
- `/mcp/_discover` reports each tool's `listing` and an approximate `schema_tokens` cost, the gateway tools, and the
  token totals of listed, gateway and on-demand tools; `/mcp/_explain` gives each exposed method's tool, `listing` and
  `listing_reason` (the attribute, or which `ToolListing` pattern), the host's `tool_listing` patterns, and the listing
  of add-in tools under `dynamic_tools`.

## [0.5.0] — 2026-11-06

New options for production hosts (one authorization policy for every MCP endpoint, a stateless transport for
load-balanced deployments, a `CONFLICT` error for concurrency races), the dependency-free `AbpMcp.Abstractions`
package for `*.Application` projects, and output schemas that no longer make validating clients reject results with
`null` strings.

### Fixed

- **Output schemas admit `null` where a result can carry it** ([#86](https://github.com/tekthar/abp-mcp/issues/86)). A DTO property declared `string?` (or any
  nullable reference type) was advertised as `"type": "string"`, so a `null` value made `structuredContent` fail its
  own `outputSchema`, and clients that validate it, such as the TypeScript MCP SDK that Claude Code builds on,
  rejected the whole call (for example `Member_List` in the sample whenever a member was active). Output schemas now
  give nullable reference-type properties, collection elements and dictionary values `"type": [T, "null"]`, and treat
  properties compiled without nullable annotations as nullable. Annotated non-null properties, the schema's root, and
  input schemas are unchanged. Add-ins can use the new `JsonSchemaMapper.MapOutput` for result types.

### Added

- **`AbpMcp.Abstractions` package** ([#98](https://github.com/tekthar/abp-mcp/issues/98)): the `[McpTool]` and `[McpIgnore]` attributes, with no dependencies. Reference it from your `*.Application` project and `AbpMcp` from the host, so tagging a service no longer brings ASP.NET Core, MVC and the MCP SDK into the Application layer (which could break code such as an ambiguous `IdentityUser`). The attributes keep the `AbpMcp.Attributes` namespace and `AbpMcp` type-forwards them, so existing source and binaries built against 0.4.x keep working. Auto-discovery also finds assemblies that reference only `AbpMcp.Abstractions`.
- **`AbpMcpOptions.AuthorizationPolicy`** ([#96](https://github.com/tekthar/abp-mcp/issues/96)): one authorization policy for `/mcp`, `/mcp/_discover` and `/mcp/_explain`. The default, `null`, keeps the host's default policy; it is ignored when `AllowAnonymous` is true. Before this, `MapAbpMcp().RequireAuthorization("P")` covered only `/mcp`, and any accepted token could read the tool catalogue from `_discover`. `MapAbpMcp`'s return value is unchanged.
- **`CONFLICT` tool error** ([#97](https://github.com/tekthar/abp-mcp/issues/97)): a tool whose save loses an optimistic-concurrency race (`AbpDbConcurrencyException`) returns `CONFLICT` with a fixed "Read it again and retry with the new values." message instead of `INTERNAL`. The exception's own message, which can name tables and columns, is never sent.
- **`AbpMcpOptions.Stateless`** ([#100](https://github.com/tekthar/abp-mcp/issues/100)): runs the MCP transport stateless, so several instances can sit behind a load balancer without session affinity. There is no `tools/list_changed` push in this mode. A host's own `Configure<HttpServerTransportOptions>` still wins; the default stays stateful.
- **`/mcp/_explain` reports `[McpTool]` services that ABP's api-definition does not describe** ([#101](https://github.com/tekthar/abp-mcp/issues/101)), instead of leaving them out. The usual case is a `[RemoteService(IsEnabled = false)]` service served by a hand-written controller: the reason names the controller and points to the new [hand-written controllers](docs/hand-written-controllers.md) guide. Such services remain unsupported; the guide shows how to expose their JSON-friendly operations through a thin, remoted `[McpTool]` wrapper.

### Changed

- The release and CI workflows pack `AbpMcp.Abstractions` alongside `AbpMcp` and fail if the Abstractions package gains a dependency.
- The Library sample calls `UseAuthentication()`/`UseAuthorization()`, as a standard ABP host does.

### Documentation

- [MCP OAuth for ABP + OpenIddict](docs/oauth.md) ([#99](https://github.com/tekthar/abp-mcp/issues/99)): letting Claude Code, Claude Desktop and claude.ai connectors sign users in directly (RFC 9728 metadata, a separate MCP audience and scope, OpenIddict resource and client setup, and a deployment checklist).
- README: "Running more than one instance" (session affinity, `Stateless`, or `ISessionMigrationHandler`) and the error codes an agent sees; DESIGN.md: the error mapping table and the transport section ([#97](https://github.com/tekthar/abp-mcp/issues/97), [#100](https://github.com/tekthar/abp-mcp/issues/100)).

### Sample

- **Library sample:** a permission-gated `Member_Delete` tool (`Library.Members.Delete`), and an authenticated mode
  turned on by `Sample:Auth:Issuer`, set up as [docs/oauth.md](docs/oauth.md) describes (JwtBearer, the MCP SDK's
  RFC 9728 metadata and challenge, `AbpMcpOptions.AuthorizationPolicy`), with permission grants from
  `Sample:Auth:Grants`. The default sample stays anonymous ([#112](https://github.com/tekthar/abp-mcp/issues/112)).
- **Library sample** runs on the Autofac container (`builder.Host.UseAutofac()`), as a standard ABP host does. Without
  it ABP's `OnRegistered` hooks never ran: permission definition providers were not collected, and application
  services got none of ABP's authorization, unit-of-work, validation or auditing interceptors. The sample's
  application services are no longer `sealed`, so ABP can proxy them.

## [0.4.1] — 2026-11-06

A patch release. Hosts on ABP 10.3 and later boot again, `tools/list_changed` reliably reaches connected agents, one
tool with an undefined permission no longer breaks `tools/list` for everyone, and the MCP SDK's security fix for
authenticated sessions is in.

### Security

- **MCP SDK `ModelContextProtocol.AspNetCore` 2.3.0 → 2.3.1** ([#89](https://github.com/tekthar/abp-mcp/pull/89)), a security release that hardens authenticated stateful sessions, the mode abp-mcp runs in. One visible change: a signed-in caller whose principal has no `ClaimTypes.NameIdentifier`, `sub` or UPN claim now gets `403` from `/mcp` instead of a session. User access tokens from ABP's OpenIddict server carry `sub`, so signed-in users are unaffected. If agents call with client-credentials tokens or a custom authentication scheme, check that those tokens carry one of the three claims.

### Added

- CI job **Test with the host on the newest ABP 10.x**: builds abp-mcp against the floor as before and runs the sample and the integration tests on the newest ABP 10.x (`-p:AbpHostVersion=10.*`; the property defaults to `AbpVersion`), so an ABP change like the 10.3 one below fails CI instead of a consumer's boot.
- [abp-mcp-bridge](https://github.com/tekthar/abp-mcp/tree/main/bridge) ([#82](https://github.com/tekthar/abp-mcp/issues/82)): connects Claude Code and Claude Desktop to an AbpMcp endpoint as the signed-in user. It is a separate npm package, released with its own `bridge-v*` tags and [changelog](https://github.com/tekthar/abp-mcp/blob/main/bridge/CHANGELOG.md); the NuGet package does not change for it.

### Changed

- The Library sample documents its `Loan` and `Member` services, so all 16 sample tools now advertise real descriptions (with the business errors each can return) instead of the `Invoke X.Y` fallback.
- README rewritten around what abp-mcp does for you: a hero example, a real recorded MCP session (`docs/assets/demo.gif`), what the agent sees, a comparison with generic OpenAPI → MCP bridges, and how it is tested.

### Fixed

- **Hosts on ABP 10.3 or later failed at boot with `MissingMethodException`.** ABP 10.3 replaced `IApiDescriptionModelProvider.CreateApiModel` with `CreateApiModelAsync`. abp-mcp compiles against its ABP floor (10.1), so `AbpMcpModule.OnApplicationInitialization` (via `ApiDefinitionReader.Read`) and `/mcp/_explain` called a method newer ABPs no longer have. Both now call whichever of the two methods the host's ABP has, preferring the async one. ABP 10.1 stays the floor.
- **`notifications/tools/list_changed` could miss connected agents** ([#83](https://github.com/tekthar/abp-mcp/issues/83)). The session registry held the SDK's per-request server wrapper weakly, so a garbage collection between an agent's last request and the broadcast dropped a live session. The registry now tracks each session for exactly as long as its notification stream (the client's GET stream, the only channel a server can push on) is open. A session is added when the SDK accepts the stream and removed when that request ends (disconnect, `DELETE`, idle timeout, shutdown), so nothing depends on the GC and ended sessions are still released. Agents that never called `tools/list` but have a stream open are notified too.
- **One tool bound to an undefined permission broke `tools/list` and `/mcp/_discover` for everyone** ([#84](https://github.com/tekthar/abp-mcp/issues/84)). ASP.NET Core throws `No policy found` for an unknown policy name, so a typo, a permission provider missing from the host, or a removed module failed the whole list (`-32603`, or HTTP 500). That tool is now refused like a permission the caller lacks: hidden from `tools/list` and `_discover`, and `tools/call` returns `FORBIDDEN`. It never grants access. A warning names the tool and permission once, and `/mcp/_explain` lists such tools under `undefined_permissions`.

## [0.4.0] — 2026-10-31

The first release without a pre-release tag: `dotnet add package AbpMcp` now installs it by default. Still 0.x, so the API can change between minor versions. Breaking for .NET 9 hosts (see **Removed**).

### Added

- `AbpMcpErrorCodes` (`AbpMcp.Dispatch`) — public constants for every error code abp-mcp returns (`VALIDATION_ERROR`, `FORBIDDEN`, `NOT_FOUND`, `UNKNOWN_TOOL`, `DISABLED`, `BUSINESS_ERROR`, `CANCELLED`, `INTERNAL`), so clients can branch on them without copying strings. Wire values are unchanged ([#16](https://github.com/tekthar/abp-mcp/issues/16); thanks [@mvanhorn](https://github.com/mvanhorn), [#25](https://github.com/tekthar/abp-mcp/pull/25)).
- **Zero-config assembly registration** ([#55](https://github.com/tekthar/abp-mcp/issues/55)). abp-mcp now scans the ABP module graph and exposes every module assembly that references it and declares `[McpTool]` services, so `[DependsOn(typeof(AbpMcpModule))]` is enough. On by default; turn it off with `AbpMcpOptions.AutoDiscoverAssemblies = false`. `/mcp/_explain` gains `auto_discovered_assemblies`, and `ExposedAssemblyEntry` gains `IsAutoDiscovered`.
- **Cross-instance kill switch** ([#13](https://github.com/tekthar/abp-mcp/issues/13), Stage B). A new global ABP setting, `AbpMcp.DisabledTools` (`AbpMcpSettingNames.DisabledTools`), takes a comma-separated list of tool names to disable. With ABP Setting Management and a shared distributed cache (e.g. Redis), a global value applies to every instance; without it, the value can come from configuration (`Settings:AbpMcp.DisabledTools`). It is combined with `AbpMcpOptions.DisabledTools`, and tenant and user values are ignored. abp-mcp reads it through `ISettingProvider`, so it takes no dependency on the Setting Management module.
- `AbpMcpOptions.DisabledToolsSettingCacheDuration` (default 10 seconds) — how long each instance caches the setting, so `tools/call` does not read the settings store every time.
- `IDisabledToolsProvider` (`AbpMcp.Settings`) — the single source of disabled tools for `tools/list`, `tools/call`, the dispatcher and `/mcp/_discover`; replaceable via DI.

### Removed

- **`net9.0` support.** The package now targets `net10.0` only, with ABP `10.1.*` as the minimum. `0.3.0-alpha` is the last release for .NET 9 / ABP 9.2; hosts still on .NET 9 should stay on it. CI and the release workflow install only the .NET 10 SDK.

### Changed

- **MCP SDK `ModelContextProtocol.AspNetCore` 1.2.0 → 2.3.0, with the transport pinned to stateful sessions.** SDK 2.x defaults to stateless mode (MCP protocol revision `2026-07-28`, SEP-2567), which has no session to push `notifications/tools/list_changed` over; `IAbpMcpToolListChangedNotifier` (which a host calls after changing the tool set, for example after disabling a tool) would have stopped reaching connected agents. `AddAbpMcp` now sets `HttpServerTransportOptions.SessionMode = Stateful`, so behavior is unchanged from 0.3.0-alpha. A host that wants stateless mode (and gives up `list_changed`) can override it with `services.Configure<HttpServerTransportOptions>(o => o.SessionMode = HttpServerSessionMode.Stateless)`.

### Fixed

- `Configure<AbpMcpOptions>(o => o.ExposedAssemblies.Create(asm))` on its own now exposes the assembly's tools. Before, the assembly also had to be registered with ABP's `ConventionalControllers`, and without that it silently yielded none ([#9](https://github.com/tekthar/abp-mcp/issues/9)). Every exposed assembly is now registered there automatically, unless the host already registered it, in which case its settings are kept.

## [0.3.0-alpha] — 2026-10-30

Hardens the MCP path to match ABP's REST path (authorization, validation, unit of work, features, auditing), makes `tools/list` work with every MCP client, and validates the transport. Contains behavior changes; see **Changed**.

### Security

- **`tools/list` and `tools/call` now enforce an app service's full `[Authorize]` model.** Previously only `[Authorize(Policy)]` names were honored: a method policy *replaced* the class policy, and `Roles`, `AuthenticationSchemes` and policy-less (authenticated-only) `[Authorize]` were dropped. Because tools are invoked on the concrete service by reflection, no MVC filter or ABP interceptor filled the gap. Method and class requirements are now combined with ASP.NET Core's own `AuthorizationPolicy.CombineAsync`, matching the parallel HTTP endpoint. Method-level `[AllowAnonymous]` clears requirements as in ABP; class-level `[AllowAnonymous]` does not override an `[Authorize]`, so the check fails closed.
- **Tool arguments are now validated before invocation.** The dispatcher runs ABP's `IMethodInvocationValidator` (DataAnnotations, `IValidatableObject`, registered validation contributors). Before, ABP's `ValidationInterceptor` never ran for sealed or non-virtual app-service methods, so constraints were advertised in the input schema but not enforced. Invalid input returns `VALIDATION_ERROR` and the method is not called.
- **`[McpIgnore]` on a contract-interface method is now honored.** Exposure resolution, and the `/mcp/_explain` report, only looked at the concrete method, so an interface-declared `[McpIgnore]` was silently ignored under a class-level `[McpTool]`.
- **Every tool call now runs in an ABP unit of work.** The MCP endpoint is outside the MVC pipeline, whose UoW filter makes a REST call transactional, and the concrete service is invoked by reflection, so no interceptor opened one either. Each repository call committed on its own, and a tool that failed after a write left that write in place. The dispatcher now begins a unit of work around the call (dynamic add-in tools included) and completes it only on success. As on ABP's REST path, it is transactional unless the parallel action is a `GET` (`Get*`/`GetList*` reads), which run in a non-transactional unit of work. The verb comes from the api-definition (new `ToolDescriptor.HttpMethod`, also shown in `_discover`) and falls back to ABP's method-name convention. It honors `[UnitOfWork]` on the method (`IsDisabled`, `IsTransactional`, isolation level, timeout) and `AbpUnitOfWorkDefaultOptions.TransactionBehavior`, and joins a unit of work that is already active.
- **`[RequiresFeature]`, `[RequiresGlobalFeature]` and audit logging now apply to every tool call.** ABP's feature and auditing interceptors only cover virtual methods on a class proxy, and the MCP endpoint is outside the MVC filters that cover the REST path, so for the non-virtual methods ABP's templates generate a tool call skipped feature checks and left no audit log. The dispatcher now mirrors `AbpFeatureActionFilter` (`FORBIDDEN` with the feature's code; `DISABLED` for a disabled global feature) and `AbpAuditActionFilter` (joins the request's audit scope, or opens and saves one as `AuditingInterceptor` does; honors `AbpAuditingOptions` and `[DisableAuditing]`). Both concerns are marked applied, so a virtual method is not checked or audited twice.
- **The `Origin` header is now validated** on `/mcp`, `/mcp/_discover` and `/mcp/_explain`, as the MCP transport spec requires. A request whose `Origin` is not in the new `AbpMcpOptions.AllowedOrigins` gets `403`, so a web page can no longer drive a local or intranet MCP server through the user's browser (DNS rebinding). Requests without an `Origin` (desktop agents, CLIs, server-to-server) are unaffected.
- **Ended MCP sessions are no longer kept in memory.** The `tools/list_changed` session registry held every session it had seen until a broadcast to it failed, so memory grew with every connect. Sessions are now held weakly and released once the SDK ends them.
- **`/mcp/_discover` lists only the tools the caller is authorized for**, the same gate as `tools/list`, instead of every tool's schema and required permissions. **`/mcp/_explain` is scoped to `ExposedAssemblies`** instead of listing every app and framework service.

### Added

- `IAbpMcpToolAuthorizer` (`AbpMcp.Authorization`) — the single authorization gate shared by `tools/list` and `tools/call`; replaceable via DI.
- `ToolDescriptor.AuthorizeData` — the complete harvested `[Authorize]` data for a tool. `/mcp/_discover` rows gain `requires_authenticated_user`, `required_roles` and `authentication_schemes`.
- `AbpMcpOptions.AllowedOrigins` — browser origins allowed to call the MCP and diagnostics endpoints (`"*"` for any).
- `/mcp/_discover` rows gain `disabled`; `/mcp/_explain` responses gain `exposed_assemblies`.
- End-to-end tests that drive the bundled sample with the MCP SDK's own client ([#54](https://github.com/tekthar/abp-mcp/issues/54)).

### Changed

- `ToolDescriptor.RequiredPermissions` is now the union of method and class `[Authorize(Policy)]` names.
- `VALIDATION_ERROR` messages now include ABP's per-member validation errors.
- Tools whose service methods carry `Roles`-only or policy-less `[Authorize]` are no longer listed to, or callable by, callers who do not meet those requirements. Hosts that relied on the old, looser behavior will see `FORBIDDEN`.
- Browser-based MCP clients (e.g. the MCP Inspector web UI) must now be listed in `AbpMcpOptions.AllowedOrigins`.
- Nullable value types are described with JSON Schema type unions (`"type": ["integer", "null"]`) instead of OpenAPI's `"nullable": true` ([#52](https://github.com/tekthar/abp-mcp/issues/52)).
- The error-mapping table moved from `AbpMcpDispatcher` to `AbpMcpExceptionMapper`.

### Fixed

- `tools/list` failed for every client when any tool returned a collection: MCP requires object output schemas. Non-object results are now advertised and returned wrapped as `{ "result": … }` ([#49](https://github.com/tekthar/abp-mcp/issues/49)).
- A tool added to `AbpMcpOptions.DisabledTools` at runtime now drops out of `tools/list` and is flagged `disabled` in `/mcp/_discover` ([#13](https://github.com/tekthar/abp-mcp/issues/13), Stage A). Both read `IOptions<AbpMcpOptions>`, a cache separate from the `IOptionsMonitor` instance the dispatcher reads, so the tool was refused on call but still advertised. They now read `IOptionsMonitor<AbpMcpOptions>.CurrentValue`.
- A malformed tool argument now returns `VALIDATION_ERROR` naming the parameter and JSON path, instead of the SDK's generic error ([#50](https://github.com/tekthar/abp-mcp/issues/50)).
- `EntityNotFoundException` maps to `NOT_FOUND` instead of `INTERNAL`; coded authorization failures report their code instead of the CLR default message ([#51](https://github.com/tekthar/abp-mcp/issues/51)).
- The sample listens on `localhost:5000`, matching the README ([#53](https://github.com/tekthar/abp-mcp/issues/53)).

## [0.2.1-alpha] — 2026-10-10

Driven by requirements extracted from a real ABP deployment (see [docs/dynamic-addins.md](docs/dynamic-addins.md)). Three themes: make the advertised schema *true*, add a first-class extension surface, and support .NET 10 / ABP 10.

### Added

- **.NET 10 / ABP 10 support** — the package now multi-targets `net9.0` (referencing ABP `9.2.*`) and `net10.0` (referencing ABP `10.1.*`). Existing net9 users are unaffected; net10 hosts get a build against the matching ABP major. The full test suite runs on both targets.
- **Dynamic add-in pipeline (`IAbpMcpAddin`, `AbpMcpToolBuildContext`)** — ordered, DI-registered contributors that run over the discovered tool set at startup. An add-in can enrich existing tools (descriptions, schemas, permissions) *and contribute brand-new dynamic tools* that are not one-to-one wrappers over a service method. Register any number with `services.AddSingleton<IAbpMcpAddin, MyAddin>()`. Recommended ordering bands: `<100` discovery, `100–499` metadata, `500–899` schema, `≥900` security.
- **Dynamic (handler-backed) tools** — `AbpMcpToolHandler` + `AbpMcpToolInvocation`. A dynamic tool runs through the dispatcher with request-scoped DI, the same disabled/permission pre-check, and the same ABP exception → MCP error mapping as a service method. `ToolDescriptor` gains `Handler` and `OutputSchema`; `ServiceType`/`Method` are now optional (null for dynamic tools).
- **Built-in `OutputSchemaAddin`** — advertises a JSON Schema for each method-backed tool's structured result, derived from its return type (unwraps `Task<T>`/`ValueTask<T>`, walks `PagedResultDto<T>`/`ListResultDto<T>` naturally). Opt out via `AbpMcpOptions.IncludeOutputSchema = false`. Method-backed tools now carry `outputSchema` in `tools/list`.
- **Built-in `XmlDocDescriptionAddin`** — fills tool and parameter descriptions from the host's XML doc comments (`<summary>`/`<param>`, emitted when `GenerateDocumentationFile` is on), looking through to the contract interface. Turns the mechanical `Invoke Service.Method.` fallback into the real documentation your services already carry. An explicit `[McpTool(Description = ...)]` always wins; a no-op when no XML doc file is present. Opt out via `AbpMcpOptions.UseXmlDocumentation = false`.
- **`JsonSchemaMapper` is now public** — add-ins can map their own types (output schemas, dynamic-tool inputs) with the exact rules the core uses.
- **Runtime tool-set changes + `tools/list_changed`** — `IDynamicMcpToolRegistry.Refresh()` rebuilds the catalog on demand (re-reads discovery, re-runs the add-in pipeline, swaps atomically), and the new `IAbpMcpToolListChangedNotifier` hook refreshes and then broadcasts MCP's `notifications/tools/list_changed` to connected sessions so agents re-read `tools/list` without reconnecting. This is what lets a plugin's tools appear or disappear at runtime. Delivery requires the non-stateless HTTP transport (the default).
- **Sample**: `LibraryInsightsAddin` contributes a dynamic `Library_Overview` tool that aggregates catalog counts — a runnable example of the extension surface.
- **Docs**: README documents the `[McpTool(Description = ...)]` and `[McpTool(Name = ...)]` override patterns with examples and a `_discover` verification step (resolves #15).

### Changed

- **Complex DTO parameters are now walked into full JSON Schema** instead of collapsing to `{"type":"object"}` — nested objects, collections of complex types, and enums, guarded by a cycle check and depth cap for self-referential graphs. This resolves the headline v0.1.0-alpha limitation.
- **Enums now round-trip.** The schema advertises enums by string name (as before), and the dispatcher registers a `JsonStringEnumConverter` so those names actually deserialize (integers are still accepted) and results render the same names. Previously the schema advertised names the dispatcher could not read.
- `Dictionary<K,V>` maps to an `object` with `additionalProperties` (was mis-emitted as an array of `{key,value}` pairs); `[JsonExtensionData]` opens `additionalProperties`; `object`/`JsonElement`/`JsonNode` map to the permissive any-value schema.
- Property names honor `[JsonPropertyName]`; `[JsonIgnore]` properties are omitted from the schema.
- DataAnnotations surface as schema constraints: `[Range]` → `minimum`/`maximum`, `[StringLength]`/`[MinLength]`/`[MaxLength]` → length or item bounds, `[RegularExpression]` → `pattern`, `[EmailAddress]` → `format: email`.
- Parameter required-ness is nullable-reference-type aware — a non-optional body DTO parameter (e.g. `Create(CreateFooDto input)`) is now correctly reported as `required`.
- Added scalar mappings: `DateOnly` → `date`, `TimeOnly`/`TimeSpan` → `time`, `Uri` → `uri`.
- `GET /mcp/_discover` now reports each tool's `kind` (`service` or `dynamic`) and its `output_schema`.

### Fixed

- Enum-bearing tools previously advertised a string-name schema the dispatcher could not deserialize (System.Text.Json's Web default demanded the underlying integer), so passing any enum argument failed. Input now matches the advertised schema.

## [0.1.0-alpha] — 2026-04-26

First public pre-release. Functional but pre-alpha — API surface will move based on early feedback.

### Added

- **Core library (`AbpMcp`)** — adds `builder.Services.AddAbpMcp()` and `app.MapAbpMcp()` to expose ABP application services as MCP tools, in-process, alongside the host's existing endpoints.
- **`[McpTool]` / `[McpIgnore]` attributes** — opt-in tool exposure that mirrors ABP's `[RemoteService]` ergonomics. A service without `[McpTool]` is invisible to MCP clients.
- **`AbpMcpOptions`** — shaped to match ABP's `AbpAspNetCoreMvcOptions.ConventionalControllers` so it feels native:
  - `ExposedAssemblies.Create(typeof(MyModule).Assembly)` — scoped scanning per assembly
  - `ToolNameNormalizer` — pluggable naming strategy (default strips `AppService`/`Async`/etc.)
  - `DisabledTools` — runtime kill-switch (hot-reload via `IOptionsMonitor`)
  - `AllowAnonymous`, `RequireAtLeastOneTool`, `Path`, `ToolNamePrefix`
- **`services.AddAbpMcpAssembly(typeof(MyModule).Assembly)`** — convenience extension that registers an assembly with both `AbpAspNetCoreMvcOptions.ConventionalControllers` (so ABP's api-definition provider sees its app services) AND `AbpMcpOptions.ExposedAssemblies` (so the abp-mcp scan scopes to it). Removes the "I configured one but not the other and got zero tools" trap.
- **Permission-aware tool listing and dispatch** — every `tools/list` filters by the caller's granted permissions; every `tools/call` re-checks at the dispatcher boundary (defense in depth).
- **ABP exception → MCP error mapping** — `AbpValidationException`, `AbpAuthorizationException`, `BusinessException`, `UserFriendlyException`, and `OperationCanceledException` all translate to specific MCP error codes; unknown exceptions become `INTERNAL` with no stack-trace leakage.
- **Diagnostic endpoints** (always shipped, never feature-flagged):
  - `GET /mcp/_discover` — list every registered tool with its name, description, JSON schema, and required permissions
  - `GET /mcp/_explain?service=...` — see exactly why each candidate service method was included or excluded
  - Both follow the same auth posture as the MCP endpoint: when `AllowAnonymous = false`, `_discover` and `_explain` require authentication too (they reveal the tool surface, parameter schemas, and required permissions, so anonymous access in an authed host would be a leak).
- **Sample host (`samples/AbpMcp.Sample`)** — a runnable ABP host with a small library domain (`Title`, `Edition`, `Member`, `Loan`) and 15 `[McpTool]`-decorated methods across `CatalogAppService`, `MemberAppService`, `LoanAppService`. Seeded with six classic titles (Hobbit, Dune, Pride and Prejudice, Gatsby, 1984, Foundation) on first boot.
- **Test suites:**
  - 21 unit tests (`test/AbpMcp.Tests`) — JSON schema mapping, naming conventions, options shape
  - 4 integration tests (`test/AbpMcp.IntegrationTests`) — seed-DB → invoke-tool → verify-DB-state, plus disabled-tool kill-switch coverage
- **CI** — GitHub Actions builds, tests, and pack-smokes every push and PR; a separate workflow signs and publishes on `v*` tags.
- **Package signing** — every published package is signed by the registered tekthar code-signing certificate (timestamped via DigiCert). Required by the `tekthar` nuget.org organization policy.

### Known limitations (deliberate, in v0.1.0-alpha scope)

- `ToolDescriptorBuilder` emits `{"type": "object"}` for complex DTOs. Recursive property walks with required-ness and cycle protection land in v1.0.
- LLM-enhanced tool descriptions and a paired Claude Skill (Approach C) are deferred until usage data tells us where mechanical descriptions actually fail. See [DESIGN.md](DESIGN.md) for rationale.
- No Roslyn analyzer yet to flag `[McpTool]` on non-`IApplicationService` types at compile time. Targeted for v0.3.
- `services.AddAbpMcpAssembly(asm)` already removes the two-step registration friction for the common case. Letting `AbpMcpOptions.ExposedAssemblies.Create(asm)` *itself* auto-register with `ConventionalControllers` (so the lambda-style `Configure<AbpMcpOptions>(...)` form needs no companion call either) is queued for v0.2.

[Unreleased]: https://github.com/tekthar/abp-mcp/compare/v0.6.1...HEAD
[0.6.1]: https://github.com/tekthar/abp-mcp/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/tekthar/abp-mcp/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/tekthar/abp-mcp/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/tekthar/abp-mcp/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/tekthar/abp-mcp/compare/v0.3.0-alpha...v0.4.0
[0.3.0-alpha]: https://github.com/tekthar/abp-mcp/compare/v0.2.1-alpha...v0.3.0-alpha
[0.2.1-alpha]: https://github.com/tekthar/abp-mcp/compare/v0.1.0-alpha...v0.2.1-alpha
[0.1.0-alpha]: https://github.com/tekthar/abp-mcp/releases/tag/v0.1.0-alpha
