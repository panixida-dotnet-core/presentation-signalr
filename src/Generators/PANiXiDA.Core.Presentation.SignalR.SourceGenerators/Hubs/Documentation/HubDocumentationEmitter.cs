using System.Text;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation.Schemas;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation;

internal static class HubDocumentationEmitter
{
    private const string EndpointNameAttribute = "Microsoft.AspNetCore.Routing.EndpointNameAttribute";
    private const string EndpointSummaryAttribute = "Microsoft.AspNetCore.Http.EndpointSummaryAttribute";
    private const string HubMethodNameAttribute = "Microsoft.AspNetCore.SignalR.HubMethodNameAttribute";
    private const string AuthorizeData = "Microsoft.AspNetCore.Authorization.IAuthorizeData";
    private const string ClientTargetPrefix = "client:";
    private const string HubTargetPrefix = "hub:";
    private const string SummaryElement = "summary";
    private const string OperationMetadata = "global::PANiXiDA.Core.ApiDocumentation.ApiOperationMetadata";
    private const string ContractName = "PANiXiDA.Core.Presentation.SignalR.Hubs.IDocumentedHubEndpoint";

    internal static bool HasContract(INamedTypeSymbol hub) => hub.AllInterfaces.Any(type => type.ToDisplayString() == ContractName);

    internal static string Build(IEnumerable<INamedTypeSymbol> hubs, SourceProductionContext context)
    {
        var result = new StringBuilder();
        foreach (var hub in hubs)
        {
            AppendRegistration(result, hub);
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (method, client) in HubMethodDiscovery.Discover(hub))
            {
                if (AttributeValue(method, EndpointNameAttribute) is { } name && string.IsNullOrWhiteSpace(name))
                {
                    context.ReportDiagnostic(Diagnostic.Create(HubDiagnostics.InvalidOperationName, method.Locations[0], method.ToDisplayString()));
                    continue;
                }

                var target = Target(method);
                if (!targets.Add((client ? ClientTargetPrefix : HubTargetPrefix) + target) || !HubMethodPayload.IsSupported(method, client))
                {
                    context.ReportDiagnostic(Diagnostic.Create(HubDiagnostics.UnsupportedMethod, method.Locations[0], method.ToDisplayString()));
                    continue;
                }

                AppendMethod(result, method, target, client);
            }

            result.AppendLine("            });");
        }

        return result.ToString();
    }

    private static void AppendRegistration(StringBuilder result, INamedTypeSymbol hub)
    {
        result.Append("        ").Append(HubMetadataNames.Documentation).Append("HubDocumentationRegistry.RegisterHub<")
            .Append(HubMethodPayload.TypeName(hub)).AppendLine(">(")
            .Append("            new ").Append(HubMetadataNames.Documentation).AppendLine("HubMethodDescription[] {");
    }

    private static string Target(IMethodSymbol method) => MethodAttributes(method).FirstOrDefault(attribute =>
        AttributeName(attribute) == HubMethodNameAttribute)
        ?.ConstructorArguments[0].Value as string ?? method.Name;

    private static void AppendMethod(StringBuilder result, IMethodSymbol method, string target, bool client)
    {
        var returnType = HubMethodPayload.Unwrap(method.ReturnType, out var resultStream);
        var parameters = method.Parameters.Where(parameter => HubMethodPayload.ShouldSerialize(parameter, resultStream, client));
        result.Append("            new ").Append(HubMetadataNames.Documentation).Append("HubMethodDescription(")
            .Append(Literal(target)).Append(", new ").Append(HubMetadataNames.Documentation).AppendLine("HubParameterDescription[] {");
        foreach (var parameter in parameters)
        {
            AppendParameter(result, parameter, client);
        }

        result.Append("            }, ").Append(returnType is null ? "null" : "typeof(" + HubMethodPayload.TypeName(returnType) + ")")
            .Append(", isClientMethod: ").Append(Literal(client))
            .Append(", isStream: ").Append(Literal(resultStream))
            .Append(", summary: ").Append(Literal(Summary(method)))
            .Append(", requiresAuthorization: ").Append(Literal(HasMetadata(method, AuthorizeData))).AppendLine(") {")
            .Append("                MemberName = ").Append(Literal(method.Name)).AppendLine(",");
        if (returnType is not null && HubPayloadSchemaEmitter.Emit(returnType, isOutput: !client) is { } schema)
        {
            result.Append("                ResultSchema = ").Append(schema).AppendLine(",");
        }

        result.Append("                Documentation = new ").Append(OperationMetadata).Append('(')
            .Append(Literal(AttributeValue(method, EndpointNameAttribute) ?? method.Name)).Append(", ")
            .Append(Literal(AttributeValue(method, EndpointSummaryAttribute) ?? Summary(method))).AppendLine(") },");
    }

    private static void AppendParameter(StringBuilder result, IParameterSymbol parameter, bool client)
    {
        var payload = HubMethodPayload.StreamItem(parameter.Type, out var stream);
        result.Append("                new ").Append(HubMetadataNames.Documentation).Append("HubParameterDescription(")
            .Append(Literal(parameter.Name)).Append(", typeof(").Append(HubMethodPayload.TypeName(payload))
            .Append("), ").Append(Literal(stream))
            .Append(", allowImplicitServices: ").Append(Literal(parameter.GetAttributes().Length == 0)).Append(')');
        if (HubPayloadSchemaEmitter.Emit(payload, isOutput: client) is { } schema)
        {
            result.Append(" { Schema = ").Append(schema).Append(" }");
        }

        result.AppendLine(",");
    }

    private static IEnumerable<AttributeData> MethodAttributes(IMethodSymbol method)
    {
        for (var current = method; current is not null; current = current.OverriddenMethod)
        {
            foreach (var attribute in current.GetAttributes())
            {
                yield return attribute;
            }
        }
    }

    private static string AttributeName(AttributeData attribute) => attribute.AttributeConstructor?.ContainingType.ToDisplayString() ?? string.Empty;

    private static string? AttributeValue(IMethodSymbol method, string attributeName)
    {
        var attribute = method.GetAttributes().FirstOrDefault(item => AttributeName(item) == attributeName);
        return attribute?.ConstructorArguments.FirstOrDefault().Value as string;
    }

    private static bool HasMetadata(IMethodSymbol method, string name) =>
        MethodAttributes(method).Any(attribute =>
            attribute.AttributeConstructor?.ContainingType.AllInterfaces.Any(item => item.ToDisplayString() == name) == true);

    private static string? Summary(IMethodSymbol method)
    {
        var xml = method.GetDocumentationCommentXml();
        if (string.IsNullOrWhiteSpace(xml))
        {
            return null;
        }

        var summary = XDocument.Parse(xml).Root!.Element(SummaryElement)?.Value;
        return summary is null ? null : string.Join(" ", summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Literal(string? value) => value is null ? "null" : SymbolDisplay.FormatLiteral(value, true);

    private static string Literal(bool value) => value ? "true" : "false";
}
