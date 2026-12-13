using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs;

internal static class HubDiagnostics
{
    private const string UnsupportedTypeId = "PANSIGNALRSG001";
    private const string NotAHubId = "PANSIGNALRSG002";
    private const string UnsupportedMethodId = "PANSIGNALRSG003";
    private const string InvalidOperationNameId = "PANSIGNALRSG004";
    private const string Category = "HubRegistration";

    internal static readonly DiagnosticDescriptor UnsupportedType = new(
        UnsupportedTypeId,
        "Hub registration requires accessible closed types",
        "Hub '{0}' must be a non-generic type accessible from generated code; private, protected and file-local types are not supported",
        Category,
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor NotAHub = new(
        NotAHubId,
        "Hub registration requires a SignalR hub",
        "Type '{0}' implements IHubEndpoint but does not derive from Microsoft.AspNetCore.SignalR.Hub",
        Category,
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor UnsupportedMethod = new(
        UnsupportedMethodId,
        "Documented hub methods must have unique targets and closed payload types",
        "Hub method '{0}' has a duplicate target, generic parameters or unsupported payload types",
        Category,
        DiagnosticSeverity.Error,
        true);

    internal static readonly DiagnosticDescriptor InvalidOperationName = new(
        InvalidOperationNameId,
        "Operation display names must not be empty",
        "Hub method '{0}' declares an empty EndpointName",
        Category,
        DiagnosticSeverity.Error,
        true);
}
