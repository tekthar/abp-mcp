namespace AbpMcp.Attributes;

/// <summary>
/// Marks an ABP application service type or method as exposed through the MCP endpoint.
/// Exposure is opt-in by default. A service or method without this attribute is not
/// visible to MCP clients.
/// </summary>
/// <remarks>
/// This attribute mirrors the role of <c>[RemoteService(IsEnabled = ...)]</c> in ABP's
/// conventional controllers world: a single, declarative knob developers reach for first.
///
/// Placement semantics:
/// <list type="bullet">
///   <item>On a class implementing <c>IApplicationService</c>: exposes the whole service.
///     Methods can still be hidden individually with <see cref="McpIgnoreAttribute"/>.</item>
///   <item>On a method: exposes only that method. The containing service is implicitly included.</item>
/// </list>
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
public sealed class McpToolAttribute : Attribute
{
    /// <summary>Optional override for the MCP tool name. Bypasses the configured <c>ToolNameNormalizer</c>.</summary>
    public string? Name { get; init; }

    /// <summary>Optional override for the tool description. When null, the default mechanical description is used.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether the tool is advertised in <c>tools/list</c> (<see cref="McpToolListing.Listed"/>, the default) or kept
    /// out of it and found through the gateway tools (<see cref="McpToolListing.OnDemand"/>). On a class it applies to
    /// every method the class exposes; <c>[McpTool]</c> on a method replaces the class's attribute, Listing included.
    /// The host's <c>AbpMcpOptions.ToolListing</c> patterns win over this value.
    /// </summary>
    public McpToolListing Listing { get; init; } = McpToolListing.Listed;

    /// <summary>
    /// Optional display title advertised in <c>tools/list</c>. When null, the title is made from the service and method
    /// names (<c>MemberAppService.GetListAsync</c> becomes "Member: get list").
    /// </summary>
    public string? Title { get; init; }

    private readonly bool? _readOnly;
    private readonly bool? _destructive;
    private readonly bool? _idempotent;
    private readonly bool? _openWorld;

    /// <summary>
    /// Overrides the tool's <c>readOnlyHint</c>, which otherwise follows the action's HTTP verb (true for <c>GET</c>).
    /// Set it on a <c>POST</c> action that only reads, such as a search that takes a body. A hint for clients only: it
    /// does not change the action's unit of work. Read <see cref="ReadOnlyHint"/> to see whether it was set.
    /// </summary>
    public bool ReadOnly { get => _readOnly ?? false; init => _readOnly = value; }

    /// <summary>
    /// Overrides the tool's <c>destructiveHint</c>, which otherwise follows the action's HTTP verb (true for
    /// <c>DELETE</c> only). Set it on a <c>POST</c> or <c>PUT</c> action whose effect cannot be taken back, such as
    /// sending a message or purging data. Cannot be combined with <c>ReadOnly = true</c>. Read
    /// <see cref="DestructiveHint"/> to see whether it was set.
    /// </summary>
    public bool Destructive { get => _destructive ?? false; init => _destructive = value; }

    /// <summary>
    /// Overrides the tool's <c>idempotentHint</c>, which otherwise follows the action's HTTP verb (true for <c>GET</c>,
    /// <c>PUT</c> and <c>DELETE</c>). Read <see cref="IdempotentHint"/> to see whether it was set.
    /// </summary>
    public bool Idempotent { get => _idempotent ?? false; init => _idempotent = value; }

    /// <summary>
    /// Overrides the tool's <c>openWorldHint</c>, which is otherwise false: an application service acts on the host's own
    /// data. Set it on an action that reaches outside systems on the caller's behalf, such as one that calls a public API
    /// or sends e-mail. Read <see cref="OpenWorldHint"/> to see whether it was set.
    /// </summary>
    public bool OpenWorld { get => _openWorld ?? false; init => _openWorld = value; }

    /// <summary>The <see cref="ReadOnly"/> value when it was set, or null when the HTTP verb decides.</summary>
    public bool? ReadOnlyHint => _readOnly;

    /// <summary>The <see cref="Destructive"/> value when it was set, or null when the HTTP verb decides.</summary>
    public bool? DestructiveHint => _destructive;

    /// <summary>The <see cref="Idempotent"/> value when it was set, or null when the HTTP verb decides.</summary>
    public bool? IdempotentHint => _idempotent;

    /// <summary>The <see cref="OpenWorld"/> value when it was set, or null for the default (false).</summary>
    public bool? OpenWorldHint => _openWorld;
}
