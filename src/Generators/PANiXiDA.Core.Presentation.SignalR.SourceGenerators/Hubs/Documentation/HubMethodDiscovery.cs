using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation;

internal static class HubMethodDiscovery
{
    private const string TypedHub = "Microsoft.AspNetCore.SignalR.Hub<T>";
    private const string DisposeMethod = "Dispose";

    internal static List<(IMethodSymbol Method, bool Client)> Discover(INamedTypeSymbol hub)
    {
        var methods = Methods(hub).Select(method => (Method: method, Client: false)).ToList();
        for (var current = hub.BaseType; current is not null; current = current.BaseType)
        {
            if (current.OriginalDefinition.ToDisplayString() != TypedHub)
            {
                continue;
            }

            if (current.TypeArguments[0] is INamedTypeSymbol { TypeKind: TypeKind.Interface } client)
            {
                methods.AddRange(Methods(client).Select(method => (Method: method, Client: true)));
            }

            break;
        }

        return methods;
    }

    private static IEnumerable<IMethodSymbol> Methods(INamedTypeSymbol type)
    {
        var signatures = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<INamedTypeSymbol> hierarchy;
        if (type.TypeKind == TypeKind.Interface)
        {
            hierarchy = new[] { type }.Concat(type.AllInterfaces);
        }
        else
        {
            var types = new List<INamedTypeSymbol>();
            for (var current = type; current.ToDisplayString() != HubMetadataNames.Hub &&
                current.OriginalDefinition.ToDisplayString() != TypedHub; current = current.BaseType!)
            {
                types.Add(current);
            }

            hierarchy = types;
        }

        foreach (var method in hierarchy.SelectMany(current => current.GetMembers().OfType<IMethodSymbol>())
                     .OrderBy(method => method.Name, StringComparer.Ordinal))
        {
            if (method.MethodKind != MethodKind.Ordinary || method.IsStatic || method.DeclaredAccessibility != Accessibility.Public ||
                type.TypeKind != TypeKind.Interface && IsFrameworkMethod(method))
            {
                continue;
            }

            var parameterTypes = method.Parameters.Select(parameter => HubMethodPayload.TypeName(parameter.Type));
            var signature = method.Name + "(" + string.Join(",", parameterTypes) + ")";
            if (signatures.Add(signature))
            {
                yield return method;
            }
        }
    }

    private static bool IsFrameworkMethod(IMethodSymbol method)
    {
        var definition = method;
        while (definition.OverriddenMethod is { } overridden)
        {
            definition = overridden;
        }

        return definition.ContainingType.SpecialType == SpecialType.System_Object ||
            definition.ContainingType.ToDisplayString() == HubMetadataNames.Hub ||
            method.Name == DisposeMethod && method.Parameters.Length == 0;
    }
}
