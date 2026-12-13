using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Presentation.SignalR.Shared.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.Hubs;

/// <summary>Reports blank display name overrides rejected by the SignalR mapping extensions.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HubOperationNameAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor BlankNameOverride = new(
        HubDiagnosticIds.BlankNameOverride,
        "Operation display name overrides must not be blank",
        "'{0}' requires a non-blank display name or null to inherit it",
        HubDiagnosticIds.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [BlankNameOverride];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (HubOperationNames.FindBlankOverride(invocation) is { } argument)
        {
            context.ReportDiagnostic(Diagnostic.Create(BlankNameOverride, argument.Value.Syntax.GetLocation(), invocation.TargetMethod.Name));
        }
    }
}
