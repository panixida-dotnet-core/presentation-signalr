using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Presentation.SignalR.Shared.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs;

internal static class HubDiagnostics
{
    internal static readonly DiagnosticDescriptor UnsupportedType = new(
        HubDiagnosticIds.UnsupportedType,
        "Hub registration requires accessible closed types",
        "Hub '{0}' must be a non-generic type accessible from generated code; private, protected and file-local types are not supported",
        HubDiagnosticIds.Category,
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor NotAHub = new(
        HubDiagnosticIds.NotAHub,
        "Hub registration requires a SignalR hub",
        "Type '{0}' implements IHubEndpoint but does not derive from Microsoft.AspNetCore.SignalR.Hub",
        HubDiagnosticIds.Category,
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor UnsupportedMethod = new(
        HubDiagnosticIds.UnsupportedMethod,
        "Documented hub methods must have unique targets and closed payload types",
        "Hub method '{0}' has a duplicate target, generic parameters or unsupported payload types",
        HubDiagnosticIds.Category,
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor InvalidOperationName = new(
        HubDiagnosticIds.InvalidOperationName,
        "Operation display names must not be empty",
        "Hub method '{0}' declares an empty EndpointName",
        HubDiagnosticIds.Category,
        DiagnosticSeverity.Error,
        true);
}
