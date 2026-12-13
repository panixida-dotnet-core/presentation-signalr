using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Presentation.SignalR.Hubs;
using PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs;

internal static class GeneratorTestCompilation
{
    private static readonly string[] ReferencePaths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator);

    internal const string BaseSource = """
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.SignalR;
        using PANiXiDA.Core.Presentation.SignalR.Hubs;
        public abstract class Base : Hub, IHubEndpoint
        {
            public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) =>
                throw new System.NotSupportedException();
        }
        """;

    internal static string DocumentedSource(string methods, string baseType = "Microsoft.AspNetCore.SignalR.Hub") => $$"""
        public class Documented : {{baseType}}, PANiXiDA.Core.Presentation.SignalR.Hubs.IDocumentedHubEndpoint
        {
            {{ContractMembers("Documented")}}
            {{methods}}
        }
        """;

    internal static string ContractMembers(string typeName, string module = "module", int major = 1) => $$"""
        public static string Name => "{{module}}";
        public static string Summary => "{{module}}";
        public static Asp.Versioning.ApiVersion ApiVersion => new({{major}}, 0);
        public static Microsoft.AspNetCore.Builder.HubEndpointConventionBuilder Map(PANiXiDA.Core.Presentation.SignalR.Hubs.HubMapBuilder hubs) => hubs.MapHub<{{typeName}}>("/generated");
        """;

    internal static (GeneratorDriverRunResult Result, Compilation Compilation) Compile(
        string source,
        string? expectedDiagnostic = null,
        bool includeRuntime = true, bool allowCompilationErrors = false)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var references = ReferencePaths
            .Where(path => includeRuntime || path != typeof(IHubEndpoint).Assembly.Location)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GeneratedHubs_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source, parseOptions, cancellationToken: TestContext.Current.CancellationToken)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));
        var driver = CSharpGeneratorDriver.Create([new HubRegistrationGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics, TestContext.Current.CancellationToken);
        diagnostics.Select(diagnostic => diagnostic.Id).ShouldBe(expectedDiagnostic is null ? [] : [expectedDiagnostic]);
        foreach (var diagnostic in diagnostics)
        {
            diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
            diagnostic.Descriptor.Category.ShouldBe("HubRegistration");
            diagnostic.Descriptor.IsEnabledByDefault.ShouldBeTrue();
        }

        if (!allowCompilationErrors)
        {
            updated.GetDiagnostics(TestContext.Current.CancellationToken)
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        }

        return (driver.GetRunResult(), updated);
    }
}
