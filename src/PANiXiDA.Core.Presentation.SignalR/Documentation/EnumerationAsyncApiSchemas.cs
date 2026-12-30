using System.Text.Json.Nodes;

using PANiXiDA.Core.ApiDocumentation.Enumerations;

namespace PANiXiDA.Core.Presentation.SignalR.Documentation;

internal static class EnumerationAsyncApiSchemas
{
    internal static void AddTo(JsonObject document, ApiEnumerationCatalog catalog, IEnumerable<string> assemblyNames)
    {
        var schemas = new JsonObject();
        var enumerations = assemblyNames.Distinct(StringComparer.Ordinal).SelectMany(catalog.GetEnumerations);
        foreach (var enumeration in enumerations)
        {
            if (enumeration.Values.Count == 0)
            {
                continue;
            }

            var schema = new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray([.. enumeration.Values.Select(value => JsonValue.Create(value.Name))]),
                ["x-ms-enum"] = new JsonObject
                {
                    ["name"] = enumeration.Name,
                    ["values"] = new JsonArray([.. enumeration.Values.Select(CreateValue)])
                }
            };
            if (!schemas.TryAdd(enumeration.Name, schema))
            {
                throw new InvalidOperationException($"AsyncAPI schema '{enumeration.Name}' is already defined.");
            }
        }

        if (schemas.Count > 0)
        {
            document["components"]!["schemas"] = schemas;
        }
    }

    private static JsonObject CreateValue(ApiEnumerationValue value)
    {
        var item = new JsonObject
        {
            ["value"] = value.Name,
            ["name"] = value.Name,
            ["x-id"] = value.Id
        };
        if (value.DisplayName is not null)
        {
            item["description"] = value.DisplayName;
        }

        return item;
    }
}
