using System.Collections.Immutable;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs;

/// <summary>Generates direct hub mapping calls for each consuming assembly.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class HubRegistrationGenerator : IIncrementalGenerator
{
    private const string ContractName = "PANiXiDA.Core.Presentation.SignalR.Hubs.IHubEndpoint";
    private const string RegistryName = "PANiXiDA.Core.Presentation.SignalR.Hubs.HubRegistry";
    private const string BuilderName = "PANiXiDA.Core.Presentation.SignalR.Hubs.HubMapBuilder";
    private const string SourceHint = "HubRegistrations.g.cs";
    private const string LegacyGeneratedCodeTool = "PANiXiDA.Core.Presentation.SignalR.Generators";
    private const string GeneratedCodeVersion = "1.0";

    /// <summary>Registers semantic discovery of concrete hub mapping contracts.</summary>
    /// <param name="context">The incremental generator initialization context.</param>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var types = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is TypeDeclarationSyntax { BaseList: not null },
            static (syntax, token) => (INamedTypeSymbol)syntax.SemanticModel.GetDeclaredSymbol(syntax.Node, token)!)
            .Where(static type => !type.IsAbstract)
            .Collect();

        context.RegisterSourceOutput(types.Combine(context.CompilationProvider),
            static (output, input) => Generate(output, input.Left, input.Right));
    }

    private static void Generate(
        SourceProductionContext context,
        ImmutableArray<INamedTypeSymbol> candidates,
        Compilation compilation)
    {
        var contract = compilation.GetTypeByMetadataName(ContractName);
        if (contract is null)
        {
            return;
        }

        var hubs = new List<INamedTypeSymbol>();
        var documentedHubs = new List<INamedTypeSymbol>();
        foreach (var type in candidates.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).OrderBy(GetRuntimeName, StringComparer.Ordinal))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            var mapped = type.AllInterfaces.Any(item => SymbolEqualityComparer.Default.Equals(item, contract));
            var isHub = IsHub(type);
            var documented = isHub && HubDocumentationEmitter.HasContract(type);
            if (!mapped && !documented)
            {
                continue;
            }

            if (!isHub)
            {
                context.ReportDiagnostic(Diagnostic.Create(HubDiagnostics.NotAHub, type.Locations[0], type.ToDisplayString()));
                continue;
            }

            if (!IsSupportedType(type, compilation))
            {
                context.ReportDiagnostic(Diagnostic.Create(HubDiagnostics.UnsupportedType, type.Locations[0], type.ToDisplayString()));
                continue;
            }

            if (mapped)
            {
                hubs.Add(type);
            }

            if (documented)
            {
                documentedHubs.Add(type);
            }
        }

        context.AddSource(SourceHint, SourceText.From(BuildSource(hubs, documentedHubs, context), Encoding.UTF8));
    }

    private static bool IsHub(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == HubMetadataNames.Hub)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSupportedType(INamedTypeSymbol type, Compilation compilation)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.Arity > 0 || current.IsFileLocal)
            {
                return false;
            }
        }

        return compilation.IsSymbolAccessibleWithin(type, compilation.Assembly);
    }

    private static string GetRuntimeName(INamedTypeSymbol type)
    {
        if (type.ContainingType is not null)
        {
            return GetRuntimeName(type.ContainingType) + "+" + type.MetadataName;
        }

        return type.ContainingNamespace.IsGlobalNamespace
            ? type.MetadataName
            : type.ContainingNamespace.ToDisplayString() + "." + type.MetadataName;
    }

    private static string BuildSource(List<INamedTypeSymbol> hubs, List<INamedTypeSymbol> documentedHubs, SourceProductionContext context)
    {
        var mappings = new StringBuilder();
        foreach (var hub in hubs)
        {
            mappings.Append("        global::").Append(RegistryName).Append(".MapHub<")
                .Append(hub.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
                .AppendLine(">(hubs);");
        }

        return $$"""
            // <auto-generated />
            #nullable enable
            #pragma warning disable CA2255

            [global::System.CodeDom.Compiler.GeneratedCode("{{LegacyGeneratedCodeTool}}", "{{GeneratedCodeVersion}}")]
            file static class GeneratedHubRegistrations
            {
                [global::System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Initialize()
                {
                    global::{{RegistryName}}.RegisterAssembly(
                        typeof(GeneratedHubRegistrations).Assembly,
                        MapHubs);
            {{HubDocumentationEmitter.Build(documentedHubs, context)}}
                }

                private static void MapHubs(global::{{BuilderName}} hubs)
                {
            {{mappings}}
                }
            }
            """;
    }
}
