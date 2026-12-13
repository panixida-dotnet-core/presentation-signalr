using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Presentation.SignalR.Shared.Hubs;

internal static class HubOperationNames
{
    internal const string EndpointNameAttribute = "Microsoft.AspNetCore.Routing.EndpointNameAttribute";
    private const string RuntimeAssembly = "PANiXiDA.Core.Presentation.SignalR";
    private const string ExtensionsType = RuntimeAssembly + ".Hubs.HubEndpointConventionBuilderExtensions";
    private const string WithOperation = "WithOperation";
    private const string WithClientOperation = "WithClientOperation";
    private const string NameParameter = "name";

    internal static IArgumentOperation? FindBlankOverride(IInvocationOperation invocation)
    {
        var method = invocation.TargetMethod;
        if (method.Name is not (WithOperation or WithClientOperation) || !method.IsExtensionMethod ||
            method.ContainingAssembly.Name != RuntimeAssembly || method.ContainingType.ToDisplayString() != ExtensionsType)
        {
            return null;
        }

        return invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == NameParameter &&
            argument.Value.ConstantValue is { HasValue: true, Value: string name } && string.IsNullOrWhiteSpace(name));
    }
}
