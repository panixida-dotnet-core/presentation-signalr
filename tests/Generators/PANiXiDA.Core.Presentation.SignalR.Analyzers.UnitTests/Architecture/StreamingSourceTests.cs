using Microsoft.CodeAnalysis;

using static PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture.StreamingCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture;

public sealed class StreamingSourceTests
{
    private const string Source = $"namespace {StreamNamespace}; {Hub}";
    private const string PartialHub = $"namespace {StreamNamespace}; public partial class StateHub : Microsoft.AspNetCore.SignalR.Hub;";
    private const string OtherPart = $"namespace {StreamNamespace}; public partial class StateHub;";
    private const string Request = $"namespace {StreamNamespace}.Requests.Watch;";

    [Theory(DisplayName = "The physical directory must match the namespace relative to the exact project root")]
    [InlineData(Project + "/Archive/Features/Matches/Streaming/State/StateHub.cs")]
    [InlineData(Project + "/Features/Matches/Streaming/State/Nested/StateHub.cs")]
    [InlineData(Project + "Extra/Features/Matches/Streaming/State/StateHub.cs")]
    [InlineData("/linked/Features/Matches/Streaming/State/StateHub.cs")]
    [InlineData("D:\\linked\\Features\\Matches\\Streaming\\State\\StateHub.cs")]
    [InlineData("../linked/StateHub.cs")]
    [InlineData("Other/StateHub.cs")]
    [InlineData("StateHub.cs")]
    public async Task Analyze_ShouldRejectMisplacedFiles(string path)
    {
        var diagnostic = (await AnalyzeAsync((path, Source))).ShouldHaveSingleItem();

        diagnostic.Location.SourceTree!.FilePath.ShouldBe(path);
        diagnostic.GetMessage().ShouldContain("Features/Matches/Streaming/State");
    }

    [Fact(DisplayName = "Project directory separators and casing are normalized independently of namespace casing")]
    public async Task Analyze_ShouldMatchPhysicalFoldersIgnoringCase()
    {
        var diagnostics = await CompileAsync(
        [
            (@"C:\PLAY\features\Matches\Streaming\state\StateHub.cs", Source),
            (@"C:\PLAY\Features\Matches\Streaming\State\Requests\Watch\Input.cs", $"{Request} record Input;"),
            (@"C:\PLAY\Features\Matches\Streaming\State\Notifications\Changed\Details\Update.cs",
                $"namespace {StreamNamespace}.Notifications.Changed.Details; record Update;")
        ], project: "c:/Play/");

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A missing project root cannot silently pass an absolute path with the expected suffix")]
    public async Task Analyze_ShouldRequireProjectDirectory()
    {
        var diagnostic = (await CompileAsync([(HubPath, Source)], project: null)).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("ProjectDir");
    }

    [Fact(DisplayName = "Each misplaced partial has a diagnostic at its own identifier")]
    public async Task Analyze_ShouldCheckEverySourceDeclaration()
    {
        const string misplaced = Project + "/Other.cs";
        const string generatedName = Project + "/Other.g.cs";
        var diagnostics = await AnalyzeAsync((HubPath, PartialHub), (misplaced, OtherPart), (generatedName, OtherPart));

        diagnostics.Select(diagnostic => diagnostic.Location.SourceTree!.FilePath)
            .Order(StringComparer.Ordinal).ShouldBe([misplaced, generatedName]);
    }

    [Fact(DisplayName = "A client with one correct declaration cannot hide a misplaced partial")]
    public async Task Analyze_ShouldCheckAllClientDeclarations()
    {
        const string client = $"namespace {StreamNamespace}; partial interface IClient;";
        const string misplaced = Project + "/Client.cs";
        var diagnostic = (await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; class StateHub : Microsoft.AspNetCore.SignalR.Hub<IClient>;"),
            (Folder + "/IClient.cs", client), (misplaced, client))).ShouldHaveSingleItem();

        diagnostic.Location.SourceTree!.FilePath.ShouldBe(misplaced);
    }

    [Fact(DisplayName = "Source-generated partials supplement an existing source declaration")]
    public async Task Analyze_ShouldIgnoreBuildOutputsForPartialTypes()
    {
        var diagnostics = await AnalyzeAsync(
            (HubPath, Source),
            (Folder + "/Requests/Watch/Mapper.cs", $"{Request} partial class Mapper;"),
            (Project + "/obj/Release/generated/Mapper.g.cs", $"{Request} partial class Mapper;"),
            ("Generator/Mapperly/Mapper.g.cs", $"{Request} partial class Mapper;"));

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A generator can supplement an operation with a plain .cs hint name")]
    public async Task Analyze_ShouldAllowGeneratedCompanionsWithPlainHintNames()
    {
        var diagnostics = await CompileAsync(
            [(HubPath, Source), (Folder + "/Requests/Watch/Mapper.cs", $"{Request} partial class Mapper;")],
            generator: new MapperGenerator());

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A generated operation with a plain .cs hint still needs a physical source")]
    public async Task Analyze_ShouldRejectGeneratedOnlyOperationsWithPlainHintNames()
    {
        var diagnostic = (await CompileAsync([(HubPath, Source)], generator: new MapperGenerator())).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("matching source declaration");
    }

    [Theory(DisplayName = "A hub cannot exist exclusively in build output or a tree without a usable path")]
    [InlineData(Project + "/obj/Generated.cs")]
    [InlineData(Project + "/BIN/Generated.cs")]
    [InlineData("Generator/HubGenerator/StateHub.g.cs")]
    [InlineData("")]
    [InlineData(Project + "/StateHub.txt")]
    public async Task Analyze_ShouldRequireSource(string path)
    {
        var diagnostic = (await AnalyzeAsync((path, Source))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("matching source declaration");
    }

    [Theory(DisplayName = "Every operation needs an ordinary matching type declaration")]
    [InlineData("public delegate void Callback();")]
    [InlineData("file class FileLocal;")]
    public async Task Analyze_ShouldRequireMatchingTypeDeclaration(string declaration)
    {
        var diagnostic = (await AnalyzeAsync(
            (HubPath, Source),
            (Folder + "/Requests/Watch/Callback.cs", $"{Request} {declaration}"))).ShouldHaveSingleItem();

        diagnostic.GetMessage().ShouldContain("matching source declaration");
    }

    [Fact(DisplayName = "Client and payload declarations are checked even if all their parts are generated")]
    public async Task Analyze_ShouldRejectGeneratedOnlyStreamTypes()
    {
        var diagnostics = await AnalyzeAsync(
            (HubPath, $"namespace {StreamNamespace}; class StateHub : Microsoft.AspNetCore.SignalR.Hub<IClient>;"),
            (Project + "/obj/Client.g.cs", $"namespace {StreamNamespace}; interface IClient;"),
            (Project + "/obj/Input.g.cs", $"{Request} record Input;"));

        diagnostics.Length.ShouldBe(2);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.GetMessage().Contains("matching source declaration", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "Operation subfolders must preserve every namespace segment across partials")]
    public async Task Analyze_ShouldCheckDeepOperationPaths()
    {
        const string path = Folder + "/Requests/Watch/More.cs";
        const string part = $"namespace {StreamNamespace}.Requests.Watch.Models; partial class Input;";
        var diagnostic = (await AnalyzeAsync(
            (HubPath, Source), (Folder + "/Requests/Watch/Models/Input.cs", part), (path, part))).ShouldHaveSingleItem();

        diagnostic.Location.SourceTree!.FilePath.ShouldBe(path);
        diagnostic.GetMessage().ShouldContain("Requests/Watch/Models");
    }

    private sealed class MapperGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterPostInitializationOutput(static output =>
                output.AddSource("Mapper.cs", $"{Request} partial class Mapper;"));
    }
}
