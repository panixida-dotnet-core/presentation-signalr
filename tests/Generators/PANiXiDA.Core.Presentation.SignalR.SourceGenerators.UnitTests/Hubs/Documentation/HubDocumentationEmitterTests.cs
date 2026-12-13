using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation;

public sealed class HubDocumentationEmitterTests
{
    [Fact(DisplayName = "Generator tolerates incomplete attributes without replacing compiler diagnostics")]
    public void Generate_ShouldTolerateIncompleteCode()
    {
        var (result, _) = Compile("""
            public class Incomplete : Microsoft.AspNetCore.SignalR.Hub, PANiXiDA.Core.Presentation.SignalR.Hubs.IDocumentedHubEndpoint { }
            public class Documented : Microsoft.AspNetCore.SignalR.Hub, PANiXiDA.Core.Presentation.SignalR.Hubs.IDocumentedHubEndpoint
            {
                [Unknown]
                public void Run([Unknown] string value) { }
            }
            """, allowCompilationErrors: true);
        result.Results.Single().Exception.ShouldBeNull();
    }

    [Fact(DisplayName = "Documentation generator reads interface contracts inherited callbacks summaries and explicit service parameters")]
    public void Generate_ShouldDescribeDocumentedContracts()
    {
        var source = $$"""
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            public interface IBaseClient { System.Threading.Tasks.Task Changed(string state); }
            public interface IClient : IBaseClient { }
            public class Documented : Hub<IClient>, IDocumentedHubEndpoint
            {
                {{ContractMembers("Documented", "matches", 2)}}
                /// <summary>Reads the current state.</summary>
                [HubMethodName("read")]
                public System.Threading.Tasks.ValueTask<string> Read(
                    string id, [Microsoft.AspNetCore.Mvc.FromServices] System.IDisposable service) => new(id);
                public override System.Threading.Tasks.Task OnConnectedAsync() => base.OnConnectedAsync();
                public override string ToString() => "hub";
                private string Hidden() => "hidden";
            }
            """;
        var (result, _) = Compile(source);
        var generated = result.GeneratedTrees.Single().ToString();
        generated.ShouldContain("HubDocumentationRegistry.RegisterHub<global::Documented>");
        generated.ShouldContain("MemberName = \"Read\"");
        generated.ShouldContain("\"read\"");
        generated.ShouldContain("isClientMethod: true");
        generated.ShouldContain("\"Changed\"");
        generated.ShouldNotContain("HubParameterDescription(\"service\"");
        generated.ShouldNotContain("\"OnConnectedAsync\"");
        generated.ShouldNotContain("\"ToString\"");
        generated.ShouldNotContain("GetMethods(");
    }

    [Fact(DisplayName = "Generated method descriptions preserve stream, authorization, documentation and parameter metadata")]
    public void Generate_ShouldDescribeAuthorizedStream()
    {
        const string method = """
            /// <summary>Reads {state}.</summary>
            [Microsoft.AspNetCore.Authorization.Authorize]
            [Microsoft.AspNetCore.SignalR.HubMethodName("wire-read")]
            public System.Collections.Generic.IAsyncEnumerable<string> Read(string key) => throw new System.NotSupportedException();
            """;
        const string expectedArguments = """isClientMethod: false, isStream: true, summary: "Reads {state}.", requiresAuthorization: true""";

        var (result, _) = Compile(DocumentedSource(method));

        var generated = result.GeneratedTrees.Single().ToString();
        generated.ShouldContain(expectedArguments, Case.Sensitive);
        generated.ShouldContain("MemberName = \"Read\"", Case.Sensitive);
        generated.ShouldContain("HubMethodDescription(\"wire-read\"", Case.Sensitive);
        generated.ShouldContain("""HubParameterDescription("key", typeof(string), false, allowImplicitServices: true)""", Case.Sensitive);
    }

    [Theory(DisplayName = "Standard endpoint attributes generate display metadata independently of wire names")]
    [InlineData("\"Readable operation\"", "\"Readable description\"", "Readable operation", "Readable description")]
    [InlineData("null", "null", "Read", "XML fallback")]
    public void Generate_ShouldReadEndpointAttributes(string name, string summary, string expectedName, string expectedSummary)
    {
        var (result, _) = Compile(DocumentedSource($$"""
            /// <summary>XML fallback</summary>
            [Microsoft.AspNetCore.SignalR.HubMethodName("wire-read")]
            [Microsoft.AspNetCore.Routing.EndpointName({{name}})]
            [Microsoft.AspNetCore.Http.EndpointSummary({{summary}})]
            public string Read() => "state";
            """));

        var generated = result.GeneratedTrees.Single().ToString();
        generated.ShouldContain("HubMethodDescription(\"wire-read\"");
        generated.ShouldContain("MemberName = \"Read\"");
        generated.ShouldContain($"ApiOperationMetadata(\"{expectedName}\", \"{expectedSummary}\")");
    }
}
