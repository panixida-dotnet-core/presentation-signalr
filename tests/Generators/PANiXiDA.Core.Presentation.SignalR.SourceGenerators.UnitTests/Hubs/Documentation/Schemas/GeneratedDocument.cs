using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using PANiXiDA.Core.ApiDocumentation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation.Schemas;

internal static class GeneratedDocument
{
    internal static JsonNode GenerateResultSchema(WebApplication app, string module) =>
        GetResultSchema(GenerateDocument(app, module));

    internal static JsonObject GenerateDocument(WebApplication app, string module)
    {
        var source = app.Services.GetServices<IApiDocumentSource>().OfType<IAsyncApiDocumentSource>().Single();
        return source.Generate(module + "-signalr-v1", TestContext.Current.CancellationToken);
    }

    internal static JsonNode GetResultSchema(JsonObject document)
    {
        var reply = document["components"]!["messages"]!.AsObject().Single(message =>
            message.Value!["name"]!.GetValue<string>().EndsWith(".result", StringComparison.Ordinal)).Value!;
        return reply["payload"]!["schema"]!["oneOf"]![0]!["properties"]!["result"]!;
    }
}
