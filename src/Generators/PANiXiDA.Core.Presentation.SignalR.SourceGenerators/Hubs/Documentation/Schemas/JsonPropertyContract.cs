using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation.Schemas;

internal static class JsonPropertyContract
{
    private const string JsonSerialization = "System.Text.Json.Serialization.";
    private const string CodeAnalysis = "System.Diagnostics.CodeAnalysis.";
    private const string AllowNull = CodeAnalysis + "AllowNullAttribute";
    private const string DisallowNull = CodeAnalysis + "DisallowNullAttribute";
    private const string JsonConverterAttribute = JsonSerialization + "JsonConverterAttribute";
    private const string JsonStringEnumConverter = JsonSerialization + "JsonStringEnumConverter";
    private const string JsonConstructorAttribute = JsonSerialization + "JsonConstructorAttribute";
    private const string JsonRequiredAttribute = JsonSerialization + "JsonRequiredAttribute";
    private const string JsonIncludeAttribute = JsonSerialization + "JsonIncludeAttribute";
    private const string JsonIgnoreAttribute = JsonSerialization + "JsonIgnoreAttribute";
    private const string JsonPropertyNameAttribute = JsonSerialization + "JsonPropertyNameAttribute";
    private const string SetsRequiredMembersAttribute = CodeAnalysis + "SetsRequiredMembersAttribute";

    private const string ConvertNamePrefix = HubSourceSyntax.NamingPolicyParameter + "?.ConvertName(";
    private const string OriginalNameFallback = ") ?? ";

    private const int JsonIgnoreNever = 0;
    private const int JsonIgnoreAlways = 1;
    private const int JsonIgnoreWhenWritingDefault = 2;
    private const int JsonIgnoreWhenWritingNull = 3;
    private const int JsonIgnoreWhenWriting = 4;
    private const int JsonIgnoreWhenReading = 5;

    private static readonly HashSet<string> CustomContractAttributes = new(StringComparer.Ordinal)
    {
        JsonConverterAttribute,
        JsonSerialization + "JsonPolymorphicAttribute",
        JsonSerialization + "JsonDerivedTypeAttribute",
        JsonSerialization + "JsonExtensionDataAttribute",
        JsonSerialization + "JsonNumberHandlingAttribute",
        JsonSerialization + "JsonUnmappedMemberHandlingAttribute",
        JsonSerialization + "JsonObjectCreationHandlingAttribute",
        AllowNull,
        DisallowNull,
        CodeAnalysis + "MaybeNullAttribute",
        CodeAnalysis + "NotNullAttribute"
    };

    internal static bool SetsRequiredMembers(IMethodSymbol? constructor) =>
        constructor is not null && HasAttribute(constructor, SetsRequiredMembersAttribute);

    internal static IParameterSymbol? FindConstructorParameter(IMethodSymbol? constructor, IPropertySymbol property) =>
        constructor?.Parameters.FirstOrDefault(parameter => StringComparer.OrdinalIgnoreCase.Equals(parameter.Name, property.Name) &&
            SymbolEqualityComparer.Default.Equals(parameter.Type, property.Type));

    internal static bool IncludesProperty(bool isOutput, IPropertySymbol property, IParameterSymbol? parameter, int ignoreCondition) =>
        isOutput
            ? property.GetMethod?.DeclaredAccessibility == Accessibility.Public && ignoreCondition != JsonIgnoreWhenWriting
            : parameter is not null || (property.SetMethod?.DeclaredAccessibility == Accessibility.Public &&
                ignoreCondition != JsonIgnoreWhenReading);

    internal static NullableAnnotation GetParameterNullability(IParameterSymbol parameter)
    {
        if (HasAttribute(parameter, DisallowNull))
        {
            return NullableAnnotation.NotAnnotated;
        }

        if (HasAttribute(parameter, AllowNull) ||
            parameter.OriginalDefinition.Type.TypeKind == TypeKind.TypeParameter)
        {
            return NullableAnnotation.Annotated;
        }

        return parameter.NullableAnnotation;
    }

    internal static bool IsRequired(
        bool isOutput,
        IPropertySymbol property,
        IParameterSymbol? parameter,
        int ignoreCondition,
        bool setsRequiredMembers)
    {
        if (isOutput && ignoreCondition is JsonIgnoreWhenWritingDefault or JsonIgnoreWhenWritingNull)
        {
            return false;
        }

        return (property.IsRequired && !setsRequiredMembers) ||
            HasAttribute(property, JsonRequiredAttribute) ||
            parameter is { IsOptional: false };
    }

    internal static List<IPropertySymbol>? GetProperties(INamedTypeSymbol type)
    {
        var properties = new List<IPropertySymbol>();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var current = type; current is not null; current = current.BaseType)
        {
            var members = current.GetMembers();
            if (HasCustomContract(current) || members.Any(member => HasAttribute(member, JsonIncludeAttribute)) ||
                !AddProperties(members.OfType<IPropertySymbol>().Where(IsPublicInstanceProperty), properties, seen))
            {
                return null;
            }
        }

        return properties;
    }

    private static bool AddProperties(IEnumerable<IPropertySymbol> members, List<IPropertySymbol> properties,
        Dictionary<string, string> seen)
    {
        foreach (var property in members)
        {
            var name = PropertyName(property);
            if (seen.TryGetValue(property.Name, out var derivedName))
            {
                if (name != derivedName)
                {
                    return false;
                }

                continue;
            }

            seen.Add(property.Name, name);
            if (GetIgnoreCondition(property) == JsonIgnoreAlways)
            {
                continue;
            }

            if (HasCustomContract(property))
            {
                return false;
            }

            properties.Add(property);
        }

        return true;
    }

    private static bool IsPublicInstanceProperty(IPropertySymbol property) =>
        !property.IsStatic && !property.IsIndexer && (property.GetMethod?.DeclaredAccessibility == Accessibility.Public ||
            property.SetMethod?.DeclaredAccessibility == Accessibility.Public);

    internal static IMethodSymbol? GetJsonConstructor(INamedTypeSymbol type)
    {
        var constructor = type.InstanceConstructors.FirstOrDefault(candidate =>
            HasAttribute(candidate, JsonConstructorAttribute));
        if (constructor is null && !type.IsValueType)
        {
            var publicConstructors = type.InstanceConstructors.Where(candidate =>
                candidate.DeclaredAccessibility == Accessibility.Public).ToArray();
            constructor = publicConstructors.Length == 1
                ? publicConstructors[0]
                : publicConstructors.FirstOrDefault(candidate => candidate.Parameters.IsEmpty);
        }

        return constructor;
    }

    internal static string? GetStringEnumConverter(ITypeSymbol type)
    {
        if (GetAttribute(type, JsonConverterAttribute)?.ConstructorArguments.FirstOrDefault().Value is not INamedTypeSymbol converter)
        {
            return null;
        }

        if (converter.ToDisplayString() == JsonStringEnumConverter)
        {
            return HubSourceSyntax.GlobalPrefix + JsonStringEnumConverter + "<" + HubMethodPayload.TypeName(type) + ">";
        }

        if (converter.DeclaredAccessibility != Accessibility.Public || converter.ContainingType is not null ||
            converter.IsAbstract || !converter.InstanceConstructors.Any(constructor =>
                constructor.DeclaredAccessibility == Accessibility.Public && constructor.Parameters.Length == 0))
        {
            return null;
        }

        for (var current = converter; current is not null; current = current.BaseType)
        {
            if (current.GetMembers().Any(member => member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
            {
                return null;
            }

            if (current.OriginalDefinition.ToDisplayString() == JsonStringEnumConverter + "<TEnum>" &&
                SymbolEqualityComparer.Default.Equals(current.TypeArguments[0], type))
            {
                return HubMethodPayload.TypeName(converter);
            }
        }

        return null;
    }

    internal static bool HasCustomContract(ISymbol symbol)
    {
        foreach (var attributeType in symbol.GetAttributes().Select(attribute => attribute.AttributeClass))
        {
            for (var type = attributeType; type is not null; type = type.BaseType)
            {
                if (CustomContractAttributes.Contains(type.ToDisplayString()))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static int GetIgnoreCondition(IPropertySymbol property)
    {
        var attribute = GetAttribute(property, JsonIgnoreAttribute);
        return attribute is null
            ? JsonIgnoreNever
            : (int?)attribute.NamedArguments.FirstOrDefault().Value.Value ?? JsonIgnoreAlways;
    }

    internal static string PropertyName(IPropertySymbol property)
    {
        if (GetAttribute(property, JsonPropertyNameAttribute)?.ConstructorArguments[0].Value is string name)
        {
            return Literal(name);
        }

        var originalName = Literal(property.Name);
        return ConvertNamePrefix + originalName + OriginalNameFallback + originalName;
    }

    private static bool HasAttribute(ISymbol symbol, string name) => GetAttribute(symbol, name) is not null;

    private static AttributeData? GetAttribute(ISymbol symbol, string name) => symbol.GetAttributes()
        .FirstOrDefault(attribute => attribute.AttributeConstructor?.ContainingType.ToDisplayString() == name);

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, true);
}
