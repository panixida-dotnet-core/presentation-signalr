using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Host;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Presentation.SignalR.CodeFixes.Hubs;

using static PANiXiDA.Core.Presentation.SignalR.CodeFixes.UnitTests.Hubs.HubFixWorkspace;

namespace PANiXiDA.Core.Presentation.SignalR.CodeFixes.UnitTests.Hubs;

public sealed partial class HubOperationNameCodeFixProviderTests
{
    [Theory(DisplayName = "Stale names and incomplete syntax cannot remove unrelated attributes")]
    [InlineData("public void Read() { }")]
    [InlineData("[return: Microsoft.AspNetCore.Routing.EndpointName(\"\")] public void Read() { }")]
    [InlineData("[System.Obsolete] public void Read() { }")]
    [InlineData("[Unknown(\"\")] public void Read() { }")]
    [InlineData("[Microsoft.AspNetCore.Routing.EndpointName(\"Read\")] public void Read() { }")]
    [InlineData("[Microsoft.AspNetCore.Routing.EndpointName(null)] public void Read() { }")]
    [InlineData("[Microsoft.AspNetCore.Routing.EndpointName(System.Environment.MachineName)] public void Read() { }")]
    [InlineData("[Microsoft.AspNetCore.Routing.EndpointName(] public void Read() { }")]
    [InlineData("[Microsoft.AspNetCore.Routing.EndpointGroupName(\"\")] public void Read() { }")]
    public async Task RegisterCodeFixes_ShouldRecheckAttribute(string declaration)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Hub(declaration)).Documents.Single();

        await AssertNoFixAsync(document, EmptyAttribute, "Read");
    }

    [Theory(DisplayName = "A stale mapping diagnostic does not modify another argument or an unresolved call")]
    [InlineData("builder.WithOperation(\"Read\", name: \"Valid\", summary: \"\")")]
    [InlineData("builder.WithOperation(\"Read\", name: \" \", summary: \"\")")]
    [InlineData("Missing(\"\")")]
    [InlineData("var name = \"\"")]
    public async Task RegisterCodeFixes_ShouldRecheckCall(string statement)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Mapping(statement)).Documents.Single();

        await AssertNoFixAsync(document, BlankName, "\"\"");
    }

    [Theory(DisplayName = "Only the intended diagnostic and member can trigger removal")]
    [InlineData(EmptyAttribute, "Documented")]
    [InlineData("PSIGNALR103", "Read")]
    public async Task RegisterCodeFixes_ShouldIgnoreOtherLocationsAndDiagnostics(string id, string marker)
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Hub("""
            [Microsoft.AspNetCore.Routing.EndpointName("")] public void Read() { }
            """)).Documents.Single();

        await AssertNoFixAsync(document, id, marker);
    }

    [Fact(DisplayName = "An inline method attribute can be removed without deleting the method on its line")]
    public async Task RegisterCodeFixes_ShouldKeepInlineDeclaration()
    {
        using var workspace = new AdhocWorkspace();
        var document = AddProject(workspace.CurrentSolution, "App", Hub("""
            [method: Microsoft.AspNetCore.Routing.EndpointName("")] public void Read() { }
            """)).Documents.Single();

        var updated = await ApplyAsync((await ActionsAsync(document)).ShouldHaveSingleItem());

        var (diagnostics, generated) = await AnalyzeAsync(updated.GetProject(document.Project.Id)!, Token);
        diagnostics.ShouldBeEmpty();
        generated.ShouldContain("ApiOperationMetadata(\"Read\"");
    }

    [Fact(DisplayName = "A document without a semantic model has no code fixes")]
    public async Task RegisterCodeFixes_ShouldIgnoreTextDocuments()
    {
        var host = MefHostServices.Create(MefHostServices.DefaultAssemblies.Add(typeof(TextLanguage).Assembly));
        using var workspace = new AdhocWorkspace(host);
        var project = workspace.AddProject("Notes", TextLanguage.Name);
        var document = project.AddDocument("Notes.txt", "Read");

        await AssertNoFixAsync(document, EmptyAttribute, "Read");
    }

    private static async Task AssertNoFixAsync(Document document, string id, string marker)
    {
        var source = await document.GetTextAsync(Token);
        var span = new TextSpan(source.ToString().IndexOf(marker, StringComparison.Ordinal), marker.Length);
        var location = Location.Create("Hub.cs", span, source.Lines.GetLinePositionSpan(span));
        var rule = new DiagnosticDescriptor(id, "Operation name", "Operation name", "PSignalR", DiagnosticSeverity.Warning, true);
        var context = new CodeFixContext(document, Diagnostic.Create(rule, location),
            (action, _) => Assert.Fail($"Unexpected fix: {action.Title}"), Token);

        await new HubOperationNameCodeFixProvider().RegisterCodeFixesAsync(context);
    }

    [ExportLanguageService(typeof(TextLanguage), TextLanguage.Name), System.Composition.Shared]
    internal sealed class TextLanguage : ILanguageService
    {
        internal const string Name = "SignalR.Tests.Text";
    }
}
