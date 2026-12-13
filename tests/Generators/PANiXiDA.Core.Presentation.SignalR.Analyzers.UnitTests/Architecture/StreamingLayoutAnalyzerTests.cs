using Microsoft.CodeAnalysis;

using static PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture.StreamingCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.UnitTests.Architecture;

public sealed class StreamingLayoutAnalyzerTests
{
    [Theory(DisplayName = "All concrete SignalR hubs in presentation assemblies are checked, even without a mapping contract")]
    [InlineData(Hub)]
    [InlineData("class Outer { public sealed class StateHub : Microsoft.AspNetCore.SignalR.Hub; }")]
    [InlineData("class StateHub<T> : Microsoft.AspNetCore.SignalR.Hub;")]
    [InlineData("using Alias = Microsoft.AspNetCore.SignalR.Hub; abstract class Middle : Alias; class StateHub : Middle;")]
    public async Task Analyze_ShouldRecognizeConcreteHubs(string declaration)
    {
        var diagnostic = (await AnalyzeAsync(("Hub.cs", declaration))).ShouldHaveSingleItem();

        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.Descriptor.Category.ShouldBe("PSignalR");
        diagnostic.Descriptor.IsEnabledByDefault.ShouldBeTrue();
        diagnostic.GetMessage().ShouldContain("Features/<Feature>/Streaming/<Stream>");
        diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan).ShouldBe("StateHub");
    }

    [Theory(DisplayName = "The assembly suffix is ordinal and excludes non-presentation projects")]
    [InlineData("Game.Presentation.Tests")]
    [InlineData("Game.presentation")]
    [InlineData("OtherPresentation")]
    public async Task Analyze_ShouldScopeAssemblies(string assembly)
    {
        (await CompileAsync([("Other.cs", Hub)], assembly)).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Projects without concrete hubs need no stream and unrelated base classes do not count")]
    public async Task Analyze_ShouldIgnoreUnrelatedContracts()
    {
        var diagnostics = await AnalyzeAsync(("Other.cs", """
            abstract class Base : Microsoft.AspNetCore.SignalR.Hub;
            abstract class TypedBase : Microsoft.AspNetCore.SignalR.Hub<System.IDisposable>;
            class Hub;
            sealed class Local : Hub;
            interface IClient;
            struct Record;
            """));

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A local lookalike does not replace a SignalR reference")]
    public async Task Analyze_ShouldRequireTheFrameworkSymbol()
    {
        var diagnostics = await CompileAsync([("Local.cs", """
            namespace Microsoft.AspNetCore.SignalR;
            public class Hub;
            public class Fake : Hub;
            """)], includeSignalR: false);

        diagnostics.ShouldBeEmpty();
    }
}
