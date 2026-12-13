using static PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture.StreamingCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture;

public sealed class StreamingLayoutTests
{
    private const string TypedHub = "public class StateHub : Microsoft.AspNetCore.SignalR.Hub<IClient>;";
    private const string Client = "public interface IClient;";
    private const string ClientPath = Folder + "/IClient.cs";

    [Theory(DisplayName = "Stream namespaces have exactly four segments relative to the assembly name")]
    [InlineData("Unknown.Features.Matches.Streaming.State")]
    [InlineData("Game.play.Presentation.Features.Matches.Streaming.State")]
    [InlineData(Assembly + ".features.Matches.Streaming.State")]
    [InlineData(Assembly + ".Features.Matches.streaming.State")]
    [InlineData(Assembly + ".Features.Matches.Streaming")]
    [InlineData(StreamNamespace + ".Extra")]
    public async Task Analyze_ShouldRequireExactNamespace(string name)
    {
        var diagnostic = (await AnalyzeAsync((HubPath, $"namespace {name}; {Hub}"))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("Features/<Feature>/Streaming/<Stream>");
    }

    [Fact(DisplayName = "Inherited client interfaces and nested operations are resolved semantically")]
    public async Task Analyze_ShouldCheckOnlyTheHubStream()
    {
        var diagnostics = await AnalyzeAsync(
            (Project + "/Base.cs", "public abstract class Base<T> : Microsoft.AspNetCore.SignalR.Hub<T> where T : class;"),
            (HubPath, $"namespace {StreamNamespace}; public class StateHub : Base<IClient> {{ public class Nested; }}"),
            (ClientPath, $"namespace {StreamNamespace}; {Client}"),
            (Folder + "/Requests/Watch/Input.cs", $"namespace {StreamNamespace}.Requests.Watch; public record Input;"),
            (Folder + "/Notifications/Win/Models/Details/Item.cs", $"namespace {StreamNamespace}.Notifications.Win.Models.Details; struct Item;"),
            (Project + "/Other.cs", $"namespace {StreamNamespace}History; public class Sibling;"));

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A constructed client contract is checked at its interface declaration")]
    public async Task Analyze_ShouldRecognizeGenericClientDeclarations()
    {
        var diagnostics = await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; class StateHub : Microsoft.AspNetCore.SignalR.Hub<IClient<int>>;"),
            (ClientPath, $"namespace {StreamNamespace}; interface IClient<T>;"));

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Only an interface in the hub assembly can be the client contract")]
    [InlineData("class StateHub : Microsoft.AspNetCore.SignalR.Hub<System.IDisposable>;")]
    [InlineData("class StateHub : Microsoft.AspNetCore.SignalR.Hub<string>;")]
    [InlineData("class StateHub<T> : Microsoft.AspNetCore.SignalR.Hub<T> where T : class;")]
    [InlineData("class StateHub : Base<System.IDisposable>;")]
    public async Task Analyze_ShouldRejectInvalidClients(string declaration)
    {
        var diagnostic = (await AnalyzeAsync(
            (Project + "/Base.cs", "public abstract class Base<T> : Microsoft.AspNetCore.SignalR.Hub<T> where T : class;"),
            (HubPath, $"namespace {StreamNamespace}; {declaration}"))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("client interface from the same assembly");
        diagnostic.Location.SourceTree!.FilePath.ShouldBe(HubPath);
    }

    [Fact(DisplayName = "A client in a different namespace violates the layout even in the correct folder")]
    public async Task Analyze_ShouldRequireClientNamespace()
    {
        var diagnostic = (await AnalyzeAsync(
            (HubPath, $"using Contracts; namespace {StreamNamespace}; {TypedHub}"),
            (ClientPath, $"namespace Contracts; {Client}"))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain(StreamNamespace);
        diagnostic.Location.SourceTree!.FilePath.ShouldBe(ClientPath);
    }

    [Fact(DisplayName = "A client in a different folder violates the layout even with the correct namespace")]
    public async Task Analyze_ShouldRequireClientFolder()
    {
        const string path = Project + "/IClient.cs";
        var diagnostic = (await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; {TypedHub}"),
            (path, $"namespace {StreamNamespace}; {Client}"))).ShouldHaveSingleItem();

        diagnostic.Location.SourceTree!.FilePath.ShouldBe(path);
    }

    [Theory(DisplayName = "Top-level stream types belong to a named request or notification")]
    [InlineData("")]
    [InlineData(".Requests")]
    [InlineData(".Notifications")]
    [InlineData(".Other.Watch")]
    [InlineData(".RequestsExtra.Watch")]
    [InlineData(".notifications.Win")]
    public async Task Analyze_ShouldRejectInvalidOperationNamespaces(string suffix)
    {
        var diagnostic = (await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; {Hub}"),
            (Folder + "/Payload.cs", $"namespace {StreamNamespace}{suffix}; public enum Payload {{ Value }}"))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("Requests/<Operation> or Notifications/<Event>");
        diagnostic.GetMessage().ShouldContain("Payload");
    }

    [Fact(DisplayName = "A reply declared alongside the hub and its client belongs under the request")]
    public async Task Analyze_ShouldIdentifyTheMisplacedReply()
    {
        var diagnostic = (await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; {TypedHub} {Client} public sealed record SearchState(int Id);"))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("SearchState");
        diagnostic.GetMessage().ShouldContain("Requests/<Operation>");
    }

    [Fact(DisplayName = "Each hub excludes only itself and its own client in a shared stream")]
    public async Task Analyze_ShouldCheckOtherHubTypes()
    {
        var diagnostics = await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; {TypedHub} {Client} public class Other : Microsoft.AspNetCore.SignalR.Hub;"));

        diagnostics.Length.ShouldBe(3);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.GetMessage().Contains("Requests/<Operation>", StringComparison.Ordinal));
    }
}
