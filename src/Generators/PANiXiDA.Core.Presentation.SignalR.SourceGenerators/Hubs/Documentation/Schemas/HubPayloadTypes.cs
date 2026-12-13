using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation.Schemas;

internal static class HubPayloadTypes
{
    private const string JsonString = "string";
    private const string JsonInteger = "integer";
    private const string JsonNumber = "number";
    private const string JsonBoolean = "boolean";
    private const string DateTimeFormat = "date-time";
    private const string ByteFormat = "byte";

    private static readonly HashSet<string> Dictionaries = new(StringComparer.Ordinal)
    {
        "System.Collections.Generic.Dictionary<TKey, TValue>",
        "System.Collections.Generic.IDictionary<TKey, TValue>",
        "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>"
    };

    private static readonly HashSet<string> Collections = new(StringComparer.Ordinal)
    {
        "System.Collections.Generic.List<T>",
        "System.Collections.Generic.IList<T>",
        "System.Collections.Generic.IReadOnlyList<T>",
        "System.Collections.Generic.ICollection<T>",
        "System.Collections.Generic.IReadOnlyCollection<T>",
        "System.Collections.Generic.IEnumerable<T>",
        "System.Collections.Generic.HashSet<T>",
        "System.Collections.Generic.ISet<T>",
        "System.Collections.Generic.IReadOnlySet<T>"
    };

    private static readonly Dictionary<SpecialType, string> ScalarTypes = new()
    {
        [SpecialType.System_Boolean] = JsonBoolean,
        [SpecialType.System_String] = JsonString,
        [SpecialType.System_Char] = JsonString,
        [SpecialType.System_Byte] = JsonInteger,
        [SpecialType.System_SByte] = JsonInteger,
        [SpecialType.System_Int16] = JsonInteger,
        [SpecialType.System_UInt16] = JsonInteger,
        [SpecialType.System_Int32] = JsonInteger,
        [SpecialType.System_UInt32] = JsonInteger,
        [SpecialType.System_Int64] = JsonInteger,
        [SpecialType.System_UInt64] = JsonInteger,
        [SpecialType.System_Single] = JsonNumber,
        [SpecialType.System_Double] = JsonNumber,
        [SpecialType.System_Decimal] = JsonNumber
    };

    private static readonly Dictionary<string, string> StringFormats = new(StringComparer.Ordinal)
    {
        ["System.Guid"] = "uuid",
        ["System.DateTime"] = DateTimeFormat,
        ["System.DateTimeOffset"] = DateTimeFormat,
        ["System.DateOnly"] = "date",
        ["System.TimeOnly"] = "time",
        ["System.Uri"] = "uri"
    };

    internal static bool IsDictionary(string definition) => Dictionaries.Contains(definition);

    internal static bool IsCollection(string definition) => Collections.Contains(definition);

    internal static (string Type, string? Format)? Scalar(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
        {
            return (JsonInteger, null);
        }

        if (type is IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte })
        {
            return (JsonString, ByteFormat);
        }

        if (ScalarTypes.TryGetValue(type.SpecialType, out var scalar))
        {
            return (scalar, null);
        }

        return StringFormats.TryGetValue(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(), out var format)
            ? (JsonString, format)
            : null;
    }
}
