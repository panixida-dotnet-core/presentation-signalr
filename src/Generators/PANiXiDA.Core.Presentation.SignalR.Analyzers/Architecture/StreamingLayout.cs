using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.Architecture;

internal sealed class StreamingLayout(SymbolAnalysisContext context, StreamingSource source)
{
    private const string Features = "Features";
    private const string Streaming = "Streaming";
    private static readonly string Requests = "Requests" + StreamingSource.Separator;
    private static readonly string Notifications = "Notifications" + StreamingSource.Separator;
    private const int StreamDepth = 4;
    private const string HubLayout = "must reside in Features/<Feature>/Streaming/<Stream> under the assembly namespace.";
    private const string ClientContract = "must use a client interface from the same assembly.";
    private const string OperationLayout = "must reside in Requests/<Operation> or Notifications/<Event> within its stream.";
    private static readonly SymbolDisplayFormat NamespaceFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    internal void CheckHub(INamedTypeSymbol hub, ITypeSymbol? client)
    {
        var prefix = hub.ContainingAssembly.Name + ".";
        var stream = hub.ContainingNamespace;
        var name = stream.ToDisplayString(NamespaceFormat);
        var segments = name.StartsWith(prefix, StringComparison.Ordinal) ? name.Substring(prefix.Length).Split('.') : [];
        if (segments.Length != StreamDepth || segments[0] != Features || segments[2] != Streaming)
        {
            Report(hub, HubLayout);
            return;
        }

        var folder = string.Join(StreamingSource.Separator.ToString(), segments);
        source.Check(context, hub, folder);
        if (client is not null)
        {
            CheckClient(hub, client, name, folder);
        }

        CheckOperations(stream, hub, client, folder, string.Empty);
    }

    private void CheckClient(INamedTypeSymbol hub, ITypeSymbol client, string name, string folder)
    {
        if (client is not INamedTypeSymbol { TypeKind: TypeKind.Interface } contract
            || !SymbolEqualityComparer.Default.Equals(client.ContainingAssembly, hub.ContainingAssembly))
        {
            Report(hub, ClientContract);
            return;
        }

        if (!SymbolEqualityComparer.Default.Equals(contract.ContainingNamespace, hub.ContainingNamespace))
        {
            Report(contract, $"must reside in namespace '{name}' alongside '{hub.Name}'.");
        }

        source.Check(context, contract, folder);
    }

    private void CheckOperations(INamespaceSymbol current, INamedTypeSymbol hub, ITypeSymbol? client, string folder, string relative)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        foreach (var type in current.GetTypeMembers())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (SymbolEqualityComparer.Default.Equals(type, hub) || SymbolEqualityComparer.Default.Equals(type, client?.OriginalDefinition))
            {
                continue;
            }

            if (relative.StartsWith(Requests, StringComparison.Ordinal) || relative.StartsWith(Notifications, StringComparison.Ordinal))
            {
                source.Check(context, type, folder + StreamingSource.Separator + relative);
            }
            else
            {
                Report(type, OperationLayout);
            }
        }

        foreach (var child in current.GetNamespaceMembers())
        {
            var path = relative.Length == 0 ? child.Name : relative + StreamingSource.Separator + child.Name;
            CheckOperations(child, hub, client, folder, path);
        }
    }

    private void Report(INamedTypeSymbol type, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(StreamingLayoutAnalyzer.Rule, type.Locations[0], type, message));
}
