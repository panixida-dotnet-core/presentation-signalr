using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Presentation.SignalR.Analyzers.Hubs;
using PANiXiDA.Core.Presentation.SignalR.CodeFixes.Hubs;
using PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.CodeFixes.UnitTests.Hubs;

internal sealed class HubFixWorkspace : FixAllContext.DiagnosticProvider
{
    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static Project AddProject(Solution solution, string projectName, params string[] sources)
    {
        var project = solution.AddProject(projectName, projectName, LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .WithMetadataReferences(References);
        foreach (var source in sources)
        {
            project = project.AddDocument($"Hub{project.DocumentIds.Count}.cs", SourceText.From(source)).Project;
        }

        return project;
    }

    internal static async Task<IReadOnlyList<CodeAction>> ActionsAsync(Document document)
    {
        var actions = new List<CodeAction>();
        var provider = new HubOperationNameCodeFixProvider();
        var diagnostic = (await new HubFixWorkspace().GetDocumentDiagnosticsAsync(document, Token)).ShouldHaveSingleItem();
        provider.FixableDiagnosticIds.ShouldContain(diagnostic.Id);
        await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), Token));
        return actions;
    }

    internal static async Task<Solution> ApplyAsync(CodeAction action) =>
        (await action.GetOperationsAsync(Token)).OfType<ApplyChangesOperation>().ShouldHaveSingleItem().ChangedSolution;

    internal static async Task<Solution> FixAllAsync(Document document, FixAllScope scope, string id)
    {
        var provider = new HubOperationNameCodeFixProvider();
        var context = new FixAllContext(document, provider, scope, id, [id], new HubFixWorkspace(), Token);
        var action = await provider.GetFixAllProvider().GetFixAsync(context);
        return await ApplyAsync(action.ShouldNotBeNull());
    }

    internal static async Task<(IReadOnlyList<Diagnostic> Diagnostics, string Generated)> AnalyzeAsync(Project project, CancellationToken token)
    {
        var compilation = (await project.GetCompilationAsync(token)).ShouldNotBeNull();
        var driver = CSharpGeneratorDriver.Create(new HubRegistrationGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var errors, token);
        updated.GetDiagnostics(token).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var warnings = await compilation.WithAnalyzers([new HubOperationNameAnalyzer()]).GetAnalyzerDiagnosticsAsync(token);
        return ([.. errors, .. warnings], driver.GetRunResult().GeneratedTrees.Single().ToString());
    }

    public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
    {
        var tree = await document.GetSyntaxTreeAsync(cancellationToken);
        return (await GetAllDiagnosticsAsync(document.Project, cancellationToken)).Where(diagnostic => diagnostic.Location.SourceTree == tree);
    }

    public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
        Task.FromResult(Enumerable.Empty<Diagnostic>());

    public override async Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
        (await AnalyzeAsync(project, cancellationToken)).Diagnostics;
}
