using System.Reflection;
using System.Text.Json.Nodes;
using AbpMcp.Attributes;
using AbpMcp.Metadata;
using FluentAssertions;
using Volo.Abp.Http.Modeling;

namespace AbpMcp.Tests;

/// <summary>#132: tool titles and behaviour hints (MCP <c>ToolAnnotations</c>), resolved from the verb and from overrides.</summary>
public class ToolHintsTests
{
    [Theory]
    [InlineData("GET", true, false, true)]
    [InlineData("get", true, false, true)]
    [InlineData("PUT", false, false, true)]
    [InlineData("DELETE", false, true, true)]
    [InlineData("POST", false, false, false)]
    [InlineData("PATCH", false, false, false)]
    public void Hints_FollowTheVerb(string verb, bool readOnly, bool destructive, bool idempotent) =>
        ToolHints.Resolve(Tool(verb)).Should().Be(new ResolvedToolHints(readOnly, destructive, idempotent, OpenWorld: false));

    [Fact]
    public void Hints_UseTheMethodNameConvention_WhenTheVerbIsUnknown() =>
        ToolHints.Resolve(MethodTool(nameof(SampleAppService.GetListAsync)) with { HttpMethod = null })
            .Should().Be(new ResolvedToolHints(true, false, true, false));

    [Fact]
    public void DynamicToolWithNoVerb_ClaimsNothing_ButOpenWorldFalse() =>
        ToolHints.Resolve(Tool(verb: null)).Should().Be(new ResolvedToolHints(null, null, null, false));

    [Fact]
    public void ReadOnlyOverride_OnAPost_MakesItNonDestructiveAndIdempotent() =>
        ToolHints.Resolve(Tool("POST") with { ReadOnlyHint = true }).Should().Be(new ResolvedToolHints(true, false, true, false));

    [Fact]
    public void DestructiveOverride_OnAGet_MakesItNotReadOnly() =>
        ToolHints.Resolve(Tool("GET") with { DestructiveHint = true }).Should().Be(new ResolvedToolHints(false, true, true, false));

    [Fact]
    public void DestructiveOverride_OnAPost_KeepsThePostsIdempotence() =>
        ToolHints.Resolve(Tool("POST") with { DestructiveHint = true }).Should().Be(new ResolvedToolHints(false, true, false, false));

    [Fact]
    public void ExplicitHints_WinOverTheVerb() =>
        ToolHints.Resolve(Tool("GET") with { ReadOnlyHint = false, IdempotentHint = false, OpenWorldHint = true })
            .Should().Be(new ResolvedToolHints(false, false, false, true));

    [Fact]
    public void ProtocolJson_LeavesOutTheHintsNobodyClaimed()
    {
        ToolHints.ToProtocolJson(new ResolvedToolHints(null, null, null, false)).ToJsonString()
            .Should().Be("""{"openWorldHint":false}""");
        ToolHints.ToProtocolJson(new ResolvedToolHints(true, false, true, false)).ToJsonString()
            .Should().Be("""{"readOnlyHint":true,"destructiveHint":false,"idempotentHint":true,"openWorldHint":false}""");
    }

    [Theory]
    [InlineData(nameof(SampleAppService.GetListAsync), "Sample: get list")]
    [InlineData(nameof(SampleAppService.GetAIUsageAsync), "Sample: get AI usage")]
    [InlineData(nameof(SampleAppService.SetHTMLBodyAsync), "Sample: set HTML body")]
    [InlineData(nameof(SampleAppService.Publish), "Sample: publish")]
    public void Title_ComesFromTheServiceAndMethod(string method, string title) =>
        ToolHints.Title(MethodTool(method)).Should().Be(title);

    [Fact]
    public void Title_SplitsTheServiceName() =>
        ToolHints.Title(MethodTool(nameof(NewsletterDesignAppService.GetHtmlAsync), typeof(NewsletterDesignAppService)))
            .Should().Be("Newsletter design: get html");

    [Theory]
    [InlineData("Library_Overview", "Library: overview")]
    [InlineData("Jira_GetIssue", "Jira: get issue")]
    [InlineData("mcp_search_tools", "Mcp search: tools")]
    [InlineData("overview", "Overview")]
    [InlineData("_Odd_", "Odd")]
    public void Title_OfADynamicTool_ComesFromItsName(string name, string title) =>
        ToolHints.Title(Tool(verb: null) with { Name = name }).Should().Be(title);

    [Fact]
    public void ExplicitTitle_Wins() =>
        ToolHints.Title(MethodTool(nameof(SampleAppService.GetListAsync)) with { Title = "All samples" }).Should().Be("All samples");

    [Fact]
    public void Attribute_HintsAreUnsetUntilSet()
    {
        var unset = new McpToolAttribute();
        unset.ReadOnlyHint.Should().BeNull();
        unset.DestructiveHint.Should().BeNull();
        unset.IdempotentHint.Should().BeNull();
        unset.OpenWorldHint.Should().BeNull();

        var set = new McpToolAttribute { ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true };
        set.ReadOnlyHint.Should().BeFalse("an explicit false is an override too");
        set.DestructiveHint.Should().BeTrue();
        set.IdempotentHint.Should().BeFalse();
        set.OpenWorldHint.Should().BeTrue();
    }

    [Fact]
    public void Builder_CopiesTheAttributesTitleAndHints()
    {
        var descriptor = Build(nameof(SampleAppService.Publish), "POST");

        descriptor.Title.Should().Be("Publish the sample");
        descriptor.DestructiveHint.Should().BeTrue();
        descriptor.OpenWorldHint.Should().BeTrue();
        descriptor.ReadOnlyHint.Should().BeNull();
        descriptor.IdempotentHint.Should().BeNull();
    }

    [Fact]
    public void Builder_RefusesAToolThatIsBothReadOnlyAndDestructive()
    {
        var act = () => Build(nameof(SampleAppService.Contradiction), "POST");

        act.Should().Throw<AbpMcpConfigurationException>().WithMessage("*both ReadOnly = true and Destructive = true*");
    }

    private static ToolDescriptor Build(string methodName, string verb)
    {
        var method = typeof(SampleAppService).GetMethod(methodName)!;
        return new ToolDescriptorBuilder().Build(
            typeof(SampleAppService),
            method,
            new ActionApiDescriptionModel { Name = method.Name, HttpMethod = verb },
            method.GetCustomAttribute<McpToolAttribute>()!,
            new AbpMcpOptions());
    }

    private static ToolDescriptor Tool(string? verb) => new()
    {
        Name = "Some_Tool",
        Description = "A tool.",
        HttpMethod = verb,
        InputSchema = new JsonObject { ["type"] = "object" },
        ParameterNames = Array.Empty<string>(),
        RequiredPermissions = Array.Empty<string>(),
    };

    private static ToolDescriptor MethodTool(string methodName, Type? service = null)
    {
        service ??= typeof(SampleAppService);
        return Tool("POST") with { ServiceType = service, Method = service.GetMethod(methodName)! };
    }

    private sealed class SampleAppService
    {
        public Task GetListAsync() => Task.CompletedTask;

        public Task GetAIUsageAsync() => Task.CompletedTask;

        public Task SetHTMLBodyAsync() => Task.CompletedTask;

        [McpTool(Title = "Publish the sample", Destructive = true, OpenWorld = true)]
        public void Publish()
        {
        }

        [McpTool(ReadOnly = true, Destructive = true)]
        public void Contradiction()
        {
        }
    }

    private sealed class NewsletterDesignAppService
    {
        public Task GetHtmlAsync() => Task.CompletedTask;
    }
}
