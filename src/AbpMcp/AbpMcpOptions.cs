using System.Reflection;
using AbpMcp.Listing;

namespace AbpMcp;

/// <summary>
/// Configuration for the abp-mcp module. Mirrors the shape of ABP's
/// <c>AbpAspNetCoreMvcOptions.ConventionalControllers</c> so an ABP developer
/// reaches for familiar knobs.
/// </summary>
public sealed class AbpMcpOptions
{
    /// <summary>
    /// HTTP path where the MCP endpoint is mounted. Default <c>/mcp</c>.
    /// </summary>
    public string Path { get; set; } = "/mcp";

    /// <summary>
    /// If true, the MCP endpoint allows anonymous requests. Default <c>false</c>.
    /// Enterprise apps should leave this disabled; agents authenticate with the same
    /// bearer tokens used by the rest of the application.
    /// </summary>
    public bool AllowAnonymous { get; set; }

    /// <summary>
    /// Name of the ASP.NET Core authorization policy that guards the MCP endpoint and the diagnostics
    /// endpoints (<c>{Path}/_discover</c> and <c>{Path}/_explain</c>). Default <c>null</c>: all three require
    /// the host's default policy (any authenticated caller). Set it to restrict MCP to, for example, tokens
    /// that carry an MCP scope; the diagnostics endpoints always get the same policy, so a token that cannot
    /// call tools cannot read the tool catalogue either. Any policy the host's
    /// <c>IAuthorizationPolicyProvider</c> resolves works, including an ABP permission name.
    /// Ignored when <see cref="AllowAnonymous"/> is true.
    /// </summary>
    public string? AuthorizationPolicy { get; set; }

    /// <summary>
    /// If true, the MCP transport runs stateless: no <c>Mcp-Session-Id</c>, no <c>initialize</c> required, and
    /// any instance can answer any request, so several instances can sit behind a load balancer without
    /// session affinity. Default <c>false</c> (stateful sessions). The cost: there is no session to push
    /// over, so <c>notifications/tools/list_changed</c> (from <c>IAbpMcpToolListChangedNotifier</c> and the
    /// kill switch) is not sent; agents see the new tool list on their next <c>tools/list</c>.
    /// </summary>
    /// <remarks>
    /// Maps to the MCP SDK's <c>HttpServerTransportOptions.SessionMode</c>. A host's own
    /// <c>Configure&lt;HttpServerTransportOptions&gt;</c> (in a module that depends on <c>AbpMcpModule</c>)
    /// still wins over this option.
    /// </remarks>
    public bool Stateless { get; set; }

    /// <summary>
    /// Browser origins (<c>scheme://host[:port]</c>, e.g. <c>http://localhost:6274</c> for the MCP Inspector)
    /// allowed to call the MCP and diagnostics endpoints. A request that carries an <c>Origin</c> header not
    /// in this set is refused with 403, as the MCP transport spec requires, which stops a web page from
    /// driving a local or intranet MCP server through the user's browser (DNS rebinding). Requests with no
    /// <c>Origin</c> header (desktop agents, CLIs, server-to-server calls) are unaffected. Empty by default;
    /// add <c>"*"</c> to accept any origin.
    /// </summary>
    public ISet<string> AllowedOrigins { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// If true (default), startup fails loudly when the scan produces zero exposed tools.
    /// This catches misconfiguration (module not loaded, no <c>[McpTool]</c> anywhere,
    /// ABP's api-definition endpoint disabled) before it silently masquerades as a working server.
    /// </summary>
    public bool RequireAtLeastOneTool { get; set; } = true;

    /// <summary>
    /// Optional tool name prefix applied to every generated tool (e.g. <c>"myapp_"</c>).
    /// Helps disambiguate when multiple MCP servers are attached to one agent.
    /// </summary>
    public string? ToolNamePrefix { get; set; }

    /// <summary>
    /// When true (default), the built-in output-schema add-in advertises a JSON Schema for each
    /// method-backed tool's structured result (derived from its return type). Agents use it to know
    /// what a tool returns before calling it — helpful for chaining. Set false to omit output schemas.
    /// </summary>
    public bool IncludeOutputSchema { get; set; } = true;

    /// <summary>
    /// When true (default), the built-in XML-documentation add-in fills tool and parameter descriptions
    /// from the host's XML doc comments (the <c>&lt;summary&gt;</c>/<c>&lt;param&gt;</c> your services already
    /// carry, emitted when <c>GenerateDocumentationFile</c> is on). An explicit
    /// <c>[McpTool(Description = ...)]</c> always wins, and the add-in is a silent no-op when no XML doc
    /// file is present. Set false to keep mechanical descriptions.
    /// </summary>
    public bool UseXmlDocumentation { get; set; } = true;

    /// <summary>
    /// Server name advertised to MCP clients in the <c>initialize</c> response.
    /// Defaults to the hosting assembly's product name or <c>"abp-mcp"</c>.
    /// </summary>
    public string? ServerName { get; set; }

    /// <summary>
    /// Server version advertised to MCP clients. Defaults to the hosting assembly's informational version.
    /// </summary>
    public string? ServerVersion { get; set; }

    /// <summary>
    /// Per-tool kill switch. Adding a name here removes the tool from <c>tools/list</c> and
    /// rejects <c>tools/call</c> at the dispatcher boundary. Hot-reload via <c>IOptionsMonitor</c>;
    /// no redeploy required for an emergency disable.
    /// </summary>
    /// <remarks>
    /// This set is per process. For a kill switch shared by every instance, use the
    /// <see cref="Settings.AbpMcpSettingNames.DisabledTools"/> ABP setting; a tool listed in either
    /// place is disabled.
    /// </remarks>
    public ISet<string> DisabledTools { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// How long each instance caches the <see cref="Settings.AbpMcpSettingNames.DisabledTools"/>
    /// setting before reading it again. Default 10 seconds: a tool disabled through the setting is
    /// refused everywhere within this window, without a settings-store read on every tool call.
    /// <see cref="TimeSpan.Zero"/> reads the setting on every request.
    /// </summary>
    public TimeSpan DisabledToolsSettingCacheDuration { get; set; } = TimeSpan.FromSeconds(10);

    private TimeSpan _toolListCacheDuration = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long a client may reuse a <c>tools/list</c> result before asking again, advertised as its <c>ttlMs</c>
    /// (MCP 2026-07-28). Default 60 seconds. The list is filtered per caller (permissions and the kill switch), so it is
    /// always marked <c>cacheScope: "private"</c>: a shared cache never serves one user's list to another.
    /// </summary>
    /// <remarks>
    /// The trade-off: a longer value saves requests, but a caller who loses a permission, or a tool switched off through
    /// <see cref="DisabledTools"/> or the setting, can stay in a client's cached list for that long. The call itself is
    /// refused at once either way, since <c>tools/call</c> checks permissions and the kill switch on every call. Stateful
    /// sessions also get <c>notifications/tools/list_changed</c>, which tells the client to fetch the list again.
    /// <see cref="TimeSpan.Zero"/> marks the list as stale at once.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan ToolListCacheDuration
    {
        get => _toolListCacheDuration;
        set => _toolListCacheDuration = value >= TimeSpan.Zero
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "ToolListCacheDuration cannot be negative.");
    }

    /// <summary>
    /// Which tools are left out of <c>tools/list</c> (on demand) or pinned in it, by tool-name pattern, without
    /// touching the services. On-demand tools are found through the <c>mcp_search_tools</c> gateway tool and called
    /// through <c>mcp_call_tool</c>/<c>mcp_call_tools</c>, which <c>tools/list</c> advertises whenever at least one
    /// tool is on demand. Precedence, highest first: a <see cref="ToolListingOptions.Listed"/> pin, an
    /// <see cref="ToolListingOptions.OnDemand"/> pattern, <c>[McpTool(Listing = ...)]</c>, the default (listed).
    /// </summary>
    /// <example>
    /// <code>
    /// Configure&lt;AbpMcpOptions&gt;(o =>
    /// {
    ///     o.ToolListing.OnDemand("Jira*", "*_Delete");
    ///     o.ToolListing.Listed("Jira_GetIssue");   // pins win over OnDemand
    /// });
    /// </code>
    /// </example>
    public ToolListingOptions ToolListing { get; } = new();

    /// <summary>
    /// Assemblies to scan for <c>[McpTool]</c>-tagged services. Mirrors ABP's
    /// <c>options.ConventionalControllers.Create(typeof(MyModule).Assembly, ...)</c> shape.
    /// </summary>
    /// <example>
    /// <code>
    /// Configure&lt;AbpMcpOptions&gt;(opts =>
    /// {
    ///     opts.ExposedAssemblies.Create(typeof(BookStoreApplicationModule).Assembly);
    /// });
    /// </code>
    /// </example>
    /// <remarks>
    /// Each registered assembly is also registered with ABP's <c>ConventionalControllers</c> (unless the
    /// host already did), so this call alone is enough. With <see cref="AutoDiscoverAssemblies"/> on, most
    /// hosts need no registration at all.
    /// </remarks>
    public ExposedAssembliesCollection ExposedAssemblies { get; } = new();

    /// <summary>
    /// When true (default), every ABP module assembly that declares <c>[McpTool]</c> services is added to
    /// <see cref="ExposedAssemblies"/> automatically, so <c>[DependsOn]</c> on the module is enough. Only
    /// assemblies that reference abp-mcp directly are scanned. Set false to expose only the assemblies
    /// you register yourself.
    /// </summary>
    public bool AutoDiscoverAssemblies { get; set; } = true;

    /// <summary>
    /// Pluggable tool-name normalizer. The default strips <c>AppService</c>/<c>ApplicationService</c>/<c>Service</c>
    /// suffixes from the type name and <c>Async</c> suffix from the method, joining with <c>_</c>,
    /// then prepends <see cref="ToolNamePrefix"/>.
    /// </summary>
    /// <remarks>
    /// Returning a string already containing only ASCII letters, digits, and underscores is required
    /// by the MCP spec. The normalizer is responsible for compliance.
    /// </remarks>
    public Func<ToolNamingContext, string> ToolNameNormalizer { get; set; } =
        DefaultToolNameNormalizer.Normalize;
}

/// <summary>
/// Context passed to <see cref="AbpMcpOptions.ToolNameNormalizer"/>.
/// </summary>
public sealed class ToolNamingContext
{
    /// <summary>The application service type defining the method.</summary>
    public required Type ServiceType { get; init; }

    /// <summary>The method being exposed.</summary>
    public required MethodInfo Method { get; init; }

    /// <summary>The configured <see cref="AbpMcpOptions.ToolNamePrefix"/>, if any.</summary>
    public string? ConfiguredPrefix { get; init; }
}

/// <summary>
/// Built-in tool name normalizer. Public so callers can compose with it
/// (call default first, then post-process).
/// </summary>
public static class DefaultToolNameNormalizer
{
    private static readonly string[] MethodSuffixes = ["Async"];
    private static readonly string[] ServiceSuffixes = ["AppService", "ApplicationService", "Service"];

    /// <summary>Apply the default naming rule.</summary>
    public static string Normalize(ToolNamingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var service = ServiceShortName(context.ServiceType);
        var method = MethodShortName(context.Method);
        var raw = $"{service}_{method}";

        return string.IsNullOrEmpty(context.ConfiguredPrefix)
            ? raw
            : context.ConfiguredPrefix + raw;
    }

    /// <summary>The service's name without its <c>AppService</c>, <c>ApplicationService</c> or <c>Service</c> suffix.</summary>
    internal static string ServiceShortName(Type serviceType) => StripSuffix(serviceType.Name, ServiceSuffixes);

    /// <summary>The method's name without its <c>Async</c> suffix.</summary>
    internal static string MethodShortName(MethodInfo method) => StripSuffix(method.Name, MethodSuffixes);

    private static string StripSuffix(string value, IReadOnlyList<string> suffixes)
    {
        foreach (var suffix in suffixes)
        {
            if (value.EndsWith(suffix, StringComparison.Ordinal) && value.Length > suffix.Length)
            {
                return value[..^suffix.Length];
            }
        }

        return value;
    }
}

/// <summary>
/// Collection of assemblies to scan for MCP-eligible services.
/// Shaped after ABP's <c>ConventionalControllerSettings</c>.
/// </summary>
public sealed class ExposedAssembliesCollection : IEnumerable<ExposedAssemblyEntry>
{
    private readonly List<ExposedAssemblyEntry> _entries = new();

    /// <summary>Number of registered entries.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Registers <paramref name="assembly"/> for scanning. Returns the entry so callers can
    /// configure per-assembly options once we expose them (predicates, glob filters in v0.2).
    /// </summary>
    public ExposedAssemblyEntry Create(Assembly assembly, Action<ExposedAssemblyEntry>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var entry = new ExposedAssemblyEntry(assembly);
        configure?.Invoke(entry);
        _entries.Add(entry);
        return entry;
    }

    /// <summary>True when no assemblies have been registered (the reader will fall back to scanning all loaded ABP modules).</summary>
    public bool IsEmpty => _entries.Count == 0;

    /// <summary>True when <paramref name="assembly"/> has been registered.</summary>
    public bool Contains(Assembly assembly) => _entries.Any(e => e.Assembly == assembly);

    /// <inheritdoc/>
    public IEnumerator<ExposedAssemblyEntry> GetEnumerator() => _entries.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// One registered scan target. Per-assembly knobs (predicates, glob filters) will hang here in v0.2.
/// </summary>
public sealed class ExposedAssemblyEntry
{
    /// <summary>The assembly to scan.</summary>
    public Assembly Assembly { get; }

    /// <summary>
    /// True when abp-mcp added this entry by scanning the module graph
    /// (<see cref="AbpMcpOptions.AutoDiscoverAssemblies"/>) rather than the host registering it.
    /// </summary>
    public bool IsAutoDiscovered { get; internal set; }

    /// <summary>Construct an entry for the given assembly.</summary>
    public ExposedAssemblyEntry(Assembly assembly) => Assembly = assembly;
}
