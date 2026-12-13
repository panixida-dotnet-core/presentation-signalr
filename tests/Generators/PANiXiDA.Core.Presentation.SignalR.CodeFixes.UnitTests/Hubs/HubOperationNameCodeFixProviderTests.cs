using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;

using static PANiXiDA.Core.Presentation.SignalR.CodeFixes.UnitTests.Hubs.HubFixWorkspace;

namespace PANiXiDA.Core.Presentation.SignalR.CodeFixes.UnitTests.Hubs;

public sealed partial class HubOperationNameCodeFixProviderTests
{
    private const string BlankName = "PSIGNALR001";
    private const string EmptyAttribute = "PSIGNALR104";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(DisplayName = "Removing a blank EndpointName leaves the wire target and summary intact")]
    public async Task RegisterCodeFixes_ShouldUseClrNameForDocumentation()
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Hub("""
            /// <summary>Reads state.</summary>
            [HubMethodName("wire"), Microsoft.AspNetCore.Routing.EndpointName(" ")]
            public void Read() { }
            """)).Documents.Single();

        var action = (await ActionsAsync(document)).ShouldHaveSingleItem();
        action.EquivalenceKey.ShouldBe(EmptyAttribute);
        var updated = (await ApplyAsync(action)).GetDocument(document.Id)!;

        var (diagnostics, generated) = await AnalyzeAsync(updated.Project, Token);
        diagnostics.ShouldBeEmpty();
        generated.ShouldContain("HubMethodDescription(\"wire\"");
        generated.ShouldContain("ApiOperationMetadata(\"Read\", \"Reads state.\")");
        (await updated.GetTextAsync(Token)).ToString().ShouldNotContain("EndpointName");
    }

    [Fact(DisplayName = "Removing a standalone attribute keeps XML documentation and indentation")]
    public async Task RegisterCodeFixes_ShouldRemoveOnlyTheAttributeLine()
    {
        using var workspace = new AdhocWorkspace();
        var source = Hub("""
            /// <summary>Reads state.</summary>
            [Microsoft.AspNetCore.Routing.EndpointName("")]
            [HubMethodName("wire")]
            public void Read() { }
            """);
        var document = AddProject(workspace.CurrentSolution, "App", source).Documents.Single();

        var action = (await ActionsAsync(document)).ShouldHaveSingleItem();
        var updated = (await ApplyAsync(action)).GetDocument(document.Id)!;

        var expected = string.Join('\n', source.Split('\n').Where(line => !line.Contains("EndpointName")));
        (await updated.GetTextAsync(Token)).ToString().ShouldBe(expected);
        (await AnalyzeAsync(updated.Project, Token)).Generated.ShouldContain("ApiOperationMetadata(\"Read\", \"Reads state.\")");
    }

    [Theory(DisplayName = "Inheriting an operation name preserves the summary, argument order and neighboring comments")]
    [InlineData("builder.WithOperation(\"Read\", /* inherit */ \" \", \"Summary\")")]
    [InlineData("HubEndpointConventionBuilderExtensions.WithClientOperation(builder, summary: \"\", name: \" \", methodName: \"Updated\")")]
    public async Task RegisterCodeFixes_ShouldKeepSummary(string call)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Mapping(call)).Documents.Single();

        var action = (await ActionsAsync(document)).ShouldHaveSingleItem();
        action.EquivalenceKey.ShouldBe(BlankName);
        var updated = (await ApplyAsync(action)).GetDocument(document.Id)!;

        (await updated.GetTextAsync(Token)).ToString().ShouldContain(call.Replace("\" \"", "null"));
        (await AnalyzeAsync(updated.Project, Token)).Diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Fixes leave invalid or uncertain metadata for the author to resolve")]
    [InlineData("builder.WithOperation(\"Read\", \" \")")]
    [InlineData("builder.WithOperation(\"Read\", \" \", null)")]
    [InlineData("builder.WithClientOperation(\"Read\", \" \", summary)")]
    [InlineData("builder.WithOperation(\"Read\", Empty, \"Summary\")")]
    public async Task RegisterCodeFixes_ShouldSkipUnsafeNameOverrides(string call)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Mapping(call)).Documents.Single();

        (await ActionsAsync(document)).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Removing an attribute must not discard an embedded comment")]
    public async Task RegisterCodeFixes_ShouldSkipCommentedAttribute()
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Hub("""
            [Microsoft.AspNetCore.Routing.EndpointName(/* pending */ "")]
            public void Read() { }
            """)).Documents.Single();

        (await ActionsAsync(document)).ShouldBeEmpty();
    }

    [Fact(DisplayName = "A null name must not bind a different extension method")]
    public async Task RegisterCodeFixes_ShouldPreserveOverloadSelection()
    {
        using var workspace = new AdhocWorkspace();
        var source = Mapping("""builder.WithOperation("Read", " ", "Summary")""") + """

            public static class LocalExtensions
            {
                public static void WithOperation(this HubEndpointConventionBuilder builder,
                    string methodName, System.Text.StringBuilder name, string summary) { }
            }
            """;
        var document = AddProject(workspace.CurrentSolution, "App", source).Documents.Single();

        (await ActionsAsync(document)).ShouldBeEmpty();
    }

    [Theory(DisplayName = "Fix All repairs multiple names only in the selected scope")]
    [InlineData(BlankName, FixAllScope.Document, 2, 2)]
    [InlineData(BlankName, FixAllScope.Project, 0, 2)]
    [InlineData(BlankName, FixAllScope.Solution, 0, 0)]
    [InlineData(EmptyAttribute, FixAllScope.Document, 2, 2)]
    [InlineData(EmptyAttribute, FixAllScope.Project, 0, 2)]
    [InlineData(EmptyAttribute, FixAllScope.Solution, 0, 0)]
    public async Task FixAll_ShouldRespectScope(string id, FixAllScope scope, int firstRemaining, int secondRemaining)
    {
        using var workspace = new AdhocWorkspace();
        var first = AddProject(workspace.CurrentSolution, "First", Violations(id, "A"), Violations(id, "B"));
        var second = AddProject(first.Solution, "Second", Violations(id, "C"));
        var target = second.Solution.GetDocument(first.DocumentIds[0])!;
        var diagnostics = new HubFixWorkspace();
        (await diagnostics.GetDocumentDiagnosticsAsync(target, Token)).Count().ShouldBe(2);

        var updated = await FixAllAsync(target, scope, id);

        (await diagnostics.GetDocumentDiagnosticsAsync(updated.GetDocument(target.Id)!, Token)).ShouldBeEmpty();
        (await AnalyzeAsync(updated.GetProject(first.Id)!, Token)).Diagnostics.Count.ShouldBe(firstRemaining);
        (await AnalyzeAsync(updated.GetProject(second.Id)!, Token)).Diagnostics.Count.ShouldBe(secondRemaining);
    }

    private static string Violations(string id, string type) => id == BlankName
        ? Mapping("""
            builder.WithOperation("Read", " ", "Description");
            builder.WithClientOperation("Update", name: "", summary: "")
            """, type)
        : Hub("""
            [Microsoft.AspNetCore.Routing.EndpointName("")]
            public void Read() { }
            [Microsoft.AspNetCore.Routing.EndpointName(" ")]
            public void Update() { }
            """, type);

    private static string Mapping(string call, string type = "Mapping") => $$"""
        using Microsoft.AspNetCore.Builder;
        using PANiXiDA.Core.Presentation.SignalR.Hubs;

        public static class {{type}}
        {
            public const string Empty = " ";
            public static void Map(HubEndpointConventionBuilder builder, string summary)
            {
                {{call}};
            }
        }
        """;

    private static string Hub(string members, string type = "Documented") => $$"""
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.SignalR;
        using PANiXiDA.Core.Presentation.SignalR.Hubs;

        public class {{type}} : Hub, IDocumentedHubEndpoint
        {
            public static string Name => "Module";
            public static string Summary => "Summary";
            public static Asp.Versioning.ApiVersion ApiVersion => new(1, 0);
            public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) => hubs.MapHub<{{type}}>("/hub");
            {{members.Replace("\n", "\n    ")}}
        }
        """;
}
