// ---------------------------------------------------------------------------
// ToolSurfaceTests - parity guard: the indexer must declare exactly its two
// read tools by name (search_index + semantic_search on IndexTools), each
// carrying an McpServerTool attribute and a description. A dropped/renamed tool
// fails here.
// ---------------------------------------------------------------------------

using System.Reflection;
using ModelContextProtocol.Server;
using OpdsRag.Indexer;
using Xunit;

namespace OpdsRag.Indexer.Tests;

public sealed class ToolSurfaceTests
{
    private static readonly string[] Expected =
    {
        "search_index", "semantic_search",
    };

    private static IEnumerable<(string name, MethodInfo m)> ToolMethods(Type t) =>
        t.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Select(m => (attr: m.GetCustomAttribute<McpServerToolAttribute>(), m))
            .Where(x => x.attr is not null)
            .Select(x => (x.attr!.Name!, x.m));

    private static IEnumerable<(string name, MethodInfo m)> AllToolMethods() =>
        ToolMethods(typeof(IndexTools));

    [Fact]
    public void ToolTypesCarryMcpServerToolTypeAttribute()
    {
        Assert.NotNull(typeof(IndexTools).GetCustomAttribute<McpServerToolTypeAttribute>());
    }

    [Fact]
    public void ExposesExactlyTheTwoTools()
    {
        var names = AllToolMethods().Select(t => t.name).OrderBy(n => n).ToArray();
        Assert.Equal(Expected.OrderBy(n => n).ToArray(), names);
    }

    [Fact]
    public void EveryToolHasADescription()
    {
        foreach (var (name, m) in AllToolMethods())
        {
            var desc = m.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>();
            Assert.True(desc is not null && !string.IsNullOrWhiteSpace(desc.Description),
                $"tool '{name}' is missing a [Description]");
        }
    }
}
