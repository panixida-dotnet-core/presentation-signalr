using Microsoft.CodeAnalysis;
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

        return ArgumentsFor(invocation, NameParameter).FirstOrDefault(argument =>
            argument.Value.ConstantValue is { HasValue: true, Value: string name } && string.IsNullOrWhiteSpace(name));
    }

    internal static IEnumerable<IArgumentOperation> ArgumentsFor(IInvocationOperation invocation, string parameterName)
    {
        var parameter = invocation.TargetMethod.Parameters.FirstOrDefault(item => item.Name == parameterName);
        return invocation.Arguments.Where(argument => SymbolEqualityComparer.Default.Equals(argument.Parameter, parameter));
    }
}
