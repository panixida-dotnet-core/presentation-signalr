using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using PANiXiDA.Core.ApiDocumentation;
using PANiXiDA.Core.ApiDocumentation.DependencyInjection;
using PANiXiDA.Core.ApiDocumentation.Enumerations;
using PANiXiDA.Core.Presentation.SignalR.DependencyInjection;
using PANiXiDA.Core.Presentation.SignalR.Documentation;

namespace PANiXiDA.Core.Presentation.SignalR.UnitTests.Documentation;

public sealed class EnumerationAsyncApiSchemasTests
{
    [Fact(DisplayName = "AsyncAPI documents include the mapped hub assembly's enumerations once and preserve messages")]
    public async Task GeneratesModuleEnumerations()
    {
        var host = typeof(SignalRDocumentSource).Assembly;
        ApiEnumerationCatalog.RegisterAssembly(host, typeof(DocumentationV2Hub).Assembly.GetName().Name!, static () =>
        [
            new("FileType", [new(7, "Personal", "Личный"), new(2, "Avatar")]),
            new("Empty", [])
        ]);
        ApiEnumerationCatalog.RegisterAssembly(host, "Unrelated.Domain", static () => [new("Unrelated", [new(1, "Item")])]);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddApiEnumerationCatalog(host);
        builder.Services.AddSignalR(builder.Configuration);
        await using var app = builder.Build();
        app.UseSignalR(hubs =>
        {
            hubs.MapHub<DocumentationV2Hub>("/first");
            hubs.MapHub<DocumentationV2Hub>("/second");
        });
        var source = app.Services.GetServices<IApiDocumentSource>().OfType<IAsyncApiDocumentSource>().Single();

        var document = source.Generate("matchmaking-signalr-v2", TestContext.Current.CancellationToken);

        var components = document["components"]!;
        components["messages"]!.AsObject().Count.ShouldBe(4);
        var schema = components["schemas"]!.AsObject().ShouldHaveSingleItem();
        schema.Key.ShouldBe("FileType");
        schema.Value!["type"]!.GetValue<string>().ShouldBe("string");
        schema.Value["enum"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["Personal", "Avatar"]);
        var metadata = schema.Value["x-ms-enum"]!;
        metadata["name"]!.GetValue<string>().ShouldBe("FileType");
        var values = metadata["values"]!;
        values[0]!["value"]!.GetValue<string>().ShouldBe("Personal");
        values[0]!["name"]!.GetValue<string>().ShouldBe("Personal");
        values[0]!["x-id"]!.GetValue<int>().ShouldBe(7);
        values[0]!["description"]!.GetValue<string>().ShouldBe("Личный");
        values[1]!.AsObject().ContainsKey("description").ShouldBeFalse();
        JsonNode.DeepEquals(document, source.Generate("matchmaking-signalr-v2", TestContext.Current.CancellationToken)).ShouldBeTrue();
    }

    [Fact(DisplayName = "Two assemblies cannot define the same schema in one AsyncAPI document")]
    public void RejectsConflictingEnumerations()
    {
        var host = typeof(ApiEnumerationCatalog).Assembly;
        ApiEnumerationCatalog.RegisterAssembly(host, "First.Domain", static () => [new("Status", [new(1, "Ready")])]);
        ApiEnumerationCatalog.RegisterAssembly(host, "Second.Domain", static () => [new("Status", [new(2, "Waiting")])]);
        var catalog = ApiEnumerationCatalog.ForAssembly(host);
        var document = new JsonObject { ["components"] = new JsonObject() };

        var error = Should.Throw<InvalidOperationException>(() =>
            EnumerationAsyncApiSchemas.AddTo(document, catalog, ["First.Presentation", "Second.Presentation"]));

        error.Message.ShouldContain("Status");
        document["components"]!["schemas"].ShouldBeNull();
    }
}
