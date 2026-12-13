using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

using Asp.Versioning;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

using PANiXiDA.Core.Presentation.SignalR.DependencyInjection;
using PANiXiDA.Core.Presentation.SignalR.Hubs;

using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation.Schemas.GeneratedDocument;
using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation.Schemas;

public sealed class JsonPropertyContractTests
{
    [Fact(DisplayName = "Generated request and reply schemas respect nullability and directional JSON contracts")]
    public async Task GeneratesSchemasForConstructedTypesAndRequiredMembers()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSignalR(builder.Configuration);
        await using var app = builder.Build();
        app.UseSignalR(hubs => ConstructedSchemaHub.Map(hubs));

        var document = GenerateDocument(app, "constructed");
        var request = document["components"]!["messages"]!.AsObject().Single(message =>
            !message.Value!["name"]!.GetValue<string>().EndsWith(".result", StringComparison.Ordinal)).Value!;
        var inputModels = request["payload"]!["schema"]!["properties"]!["arguments"]!["$defs"]!.AsObject();
        inputModels.Single().Key.ShouldBe("SchemaBoxOfSchemaBoxOfInitializedSchemaPayload");
        var input = inputModels.Single().Value!;
        var output = GetResultSchema(document);

        input["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["object", "null"]);
        output["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["object", "null"]);
        var inputBox = input["properties"]!["value"]!;
        inputBox["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["object", "null"]);
        var inputPayload = inputBox["properties"]!["value"]!;
        inputPayload["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["object", "null"]);
        inputPayload["properties"]!["name"]!["type"]!.GetValue<string>().ShouldBe("string");
        var inputProperties = inputPayload["properties"]!;
        inputProperties["readOnly"].ShouldNotBeNull();
        inputProperties["presentation"].ShouldBeNull();
        inputProperties["serverValue"].ShouldBeNull();
        inputProperties["writeOnly"].ShouldNotBeNull();
        inputProperties["normalized"]!["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["string", "null"]);
        inputProperties["hint"]!["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["string", "null"]);
        inputProperties["key"]!["type"]!.GetValue<string>().ShouldBe("string");
        inputPayload["required"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["sequence", "count", "note", "readOnly", "normalized", "hint", "key", "token", "setOnly"], ignoreOrder: true);

        var outputPayload = output["properties"]!["value"]!["properties"]!["value"]!;
        var outputProperties = outputPayload["properties"]!;
        outputProperties["readOnly"].ShouldNotBeNull();
        outputProperties["presentation"].ShouldNotBeNull();
        outputProperties["serverValue"]!["type"]!.GetValue<string>().ShouldBe("integer");
        outputProperties["writeOnly"].ShouldBeNull();
        outputProperties["setOnly"].ShouldBeNull();
        outputProperties["normalized"]!["type"]!.GetValue<string>().ShouldBe("string");
        outputProperties["hint"]!["type"]!.GetValue<string>().ShouldBe("string");
        outputProperties["key"]!["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["string", "null"]);
        outputPayload["required"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["sequence", "readOnly", "normalized", "hint", "key", "token"], ignoreOrder: true);
    }

    [Fact(DisplayName = "An unbound JSON attribute does not interrupt hub generation")]
    public void KeepsGeneratingWhenJsonAttributeDoesNotBind()
    {
        const string declaration = """
            public sealed class Payload
            {
                [System.Text.Json.Serialization.JsonPropertyName]
                public string Value { get; init; } = "";
            }
            """;

        var (result, _) = Compile(declaration + DocumentedSource("public Payload Read() => new();"), allowCompilationErrors: true);

        result.GeneratedTrees.Single().GetText(TestContext.Current.CancellationToken).ToString().ShouldContain("ConvertName(\"Value\")");
    }
}

public sealed class ConstructedSchemaHub : Hub, IDocumentedHubEndpoint
{
    public static string Name => "constructed";

    public static string Summary => "Constructed";

    public static ApiVersion ApiVersion => new(1, 0);

    public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) => hubs.MapHub<ConstructedSchemaHub>("/constructed");

    public SchemaBox<SchemaBox<InitializedSchemaPayload>> Echo(SchemaBox<SchemaBox<InitializedSchemaPayload>> payload)
    {
        Context.ConnectionAborted.ThrowIfCancellationRequested();
        return payload;
    }
}

public sealed record SchemaBox<T>(T Value);

[method: SetsRequiredMembers]
public sealed class InitializedSchemaPayload(int sequence, int count, string? note, string? readOnly,
    string? normalized, [AllowNull] string hint, [DisallowNull] string? key)
{
    public int Sequence { get; } = sequence;

    public int ServerValue => Sequence;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Count { get; } = count;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; } = note;

    public string Normalized { get; } = normalized ?? "default";

    public string Hint { get; } = hint ?? "default";

    public string? Key { get; } = key;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenReading)]
    public string? ReadOnly { get; } = readOnly;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenReading)]
    public string? Presentation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
    public string? WriteOnly { get; init; }

    public required string Name { get; init; } = "initialized";

    [JsonRequired]
    public string? Token { get; init; }

    [JsonRequired]
    public int SetOnly { private get; init; }
}
