using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation.Schemas;

internal sealed class HubPayloadSchemaEmitter(bool isOutput)
{
    private const string TypeKeyword = "type";
    private const string FormatKeyword = "format";
    private const string ItemsKeyword = "items";
    private const string AdditionalPropertiesKeyword = "additionalProperties";
    private const string PropertiesKeyword = "properties";
    private const string RequiredKeyword = "required";
    private const string ObjectType = "object";
    private const string ArrayType = "array";
    private const string NullType = "null";
    private const string SystemNamespace = "System";

    private const string JsonNodesNamespace = HubSourceSyntax.GlobalPrefix + "System.Text.Json.Nodes.";
    private const string ObjectInitializer = "new " + JsonNodesNamespace + "JsonObject { ";
    private const string ObjectEnd = " }";
    private const string ArrayCreation = "new " + JsonNodesNamespace + "JsonArray(";
    private const string SchemaCreation = "new " + HubMetadataNames.Documentation + "HubPayloadSchema(static "
        + HubSourceSyntax.NamingPolicyParameter + " => ";
    private const int MaxObjectDepth = 64;

    private readonly HashSet<ITypeSymbol> _types = new(SymbolEqualityComparer.Default);
    private readonly HashSet<INamedTypeSymbol> _objects = new(SymbolEqualityComparer.Default);

    internal static string? Emit(ITypeSymbol type, bool isOutput)
    {
        var emitter = new HubPayloadSchemaEmitter(isOutput);
        var schema = emitter.Build(type);
        if (schema is null)
        {
            return null;
        }

        var types = emitter._types.Select(type => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => HubSourceSyntax.TypeOfPrefix + name + ')');

        return SchemaCreation + schema + HubSourceSyntax.ArgumentSeparator + string.Join(HubSourceSyntax.ArgumentSeparator, types) + ')';
    }

    private string? Build(ITypeSymbol type, bool enforceReferenceNullability = false)
    {
        _types.Add(type);
        var nullable = type.IsReferenceType && (!enforceReferenceNullability || type.NullableAnnotation != NullableAnnotation.NotAnnotated);
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } optional)
        {
            type = optional.TypeArguments[0];
            _types.Add(type);
            nullable = true;
        }

        if (type.TypeKind == TypeKind.Enum && JsonPropertyContract.GetStringEnumConverter(type) is { } converter)
        {
            return HubMetadataNames.Documentation + "HubPayloadSchema.StringEnum(new " + converter +
                "(), nullable: " + (nullable ? "true" : "false") + ")";
        }

        if (JsonPropertyContract.HasCustomContract(type))
        {
            return null;
        }

        if (HubPayloadTypes.Scalar(type) is { } scalar)
        {
            return scalar.Format is null
                ? Object((TypeKeyword, TypeValue(scalar.Type, nullable)))
                : Object((TypeKeyword, TypeValue(scalar.Type, nullable)), (FormatKeyword, Literal(scalar.Format)));
        }

        return type switch
        {
            IArrayTypeSymbol { Rank: 1, IsSZArray: true } array => Array(array.ElementType, nullable),
            INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface } named => BuildNamed(named, nullable),
            _ => null
        };
    }

    private string? BuildNamed(INamedTypeSymbol type, bool nullable)
    {
        var definition = type.OriginalDefinition.ToDisplayString();
        if (HubPayloadTypes.IsDictionary(definition))
        {
            return Dictionary(type, nullable);
        }

        if (HubPayloadTypes.IsCollection(definition))
        {
            return Array(type.TypeArguments[0], nullable);
        }

        var typeNamespace = type.ContainingNamespace.ToDisplayString();
        if (type.IsAbstract || type.TypeKind == TypeKind.Interface ||
            typeNamespace == SystemNamespace || typeNamespace.StartsWith(SystemNamespace + ".", StringComparison.Ordinal) ||
            type.AllInterfaces.Any(item => item.SpecialType == SpecialType.System_Collections_IEnumerable) ||
            _objects.Count >= MaxObjectDepth || !_objects.Add(type))
        {
            return null;
        }

        var result = BuildObject(type, nullable);
        _objects.Remove(type);
        return result;
    }

    private string? Array(ITypeSymbol itemType, bool nullable)
    {
        return Build(itemType) is { } item
            ? Object((TypeKeyword, TypeValue(ArrayType, nullable)), (ItemsKeyword, item))
            : null;
    }

    private string? Dictionary(INamedTypeSymbol type, bool nullable)
    {
        var key = type.TypeArguments[0];
        if (key.SpecialType != SpecialType.System_String || Build(type.TypeArguments[1]) is not { } value)
        {
            return null;
        }

        _types.Add(key);
        return Object((TypeKeyword, TypeValue(ObjectType, nullable)), (AdditionalPropertiesKeyword, value));
    }

    private string? BuildObject(INamedTypeSymbol type, bool nullable)
    {
        var members = JsonPropertyContract.GetProperties(type);
        if (members is null)
        {
            return null;
        }

        var properties = new List<string>();
        var required = new List<string>();
        var constructor = JsonPropertyContract.GetJsonConstructor(type);
        var setsRequiredMembers = JsonPropertyContract.SetsRequiredMembers(constructor);
        foreach (var property in members)
        {
            var parameter = JsonPropertyContract.FindConstructorParameter(constructor, property);
            var ignoreCondition = JsonPropertyContract.GetIgnoreCondition(property);
            if (!JsonPropertyContract.IncludesProperty(isOutput, property, parameter, ignoreCondition))
            {
                continue;
            }

            if (BuildProperty(property, parameter) is not { } schema)
            {
                return null;
            }

            var name = JsonPropertyContract.PropertyName(property);
            properties.Add($"{{ {name}{HubSourceSyntax.ArgumentSeparator}{schema} }}");
            if (JsonPropertyContract.IsRequired(isOutput, property, parameter, ignoreCondition, setsRequiredMembers))
            {
                required.Add(name);
            }
        }

        var propertiesExpression = InitializeObject(properties);
        return required.Count == 0
            ? Object((TypeKeyword, TypeValue(ObjectType, nullable)), (PropertiesKeyword, propertiesExpression))
            : Object((TypeKeyword, TypeValue(ObjectType, nullable)), (PropertiesKeyword, propertiesExpression),
                (RequiredKeyword, ArrayCreation + string.Join(HubSourceSyntax.ArgumentSeparator, required) + ')'));
    }

    private string? BuildProperty(IPropertySymbol property, IParameterSymbol? parameter)
    {
        if (!isOutput && parameter is not null)
        {
            var nullability = JsonPropertyContract.GetParameterNullability(parameter);
            return Build(parameter.Type.WithNullableAnnotation(nullability), enforceReferenceNullability: true);
        }

        return Build(property.Type, enforceReferenceNullability: property.OriginalDefinition.Type.TypeKind != TypeKind.TypeParameter);
    }

    private static string TypeValue(string type, bool nullable) => nullable
        ? ArrayCreation + Literal(type) + HubSourceSyntax.ArgumentSeparator + Literal(NullType) + ')'
        : Literal(type);

    private static string Object(params (string Name, string Value)[] properties) =>
        InitializeObject(properties.Select(property => $"[{Literal(property.Name)}] = {property.Value}"));

    private static string InitializeObject(IEnumerable<string> entries) =>
        ObjectInitializer + string.Join(HubSourceSyntax.ArgumentSeparator, entries) + ObjectEnd;

    private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, true);
}
