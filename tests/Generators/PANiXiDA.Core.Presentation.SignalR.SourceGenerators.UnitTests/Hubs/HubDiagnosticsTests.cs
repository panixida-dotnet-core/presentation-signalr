using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs;

public sealed class HubDiagnosticsTests
{
    private const string UnsupportedTypeId = "PANSIGNALRSG001";
    private const string NotAHubId = "PANSIGNALRSG002";
    private const string UnsupportedMethodId = "PANSIGNALRSG003";
    private const string InvalidOperationNameId = "PANSIGNALRSG004";

    [Theory(DisplayName = "Generator diagnoses inaccessible, generic and non-hub mapping types")]
    [InlineData("public class Container { private class Hidden : Base { } }", UnsupportedTypeId)]
    [InlineData("public class Container { protected class Hidden : Base { } }", UnsupportedTypeId)]
    [InlineData("file class Hidden : Base { }", UnsupportedTypeId)]
    [InlineData("public class Generic<T> : Base { }", UnsupportedTypeId)]
    [InlineData("public class Generic<T> { public class Nested : Base { } }", UnsupportedTypeId)]
    [InlineData("public class Invalid : IHubEndpoint { public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) => throw new System.NotSupportedException(); }", NotAHubId)]
    [InlineData("public struct Invalid : IHubEndpoint { public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) => throw new System.NotSupportedException(); }", NotAHubId)]
    public void Generate_ShouldDiagnoseUnsupportedTypes(string declaration, string expectedDiagnostic)
    {
        var (result, _) = Compile(BaseSource + declaration, expectedDiagnostic);

        result.Results.Single().Exception.ShouldBeNull();
    }

    [Theory(DisplayName = "Documented typed callbacks reject unsupported streaming signatures")]
    [InlineData("System.Threading.Tasks.Task Watch(System.Collections.Generic.IAsyncEnumerable<string> values);")]
    [InlineData("System.Collections.Generic.IAsyncEnumerable<string> Watch();")]
    public void Generate_ShouldRejectStreamingClientCallbacks(string method)
    {
        Compile("public interface IClient { " + method + " } " + DocumentedSource(string.Empty, "Microsoft.AspNetCore.SignalR.Hub<IClient>"), UnsupportedMethodId);
    }

    [Theory(DisplayName = "Documented hubs report unsupported generic methods and overloaded targets at compile time")]
    [InlineData("public void Read<T>(T value) { }")]
    [InlineData("public void Read(ref int value) { }")]
    [InlineData("public unsafe void Read(int* value) { }")]
    [InlineData("public unsafe void Read(delegate*<void> value) { }")]
    [InlineData("public void Read(System.Span<int> value) { }")]
    [InlineData("public System.ReadOnlySpan<int> Read() => default;")]
    [InlineData("private int value; public ref int Read() => ref value;")]
    [InlineData("private int value; public ref readonly int Read() => ref value;")]
    [InlineData("public void Read(string value) { } public void Read(int value) { }")]
    public void Generate_ShouldDiagnoseUnsupportedDocumentedMethods(string methods)
    {
        Compile(DocumentedSource(methods), UnsupportedMethodId);
    }

    [Fact(DisplayName = "Empty endpoint names produce a compile-time diagnostic")]
    public void Generate_ShouldRejectEmptyDisplayNames()
    {
        Compile(DocumentedSource("""[Microsoft.AspNetCore.Routing.EndpointName(" ")] public void Read() { }"""),
            InvalidOperationNameId);
    }
}
