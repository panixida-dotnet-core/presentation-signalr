using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Presentation.SignalR.Analyzers.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Hubs;

public sealed class HubOperationNameAnalyzerTests
{
    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
    ];

    [Theory(DisplayName = "Both mapping extensions report only the blank name argument, including in generated code")]
    [InlineData("Map.cs", "builder.WithOperation(\"Read\", \"\")", "\"\"")]
    [InlineData("Map.g.cs", "builder.WithClientOperation(\"Updated\", summary: \"Valid\", name: Empty)", "Empty")]
    [InlineData("Map.cs", "HubEndpointConventionBuilderExtensions.WithOperation(builder, name: \"  \", methodName: \"Read\")", "\"  \"")]
    public async Task Analyze_ShouldReportConstantBlankNames(string path, string call, string argument)
    {
        var diagnostics = await AnalyzeAsync(call, path);

        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("PSIGNALR001");
        diagnostic.Descriptor.Category.ShouldBe("PSignalR");
        diagnostic.Descriptor.IsEnabledByDefault.ShouldBeTrue();
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan).ShouldBe(argument);
    }

    [Fact(DisplayName = "A null name inherits metadata and an empty summary clears it")]
    public async Task Analyze_ShouldIgnoreValidOrUnknownValuesAndUnrelatedCalls()
    {
        var diagnostics = await AnalyzeAsync("""
            builder.WithOperation("Read", summary: "");
            builder.WithOperation("Read", name: null, summary: "Summary");
            builder.WithClientOperation("Updated", name: "Update", summary: Empty);
            builder.WithOperation("Read", name: value);
            value.WithOperation("Read", name: "")
            """, "Map.cs");

        diagnostics.ShouldBeEmpty();
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string calls, string path)
    {
        var source = $$"""
            using Microsoft.AspNetCore.Builder;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;

            public static class Mapping
            {
                public const string Empty = " " + "\t";

                public static void Map(HubEndpointConventionBuilder builder, string value)
                {
                    {{calls}};
                }

                public static void WithOperation(this string other, string methodName, string name) { }
            }
            """;
        var token = TestContext.Current.CancellationToken;
        var compilation = CSharpCompilation.Create("Consumer",
            [CSharpSyntaxTree.ParseText(source, path: path, cancellationToken: token)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        compilation.GetDiagnostics(token).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        return await compilation.WithAnalyzers([new HubOperationNameAnalyzer()]).GetAnalyzerDiagnosticsAsync(token);
    }
}
