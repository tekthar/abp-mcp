using System.Text;
using System.Text.Json.Nodes;
using Volo.Abp.Http;

namespace AbpMcp.Metadata;

/// <summary>
/// The behaviour hints a tool advertises (MCP <c>ToolAnnotations</c>), already resolved. A null hint is left out of
/// <c>tools/list</c>, so the client applies the protocol's default.
/// </summary>
internal sealed record ResolvedToolHints(bool? ReadOnly, bool? Destructive, bool? Idempotent, bool OpenWorld);

/// <summary>
/// Resolves a tool's title and behaviour hints (#132). Explicit values, from <c>[McpTool]</c> or an add-in, win; otherwise
/// the hints follow the HTTP verb of the parallel REST action:
/// <list type="table">
///   <listheader><term>Verb</term><description>readOnly / destructive / idempotent</description></listheader>
///   <item><term>GET</term><description>true / false / true</description></item>
///   <item><term>PUT</term><description>false / false / true</description></item>
///   <item><term>DELETE</term><description>false / true / true</description></item>
///   <item><term>POST and others</term><description>false / false / false</description></item>
/// </list>
/// <c>openWorldHint</c> is false unless set: an ABP application service acts on the host's own data.
/// </summary>
internal static class ToolHints
{
    /// <summary>
    /// The verb of the parallel REST action: the api-definition's when known, else ABP's method-name convention
    /// (<c>Get*</c> is GET). Null for a dynamic tool with no verb.
    /// </summary>
    public static string? Verb(ToolDescriptor tool) =>
        tool.HttpMethod
        ?? (tool.Method is null ? null : HttpMethodHelper.GetConventionalVerbForMethodName(tool.Method.Name));

    /// <summary>The hints to advertise for <paramref name="tool"/>.</summary>
    public static ResolvedToolHints Resolve(ToolDescriptor tool)
    {
        var row = Verb(tool)?.ToUpperInvariant() switch
        {
            null => null,
            "GET" => new ResolvedToolHints(true, false, true, false),
            "PUT" => new ResolvedToolHints(false, false, true, false),
            "DELETE" => new ResolvedToolHints(false, true, true, false),
            _ => new ResolvedToolHints(false, false, false, false),
        };

        // A destructive tool cannot be read-only, and a read-only one is neither destructive nor changes anything on a
        // repeat; an explicit value for one hint therefore adjusts the verb's value for the others.
        var readOnly = tool.ReadOnlyHint ?? (tool.DestructiveHint == true ? false : row?.ReadOnly);
        var destructive = tool.DestructiveHint ?? (readOnly == true ? false : row?.Destructive);
        var idempotent = tool.IdempotentHint ?? (readOnly == true ? true : row?.Idempotent);

        return new ResolvedToolHints(readOnly, destructive, idempotent, tool.OpenWorldHint ?? false);
    }

    /// <summary>
    /// <paramref name="hints"/> as the protocol's <c>annotations</c> object, which is what <c>mcp_describe_tools</c>
    /// returns (it mirrors <c>tools/list</c>). A null hint is left out, as the SDK leaves it out of <c>tools/list</c>.
    /// </summary>
    public static JsonObject ToProtocolJson(ResolvedToolHints hints)
    {
        var json = new JsonObject();
        if (hints.ReadOnly is { } readOnly)
        {
            json["readOnlyHint"] = readOnly;
        }

        if (hints.Destructive is { } destructive)
        {
            json["destructiveHint"] = destructive;
        }

        if (hints.Idempotent is { } idempotent)
        {
            json["idempotentHint"] = idempotent;
        }

        json["openWorldHint"] = hints.OpenWorld;
        return json;
    }

    /// <summary>
    /// The tool's display title: <see cref="ToolDescriptor.Title"/> when set; else "Service: method words" from the
    /// service and method names (<c>MemberAppService.GetListAsync</c> gives "Member: get list"), or from
    /// <see cref="ToolDescriptor.Name"/> split at its last underscore for a dynamic tool.
    /// </summary>
    public static string Title(ToolDescriptor tool)
    {
        if (!string.IsNullOrWhiteSpace(tool.Title))
        {
            return tool.Title;
        }

        if (tool.ServiceType is not null && tool.Method is not null)
        {
            return Join(
                DefaultToolNameNormalizer.ServiceShortName(tool.ServiceType),
                DefaultToolNameNormalizer.MethodShortName(tool.Method));
        }

        var name = tool.Name.Trim('_');
        var cut = name.LastIndexOf('_');
        return cut > 0 ? Join(name[..cut], name[(cut + 1)..]) : Sentence(name);
    }

    private static string Join(string subject, string action)
    {
        var words = Sentence(subject);
        var verb = Words(action, capitalizeFirst: false);
        return verb.Length == 0 ? words : $"{words}: {verb}";
    }

    private static string Sentence(string value) => Words(value, capitalizeFirst: true);

    /// <summary>
    /// Splits PascalCase, camelCase, snake_case and kebab-case into lower-case words (digits stay with the letters before
    /// them), keeping acronyms ("AI", "HTML") as
    /// they are; the first word is capitalized when <paramref name="capitalizeFirst"/>.
    /// </summary>
    private static string Words(string value, bool capitalizeFirst)
    {
        var words = new List<string>();
        var current = new StringBuilder();

        void Flush()
        {
            if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c is '_' or '-' or ' ' or '.')
            {
                Flush();
                continue;
            }

            if (current.Length > 0 && char.IsUpper(c))
            {
                var previous = value[i - 1];
                var nextIsLower = i + 1 < value.Length && char.IsLower(value[i + 1]);

                // "GetList" splits before "L"; "HTMLBody" splits before "B" (the last capital of an acronym starts the
                // next word); "AI" stays whole.
                if (!char.IsUpper(previous) || nextIsLower)
                {
                    Flush();
                }
            }

            current.Append(c);
        }

        Flush();

        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var isAcronym = word.Length > 1 && word.All(ch => !char.IsLetter(ch) || char.IsUpper(ch));
            if (!isAcronym)
            {
                word = word.ToLowerInvariant();
            }

            if (i == 0 && capitalizeFirst && word.Length > 0)
            {
                word = char.ToUpperInvariant(word[0]) + word[1..];
            }

            words[i] = word;
        }

        return string.Join(' ', words);
    }
}
