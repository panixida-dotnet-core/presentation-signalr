using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Asp.Versioning;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

using PANiXiDA.Core.ApiDocumentation.DependencyInjection;
using PANiXiDA.Core.Presentation.SignalR.DependencyInjection;
using PANiXiDA.Core.Presentation.SignalR.Hubs;

using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation.Schemas.GeneratedDocument;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation.Schemas;

public sealed class HubPayloadTypesTests
{
    [Fact(DisplayName = "Generated payload schemas describe JSON property names, nullability and nested types")]
    public async Task GeneratesSchemasFromHubSignatures()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSignalR(builder.Configuration).AddJsonProtocol(options =>
            options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);
        await using var app = builder.Build();
        app.UseSignalR(typeof(GeneratedSchemaHub).Assembly);

        var schema = GenerateResultSchema(app, "generated");

        var properties = schema["properties"]!.AsObject();
        properties.Select(property => property.Key).ShouldBe(
            ["game_id", "queued_at", "name", "scores", "metadata", "blob", "link", "status", "labels", "aliases", "is_ready"], ignoreOrder: true);
        properties["game_id"]!["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["string", "null"]);
        properties["game_id"]!["format"]!.GetValue<string>().ShouldBe("uuid");
        properties["queued_at"]!["format"]!.GetValue<string>().ShouldBe("date-time");
        properties["scores"]!["items"]!["type"]!.AsArray().Select(item => item!.GetValue<string>()).ShouldBe(["integer", "null"]);
        properties["metadata"]!["additionalProperties"]!["properties"]!["ratio"]!["type"]!.GetValue<string>().ShouldBe("number");
        properties["metadata"]!["additionalProperties"]!["type"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["object", "null"]);
        properties["labels"]!["items"]!["type"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["string", "null"]);
        properties["aliases"]!["items"]!["type"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["string", "null"]);
        properties["blob"]!["format"]!.GetValue<string>().ShouldBe("byte");
        properties["link"]!["format"]!.GetValue<string>().ShouldBe("uri");
        properties["status"]!["type"]!.GetValue<string>().ShouldBe("integer");
        properties["is_ready"]!["type"]!.GetValue<string>().ShouldBe("boolean");
        schema["required"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(properties.Select(property => property.Key), ignoreOrder: true);
    }

    [Fact(DisplayName = "A custom JSON type resolver requires explicit documentation metadata")]
    public async Task RejectsGeneratedSchemaForModifiedResolver()
    {
        var builder = WebApplication.CreateSlimBuilder();
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(typeInfo =>
        {
            if (typeInfo.Type == typeof(GeneratedSchemaPayload))
            {
                typeInfo.Properties.Single(property => property.Name == "name").Name = "displayName";
            }
        });
        builder.Services.AddSignalR(builder.Configuration).AddJsonProtocol(options =>
            options.PayloadSerializerOptions.TypeInfoResolver = resolver);
        await using var app = builder.Build();
        app.UseSignalR(hubs => GeneratedSchemaHub.Map(hubs));

        var error = Should.Throw<InvalidOperationException>(() => GenerateResultSchema(app, "generated"));

        error.Message.ShouldContain(nameof(GeneratedSchemaPayload));
    }

    [Theory(DisplayName = "A JSON context supplies the contract for a configured converter on a nested DTO member")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UsesExplicitContextForConfiguredConverter(bool registerContext)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSignalR(builder.Configuration).AddJsonProtocol(options =>
            options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter<GeneratedSchemaState>()));
        if (registerContext)
        {
            builder.Services.AddApiDocumentationSchemas(GeneratedSchemaJsonContext.Default);
        }

        await using var app = builder.Build();
        app.UseSignalR(hubs => GeneratedSchemaHub.Map(hubs));

        if (registerContext)
        {
            var schema = GenerateResultSchema(app, "generated");
            schema["properties"]!["status"]!["enum"]!.AsArray().Select(item => item!.GetValue<string>())
                .ShouldBe(["Searching", "Matched"]);
        }
        else
        {
            var error = Should.Throw<InvalidOperationException>(() => GenerateResultSchema(app, "generated"));
            error.Message.ShouldContain(nameof(GeneratedSchemaPayload));
        }
    }

    [Theory(DisplayName = "String enum arguments and results use their JSON names with or without a registered context")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DescribesStringEnums(bool registerContext)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSignalR(builder.Configuration);
        if (registerContext)
        {
            builder.Services.AddApiDocumentationSchemas(GeneratedSchemaJsonContext.Default);
        }

        await using var app = builder.Build();
        app.UseSignalR(hubs => ConverterSchemaHub.Map(hubs));

        var document = GenerateDocument(app, "converter");

        var messages = document["components"]!["messages"]!.AsObject();
        var invocation = messages.Single(message => message.Value!["name"]!.GetValue<string>() == "read").Value!;
        var arguments = invocation["payload"]!["schema"]!["properties"]!["arguments"]!;
        var input = arguments["$defs"]!.AsObject().Single().Value!;
        input["properties"]!["state"]!["enum"]!.AsArray().Select(item => item?.GetValue<string>())
            .ShouldBe(["waiting", "Ready", null]);
        input["properties"]!["modes"]!["items"]!["enum"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["casual-duel", "ranked-duel"]);
        GetResultSchema(document)["enum"]!.AsArray().Select(item => item!.GetValue<string>())
            .ShouldBe(["waiting", "Ready"]);
        document["components"]!["schemas"].ShouldBeNull();
    }
}

public sealed class GeneratedSchemaHub : Hub, IDocumentedHubEndpoint
{
    public static string Name => "generated";

    public static string Summary => "Generated";

    public static ApiVersion ApiVersion => new(1, 0);

    public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) => hubs.MapHub<GeneratedSchemaHub>("/generated");

    public GeneratedSchemaPayload Echo(GeneratedSchemaPayload payload)
    {
        Context.ConnectionAborted.ThrowIfCancellationRequested();
        return payload;
    }
}

public sealed class ConverterSchemaHub : Hub, IDocumentedHubEndpoint
{
    public static string Name => "converter";

    public static string Summary => "Converter";

    public static ApiVersion ApiVersion => new(1, 0);

    public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) => hubs.MapHub<ConverterSchemaHub>("/converter");

    public ConverterSchemaState Read(ConverterSchemaRequest request)
    {
        Context.ConnectionAborted.ThrowIfCancellationRequested();
        return request.State ?? ConverterSchemaState.Ready;
    }
}

public sealed record GeneratedSchemaPayload(Guid? GameId, DateTimeOffset? QueuedAt,
    [property: JsonPropertyName("name")] string DisplayName, IReadOnlyList<int?> Scores,
    Dictionary<string, GeneratedSchemaNested> Metadata, byte[] Blob, Uri? Link, GeneratedSchemaState Status,
    string[] Labels, List<string> Aliases)
{
    [JsonIgnore]
    public string Ignored => DisplayName;

    [JsonRequired]
    public bool IsReady { get; init; }
}

public sealed record GeneratedSchemaNested(int Count)
{
    public double Ratio { get; init; }
}

public enum GeneratedSchemaState
{
    Searching,
    Matched
}

[JsonConverter(typeof(JsonStringEnumConverter<ConverterSchemaState>))]
public enum ConverterSchemaState
{
    [JsonStringEnumMemberName("waiting")]
    Pending,
    Ready
}

public sealed record ConverterSchemaRequest(ConverterSchemaState? State, ConverterSchemaMode[] Modes);

[JsonConverter(typeof(ModeConverter<ConverterSchemaMode>))]
public enum ConverterSchemaMode
{
    CasualDuel,
    RankedDuel
}

public sealed class ModeConverter<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false)
    where T : struct, Enum;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, Converters = [typeof(JsonStringEnumConverter<GeneratedSchemaState>)])]
[JsonSerializable(typeof(GeneratedSchemaPayload))]
[JsonSerializable(typeof(ConverterSchemaRequest))]
internal sealed partial class GeneratedSchemaJsonContext : JsonSerializerContext;
