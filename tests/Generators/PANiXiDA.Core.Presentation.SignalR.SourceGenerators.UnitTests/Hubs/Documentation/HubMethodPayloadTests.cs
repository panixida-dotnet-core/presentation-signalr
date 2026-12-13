using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.Documentation;

public sealed class HubMethodPayloadTests
{
    [Theory(DisplayName = "Documentation handles async return shapes inherited attributes callbacks arrays and dynamic payloads")]
    [InlineData("object")]
    [InlineData("string[]")]
    public void Generate_ShouldCoverStandardContractShapes(string untypedClient)
    {
        var source = $$"""
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            using System.Threading.Tasks;
            using System.Threading.Channels;
            using System.Collections.Generic;
            public sealed class Sequence : IAsyncEnumerable<string> { public IAsyncEnumerator<string> GetAsyncEnumerator(System.Threading.CancellationToken token = default) => null!; }
            public abstract class DerivedReader : ChannelReader<string> { }
            public interface IClient { Task Changed([Microsoft.AspNetCore.Mvc.FromServices] string state, System.Threading.CancellationToken cancellationToken); Task<int> Prompt(); Task NonTrailing(System.Threading.CancellationToken token, int value); }
            public abstract class Parent : Hub<IClient>
            {
                [Microsoft.AspNetCore.Authorization.Authorize]
                [HubMethodName("inherited")]
                public virtual Task<string> Read() => Task.FromResult("state");
            }
            public class Documented : Parent, IDocumentedHubEndpoint
            {
                {{ContractMembers("Documented")}}
                /// <remarks>Method documentation without a summary.</remarks>
                public override Task<string> Read() => base.Read();
                public ValueTask Nothing() => ValueTask.CompletedTask;
                public ValueTask<string> Value() => new("value");
                public Task<int[]> Array() => Task.FromResult(new[] { 1 });
                public ChannelReader<string> Watch(System.Threading.CancellationToken cancellationToken) => Channel.CreateUnbounded<string>().Reader;
                public IAsyncEnumerable<string> Updates() => null!;
                public Task Upload(ChannelReader<string> items) => Task.CompletedTask;
                public void ReadKeyed([Microsoft.Extensions.DependencyInjection.FromKeyedServices("key")] object service) { }
                public void Decorated([System.Runtime.InteropServices.Optional] string value) { }
                public dynamic Echo(dynamic value) => value;
                public List<string> Values(List<string> values) => values;
                public Sequence CustomStream() => new();
                public Task<DerivedReader> DerivedStream() => Task.FromResult<DerivedReader>(null!);
                public void TokenAsData(System.Threading.CancellationToken token, int value) { }
                public int Dispose(int value) => value;
                protected void Hidden() { }
                public static void Static() { }
                public string Property { get; set; } = "";
            }
            public class UntypedClient : Hub<{{untypedClient}}>, IDocumentedHubEndpoint { {{ContractMembers("UntypedClient", "other")}} public void Run() { } }
            """;
        var (result, _) = Compile(source);
        var generated = result.GeneratedTrees.Single().ToString();
        generated.ShouldContain("\"inherited\"");
        generated.ShouldContain("requiresAuthorization: true");
        generated.ShouldContain("typeof(global::System.Object)");
        generated.ShouldNotContain("typeof(global::Sequence)");
        generated.ShouldNotContain("typeof(global::DerivedReader)");
        generated.ShouldNotContain("HubParameterDescription(\"service\"");
        generated.ShouldNotContain("\"Hidden\"");
        generated.ShouldNotContain("\"Static\"");
    }

    [Fact(DisplayName = "Awaiter metadata resolves inherited awaitables and preserves ordinary payload types")]
    public void Generate_ShouldDistinguishAwaitablesFromPayloads()
    {
        var source = $$"""
            using System;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks;
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            public class AwaitableBase
            {
                public TaskAwaiter<int> GetAwaiter() => Task.FromResult(42).GetAwaiter();
            }
            public class Awaitable : AwaitableBase { }
            public class PayloadWithOverloads
            {
                public TaskAwaiter<int> GetAwaiter(int value) => Task.FromResult(value).GetAwaiter();
                public static TaskAwaiter<int> GetAwaiter() => Task.FromResult(42).GetAwaiter();
                public TaskAwaiter<int> GetAwaiter<T>() => Task.FromResult(42).GetAwaiter();
            }
            public class PayloadWithoutNotification
            {
                public object GetAwaiter() => new object();
            }
            public class PayloadWithoutCompletionFlag
            {
                public Awaiter GetAwaiter() => new Awaiter();
                public class Awaiter : INotifyCompletion
                {
                    public int IsCompleted => 1;
                    public int GetResult() => 42;
                    public void OnCompleted(Action continuation) => continuation();
                }
            }
            public class PayloadWithoutResult
            {
                public Awaiter GetAwaiter() => new Awaiter();
                public class Awaiter : INotifyCompletion
                {
                    public bool IsCompleted => true;
                    public void OnCompleted(Action continuation) => continuation();
                }
            }
            public class Documented : Hub, IDocumentedHubEndpoint
            {
                {{ContractMembers("Documented")}}
                public Awaitable Read() => new Awaitable();
                public PayloadWithOverloads Overloads() => new PayloadWithOverloads();
                public PayloadWithoutNotification NoNotification() => new PayloadWithoutNotification();
                public PayloadWithoutCompletionFlag NoCompletionFlag() => new PayloadWithoutCompletionFlag();
                public PayloadWithoutResult NoResult() => new PayloadWithoutResult();
            }
            """;

        var (result, _) = Compile(source);

        var generated = result.GeneratedTrees.Single().ToString();
        generated.ShouldContain("typeof(int)");
        generated.ShouldNotContain("typeof(global::Awaitable)");
        generated.ShouldContain("typeof(global::PayloadWithOverloads)");
        generated.ShouldContain("typeof(global::PayloadWithoutNotification)");
        generated.ShouldContain("typeof(global::PayloadWithoutCompletionFlag)");
        generated.ShouldContain("typeof(global::PayloadWithoutResult)");
    }
}
