using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Presentation.SignalR.Shared.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.Architecture;

/// <summary>Checks the streaming layout of SignalR hubs in presentation assemblies.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StreamingLayoutAnalyzer : DiagnosticAnalyzer
{
    private const string PresentationSuffix = ".Presentation";
    private const string SignalRAssembly = "Microsoft.AspNetCore.SignalR.Core";
    private const string HubName = "Microsoft.AspNetCore.SignalR.Hub";
    private const string TypedHubName = HubName + "`1";
    private const string ProjectDirectoryOption = "build_property.ProjectDir";

    internal static readonly DiagnosticDescriptor Rule = new(
        HubDiagnosticIds.StreamingLayout,
        "SignalR types must follow the streaming layout",
        "'{0}' {1}",
        HubDiagnosticIds.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterCompilationStartAction(static start =>
        {
            var compilation = start.Compilation;
            if (!compilation.Assembly.Name.EndsWith(PresentationSuffix, StringComparison.Ordinal))
            {
                return;
            }

            var hub = compilation.GetTypesByMetadataName(HubName).FirstOrDefault(type => type.ContainingAssembly.Name == SignalRAssembly);
            if (hub is null)
            {
                return;
            }

            var typedHub = hub.ContainingAssembly.GetTypeByMetadataName(TypedHubName);
            start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(ProjectDirectoryOption, out var directory);
            var source = new StreamingSource(directory);
            start.RegisterSymbolAction(symbol => Analyze(symbol, hub, typedHub, source), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol hub, INamedTypeSymbol? typedHub, StreamingSource source)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.IsAbstract || type.TypeKind != TypeKind.Class)
        {
            return;
        }

        ITypeSymbol? client = null;
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, hub))
            {
                new StreamingLayout(context, source).CheckHub(type, client);
                return;
            }

            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, typedHub))
            {
                client = current.TypeArguments[0];
            }
        }
    }
}
