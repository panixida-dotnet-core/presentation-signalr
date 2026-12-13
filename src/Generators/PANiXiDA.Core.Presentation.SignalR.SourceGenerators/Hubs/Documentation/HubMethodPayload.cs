using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation;

internal static class HubMethodPayload
{
    private const string CancellationTokenType = "System.Threading.CancellationToken";
    private const string ServiceMetadata = "Microsoft.AspNetCore.Http.Metadata.IFromServiceMetadata";
    private const string KeyedServicesAttribute = "Microsoft.Extensions.DependencyInjection.FromKeyedServicesAttribute";
    private const string NotifyCompletion = "System.Runtime.CompilerServices.INotifyCompletion";
    private const string AsyncEnumerable = "System.Collections.Generic.IAsyncEnumerable<T>";
    private const string ChannelReader = "System.Threading.Channels.ChannelReader<T>";
    private const string GetAwaiterMethod = "GetAwaiter";
    private const string IsCompletedProperty = "IsCompleted";
    private const string GetResultMethod = "GetResult";
    private const string ObjectType = HubSourceSyntax.GlobalPrefix + "System.Object";

    internal static bool IsSupported(IMethodSymbol method, bool client)
    {
        if (method.IsGenericMethod || method.ReturnsByRef || method.ReturnsByRefReadonly || UnsupportedPayload(method.ReturnType) ||
            method.Parameters.Any(parameter => parameter.RefKind != RefKind.None || UnsupportedPayload(parameter.Type)))
        {
            return false;
        }

        Unwrap(method.ReturnType, out var returnStream);
        return !client || !returnStream && !method.Parameters.Any(parameter =>
        {
            StreamItem(parameter.Type, out var stream);
            return stream;
        });
    }

    private static bool UnsupportedPayload(ITypeSymbol type) => type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer ||
        type is INamedTypeSymbol { IsRefLikeType: true };

    internal static bool ShouldSerialize(IParameterSymbol parameter, bool resultStream, bool client)
    {
        if (parameter.Type.ToDisplayString() == CancellationTokenType &&
            (!client && resultStream || client && parameter.Ordinal == ((IMethodSymbol)parameter.ContainingSymbol).Parameters.Length - 1))
        {
            return false;
        }

        return client || !parameter.GetAttributes().Any(IsServiceAttribute);
    }

    private static bool IsServiceAttribute(AttributeData attribute)
    {
        var type = attribute.AttributeConstructor?.ContainingType;
        return type is not null && (type.AllInterfaces.Any(item =>
            item.ToDisplayString() == ServiceMetadata) ||
            type.ToDisplayString() == KeyedServicesAttribute);
    }

    internal static ITypeSymbol? Unwrap(ITypeSymbol type, out bool stream)
    {
        type = AwaitedResult(type) ?? type;
        if (type.SpecialType == SpecialType.System_Void)
        {
            stream = false;
            return null;
        }

        return ReturnStreamItem(type, out stream);
    }

    private static ITypeSymbol? AwaitedResult(ITypeSymbol type)
    {
        var awaiter = FindParameterlessMethod(type, GetAwaiterMethod)?.ReturnType;
        if (awaiter is null || !awaiter.AllInterfaces.Any(item => item.ToDisplayString() == NotifyCompletion) ||
            !Members(awaiter, IsCompletedProperty).OfType<IPropertySymbol>().Any(property => property.Type.SpecialType == SpecialType.System_Boolean))
        {
            return null;
        }

        return FindParameterlessMethod(awaiter, GetResultMethod)?.ReturnType;
    }

    private static IMethodSymbol? FindParameterlessMethod(ITypeSymbol type, string name) =>
        Members(type, name).OfType<IMethodSymbol>().FirstOrDefault(method =>
            method.Parameters.IsEmpty && !method.IsStatic && !method.IsGenericMethod);

    private static IEnumerable<ISymbol> Members(ITypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers(name))
            {
                yield return member;
            }
        }
    }

    private static ITypeSymbol ReturnStreamItem(ITypeSymbol type, out bool stream)
    {
        if (type is INamedTypeSymbol named)
        {
            var enumerable = new[] { named }.Concat(named.AllInterfaces).FirstOrDefault(candidate =>
                candidate.OriginalDefinition.ToDisplayString() == AsyncEnumerable);
            if (enumerable is not null)
            {
                stream = true;
                return enumerable.TypeArguments[0];
            }

            for (var current = named; current is not null; current = current.BaseType)
            {
                if (current.OriginalDefinition.ToDisplayString() == ChannelReader)
                {
                    stream = true;
                    return current.TypeArguments[0];
                }
            }
        }

        stream = false;
        return type;
    }

    internal static ITypeSymbol StreamItem(ITypeSymbol type, out bool stream)
    {
        stream = type is INamedTypeSymbol named && named.IsGenericType &&
            named.OriginalDefinition.ToDisplayString() is AsyncEnumerable or ChannelReader;
        return stream ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
    }

    internal static string TypeName(ITypeSymbol type) => type.TypeKind == TypeKind.Dynamic
        ? ObjectType
        : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
}
