using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation;

public sealed class HubMethodDiscoveryTests
{
    [Fact(DisplayName = "Inherited client disposal callbacks are documented while hub disposal stays excluded")]
    public void Generate_ShouldPreserveClientDispose()
    {
        var source = $$"""
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            public interface IBaseClient { System.Threading.Tasks.Task Dispose(); }
            public interface IClient : IBaseClient { }
            public class Documented : Hub<IClient>, IDocumentedHubEndpoint
            {
                {{ContractMembers("Documented")}}
                public new void Dispose() => base.Dispose();
            }
            """;

        var (result, _) = Compile(source);

        var generated = result.GeneratedTrees.Single().ToString();
        generated.ShouldContain("MemberName = \"Dispose\"");
        generated.ShouldContain("isClientMethod: true");
        generated.ShouldNotContain("isClientMethod: false");
    }

    [Fact(DisplayName = "Overrides with different nullable annotations are documented once")]
    public void Generate_ShouldIgnoreNullableAnnotationsInOverrides()
    {
        var source = $$"""
            using System.Collections.Generic;
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            public abstract class Parent : Hub
            {
                public virtual void Send(List<string> value) { }
            }
            public class Documented : Parent, IDocumentedHubEndpoint
            {
                {{ContractMembers("Documented")}}
                public override void Send(List<string?>? value) { }
            }
            """;

        var (result, _) = Compile(source);

        result.GeneratedTrees.Single().ToString().Split("MemberName = \"Send\"").Length.ShouldBe(2);
    }
}
