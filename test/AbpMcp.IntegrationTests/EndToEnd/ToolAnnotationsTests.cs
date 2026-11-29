using System.Text.Json;
using FluentAssertions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AbpMcp.IntegrationTests.EndToEnd;

/// <summary>
/// #132, through the MCP SDK's client against the Library sample: tool titles and behaviour hints in <c>tools/list</c>,
/// the list's order and cacheability (MCP 2026-07-28), and a direct call's text block written without escapes.
/// </summary>
[Collection(SampleHostCollection.Name)]
public sealed class ToolAnnotationsTests : IAsyncLifetime
{
    private SampleHost _host = null!;

    public async Task InitializeAsync() => _host = await SampleHost.StartAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [InlineData("Member_Get", true, false, true)]          // GET
    [InlineData("Member_Register", false, false, false)]   // POST (DELETE is in ToolHintsTests: the anonymous caller cannot see Member_Delete)
    [InlineData("Member_List", true, false, true)]         // POST with [McpTool(ReadOnly = true)]
    [InlineData("Library_Overview", true, false, true)]    // a dynamic add-in tool that states ReadOnlyHint
    public async Task ToolsList_AnnotatesEachTool(string name, bool readOnly, bool destructive, bool idempotent)
    {
        await using var client = await _host.ConnectAsync();

        var tool = (await client.ListToolsAsync()).Single(t => t.Name == name).ProtocolTool;

        tool.Annotations.Should().NotBeNull();
        tool.Annotations!.ReadOnlyHint.Should().Be(readOnly);
        tool.Annotations.DestructiveHint.Should().Be(destructive);
        tool.Annotations.IdempotentHint.Should().Be(idempotent);
        tool.Annotations.OpenWorldHint.Should().BeFalse("an application service acts on the host's own data");
    }

    [Theory]
    [InlineData("Member_Get", "Member: get")]
    [InlineData("Catalog_ListAvailableEditions", "Catalog: list available editions")]
    [InlineData("Library_Overview", "Library overview")]   // the add-in's own title
    public async Task ToolsList_GivesEachToolATitle(string name, string title)
    {
        await using var client = await _host.ConnectAsync();

        var tool = (await client.ListToolsAsync()).Single(t => t.Name == name);

        tool.ProtocolTool.Title.Should().Be(title);
        tool.Title.Should().Be(title, "the SDK's client shows the protocol title");
    }

    [Fact]
    public async Task ToolsList_IsSortedByName_AndCacheableOnlyByTheCaller()
    {
        await using var client = await _host.ConnectAsync();

        var result = await client.ListToolsAsync(new ListToolsRequestParams());

        result.Tools.Select(t => t.Name).Should().BeInAscendingOrder(StringComparer.Ordinal);
        result.CacheScope.Should().Be(CacheScope.Private, "the list is filtered per caller");
        result.TimeToLive.Should().Be(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task ToolsList_TimeToLive_FollowsTheOption()
    {
        await using var host = await SampleHost.StartAsync(o => o.ToolListCacheDuration = TimeSpan.FromMinutes(5));
        await using var client = await host.ConnectAsync();

        var result = await client.ListToolsAsync(new ListToolsRequestParams());

        result.TimeToLive.Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ToolsCall_TextBlock_WritesArabicAndHtmlAsTheyAre()
    {
        const string name = "زينب <b>&</b> 'قمر'";
        const string email = "zaynab+mcp@example.org";
        await using var client = await _host.ConnectAsync();

        var result = await client.CallToolAsync("Member_Register", new Dictionary<string, object?>
        {
            ["input"] = new { name, email },
        });

        var text = ((TextContentBlock)result.Content[0]).Text;
        result.IsError.Should().NotBe(true, text);
        text.Should().Contain($"\"name\":\"{name}\"").And.Contain(email).And.NotContain("\\u",
            "the text block is read by a model; escapes made Arabic up to six times longer (#132)");
        JsonDocument.Parse(text).RootElement.GetProperty("name").GetString().Should().Be(name);
        result.StructuredContent!.Value.GetProperty("name").GetString().Should().Be(name);
    }
}
