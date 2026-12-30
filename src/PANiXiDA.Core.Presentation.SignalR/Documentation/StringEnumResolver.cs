using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PANiXiDA.Core.Presentation.SignalR.Documentation;

internal sealed class StringEnumResolver<TEnum>(JsonStringEnumConverter<TEnum> converter) : IJsonTypeInfoResolver
    where TEnum : struct, Enum
{
    public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        if (type == typeof(TEnum?))
        {
            return JsonMetadataServices.CreateValueInfo<TEnum?>(options, JsonMetadataServices.GetNullableConverter<TEnum>(options));
        }

        return type == typeof(TEnum)
            ? JsonMetadataServices.CreateValueInfo<TEnum>(options, converter.CreateConverter(type, options))
            : null;
    }
}
