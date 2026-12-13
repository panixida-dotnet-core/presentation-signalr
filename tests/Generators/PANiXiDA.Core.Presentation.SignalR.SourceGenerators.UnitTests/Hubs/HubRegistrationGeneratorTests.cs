using System.Reflection;
using System.Runtime.Loader;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using PANiXiDA.Core.Presentation.SignalR.DependencyInjection;
using PANiXiDA.Core.Presentation.SignalR.Hubs;
using PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs;

using static PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs.GeneratorTestCompilation;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.UnitTests.Hubs;

public sealed class HubRegistrationGeneratorTests
{
    [Fact(DisplayName = "Generator skips compilations without the hub mapping contract")]
    public void Generate_ShouldSkipUnreferencedProjects()
    {
        var (result, _) = Compile("public class Unrelated { }", includeRuntime: false);

        result.GeneratedTrees.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Generator emits an empty registration for assemblies without mapped hubs")]
    public void Generate_ShouldRegisterEmptyAssemblies()
    {
        var (result, _) = Compile("public class Unrelated { }");

        var generated = result.GeneratedTrees.Single().ToString();
        var generatorName = typeof(HubRegistrationGenerator).Assembly.GetName().Name;

        result.Results.Single().GeneratedSources.Single().HintName.ShouldBe("HubRegistrations.g.cs");
        generated.ShouldContain($"GeneratedCode(\"{generatorName}\", \"1.0\")", Case.Sensitive);
        generated.ShouldContain("ModuleInitializer");
        generated.ShouldContain("HubRegistry.RegisterAssembly");
        generated.ShouldNotContain(".MapHub<");
    }

    [Fact(DisplayName = "Generator finds inherited and partial hub types in deterministic runtime-name order")]
    public void Generate_ShouldDiscoverAndOrderHubs()
    {
        var source = BaseSource + """
            public partial class AHub : Base { }
            public partial class AHub : Base { }
            public class ZHub : Base { }
            public class Container { internal class Nested : Base { } }
            public class ContainerAfter : Base { }
            public class UnmarkedHub : Hub { }
            public interface IUnused : IHubEndpoint { }
            namespace @event { public class @class : Base { } }
            """;

        var (result, _) = Compile(source);
        var generated = result.GeneratedTrees.Single().ToString();

        generated.Split(".MapHub<global::AHub>").Length.ShouldBe(2);
        generated.ShouldNotContain(".MapHub<global::Base>");
        generated.ShouldNotContain("UnmarkedHub");
        generated.ShouldNotContain("GetTypes(");
        generated.ShouldNotContain("Activator");
        generated.ShouldContain(".MapHub<global::@event.@class>");
        generated.IndexOf("global::AHub", StringComparison.Ordinal)
            .ShouldBeLessThan(generated.IndexOf("global::ZHub", StringComparison.Ordinal));
        generated.IndexOf("global::Container.Nested", StringComparison.Ordinal)
            .ShouldBeLessThan(generated.IndexOf("global::ContainerAfter", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "Generated registration initializes an untouched assembly and supports explicit static contracts")]
    public void UseSignalR_ShouldMapGeneratedExplicitContract()
    {
        const string source = """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            public sealed class ExternalHub : Hub, IHubEndpoint
            {
                static HubEndpointConventionBuilder IHubEndpoint.Map(HubMapBuilder hubs) =>
                    hubs.MapHub<ExternalHub>("/external").RequireAuthorization("ExternalPolicy");
            }
            """;
        var (_, compilation) = Compile(source);
        var context = new AssemblyLoadContext("generated-hub-" + Guid.NewGuid(), isCollectible: true);
        try
        {
            var assembly = Load(compilation, context);
            using var app = CreateApplication();

            app.UseSignalR(assembly).ShouldBeSameAs(app);

            var endpoint = HubEndpoints(app).ShouldHaveSingleItem();
            endpoint.RoutePattern.RawText.ShouldBe("/external");
            endpoint.Metadata.GetMetadata<IAuthorizeData>()!.Policy.ShouldBe("ExternalPolicy");
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact(DisplayName = "Assembly mapping preserves assembly order and maps duplicate assemblies only once")]
    public void UseSignalR_ShouldMapMultipleAssembliesAndIgnoreDuplicates()
    {
        const string firstSource = """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.SignalR;
            using PANiXiDA.Core.Presentation.SignalR.Hubs;
            public class ExternalHub : Hub, IHubEndpoint
            {
                public static HubEndpointConventionBuilder Map(HubMapBuilder hubs) =>
                    hubs.MapHub<ExternalHub>("/external");
            }
            """;
        var (_, first) = Compile(firstSource);
        var (_, second) = Compile(DocumentedSource("public string Read() => string.Empty;"));
        var context = new AssemblyLoadContext("generated-hubs-" + Guid.NewGuid(), isCollectible: true);
        try
        {
            var external = Load(first, context);
            var documented = Load(second, context);
            using var app = CreateApplication();

            app.UseSignalR(external, documented, documented);

            HubEndpoints(app).Select(endpoint => endpoint.RoutePattern.RawText)
                .ShouldBe(["/external", "/generated"]);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact(DisplayName = "Assembly mapping rejects assemblies without a generated registration")]
    public void UseSignalR_ShouldRejectMissingRegistration()
    {
        var (_, compilation) = Compile("public class Unrelated { }", includeRuntime: false);
        var context = new AssemblyLoadContext("unregistered-" + Guid.NewGuid(), isCollectible: true);
        try
        {
            var assembly = Load(compilation, context);
            using var app = CreateApplication();

            var exception = Should.Throw<InvalidOperationException>(() => app.UseSignalR(assembly));

            exception.Message.ShouldContain("Generated hub registration was not found");
        }
        finally
        {
            context.Unload();
        }
    }

    [Theory(DisplayName = "Assembly mapping rejects empty assembly lists and assemblies without mapped hubs")]
    [InlineData(false)]
    [InlineData(true)]
    public void UseSignalR_ShouldRejectEmptyMappings(bool includeEmptyAssembly)
    {
        using var app = CreateApplication();
        Assembly[] assemblies = includeEmptyAssembly ? [typeof(HubRegistry).Assembly] : [];

        var exception = Should.Throw<ArgumentException>(() => app.UseSignalR(assemblies));

        exception.ParamName.ShouldBe("assemblies");
    }

    [Fact(DisplayName = "Generated assembly registrations cannot be overwritten")]
    public void RegisterAssembly_ShouldRejectDuplicates()
    {
        Should.Throw<ArgumentException>(() => HubRegistry.RegisterAssembly(typeof(HubRegistrationGeneratorTests).Assembly, _ => { }));
    }

    [Fact(DisplayName = "Null mapping callbacks are rejected without preventing a subsequent valid registration")]
    public void RegisterAssembly_ShouldRejectNullCallbackWithoutRegisteringAssembly()
    {
        var (_, compilation) = Compile("public class Unrelated { }", includeRuntime: false);
        var context = new AssemblyLoadContext("registration-" + Guid.NewGuid(), isCollectible: true);
        try
        {
            var assembly = Load(compilation, context);
            using var app = CreateApplication();

            var exception = Should.Throw<ArgumentNullException>(() => HubRegistry.RegisterAssembly(assembly, null!));

            exception.ParamName.ShouldBe("mapHubs");
            HubRegistry.RegisterAssembly(assembly, hubs => hubs.MapHub<ManualHub>("/registered"));
            app.UseSignalR(assembly);
            HubEndpoints(app).ShouldHaveSingleItem().RoutePattern.RawText.ShouldBe("/registered");
        }
        finally
        {
            context.Unload();
        }
    }

    public sealed class ManualHub : Hub;

    private static WebApplication CreateApplication()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSignalR();
        return builder.Build();
    }

    private static RouteEndpoint[] HubEndpoints(WebApplication app)
    {
        return [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<HubMetadata>() is not null
                && !endpoint.RoutePattern.RawText!.EndsWith("/negotiate", StringComparison.Ordinal))];
    }

    private static Assembly Load(Compilation compilation, AssemblyLoadContext context)
    {
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        result.Success.ShouldBeTrue();
        stream.Position = 0;
        return context.LoadFromStream(stream);
    }
}
