using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Presentation.SignalR.Analyzers.Architecture;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture;

internal static class StreamingCompilation
{
    internal const string Assembly = "Game.Play.Presentation";
    internal const string Project = "/modules/Play/" + Assembly;
    internal const string StreamNamespace = Assembly + ".Features.Matches.Streaming.State";
    internal const string Folder = Project + "/Features/Matches/Streaming/State";
    internal const string Hub = "public sealed class StateHub : Microsoft.AspNetCore.SignalR.Hub;";
    internal const string HubPath = Folder + "/StateHub.cs";

    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
    ];

    internal static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(params (string Path, string Source)[] files) =>
        CompileAsync(files);

    internal static async Task<ImmutableArray<Diagnostic>> CompileAsync(
        (string Path, string Source)[] files,
        string assembly = Assembly,
        string? project = Project,
        bool includeSignalR = true,
        IIncrementalGenerator? generator = null)
    {
        var token = TestContext.Current.CancellationToken;
        var trees = files.Select(file => CSharpSyntaxTree.ParseText(file.Source, path: file.Path, cancellationToken: token));
        var references = includeSignalR ? References : References.Where(reference =>
            !reference.Display!.Contains("SignalR", StringComparison.Ordinal));
        Compilation compilation = CSharpCompilation.Create(assembly, trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (generator is not null)
        {
            CSharpGeneratorDriver.Create(generator).RunGeneratorsAndUpdateCompilation(compilation, out compilation, out var errors, token);
            errors.ShouldBeEmpty();
        }

        compilation.GetDiagnostics(token).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var options = new AnalyzerOptions([], new OptionsProvider(project));

        var diagnostics = await compilation.WithAnalyzers([new StreamingLayoutAnalyzer()], options).GetAnalyzerDiagnosticsAsync(token);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Id == "PSIGNALR002");
        return diagnostics;
    }

    private sealed class OptionsProvider(string? project) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new ProjectOptions(project);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }

    private sealed class ProjectOptions(string? project) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
        {
            value = key == "build_property.ProjectDir" ? project : null;
            return value is not null;
        }
    }
}
