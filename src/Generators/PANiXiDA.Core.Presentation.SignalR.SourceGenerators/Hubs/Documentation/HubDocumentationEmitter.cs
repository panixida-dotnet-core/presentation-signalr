using System.Text;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Presentation.SignalR.Shared.Hubs;
using PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation.Schemas;

namespace PANiXiDA.Core.Presentation.SignalR.SourceGenerators.Hubs.Documentation;

internal static class HubDocumentationEmitter
{
    private const string EndpointSummaryAttribute = "Microsoft.AspNetCore.Http.EndpointSummaryAttribute";
    private const string HubMethodNameAttribute = "Microsoft.AspNetCore.SignalR.HubMethodNameAttribute";
    private const string AuthorizeData = "Microsoft.AspNetCore.Authorization.IAuthorizeData";
    private const string ClientTargetPrefix = "client:";
    private const string HubTargetPrefix = "hub:";
    private const string SummaryElement = "summary";
    private const string ContractName = "PANiXiDA.Core.Presentation.SignalR.Hubs.IDocumentedHubEndpoint";

    private const string MethodIndent = HubSourceSyntax.StatementIndent + HubSourceSyntax.Indent;
    private const string MemberIndent = MethodIndent + HubSourceSyntax.Indent;
    private const string RegistrationStart = HubSourceSyntax.StatementIndent + HubMetadataNames.Documentation + "HubDocumentationRegistry.RegisterHub<";
    private const string RegistrationArguments = ">(";
    private const string RegistrationEnd = MethodIndent + "});";
    private const string MethodCreation = MethodIndent + "new " + HubMetadataNames.Documentation + "HubMethodDescription";
    private const string ParameterCreation = "new " + HubMetadataNames.Documentation + "HubParameterDescription";
    private const string ArrayInitializer = "[] {";
    private const string InitializerSeparator = ",";
    private const string ParameterArray = HubSourceSyntax.ArgumentSeparator + ParameterCreation + ArrayInitializer;
    private const string ResultTypeArgument = MethodIndent + "}" + HubSourceSyntax.ArgumentSeparator;
    private const string ClientMethodArgument = HubSourceSyntax.ArgumentSeparator + "isClientMethod: ";
    private const string StreamArgument = HubSourceSyntax.ArgumentSeparator + "isStream: ";
    private const string SummaryArgument = HubSourceSyntax.ArgumentSeparator + "summary: ";
    private const string AuthorizationArgument = HubSourceSyntax.ArgumentSeparator + "requiresAuthorization: ";
    private const string ImplicitServicesArgument = HubSourceSyntax.ArgumentSeparator + "allowImplicitServices: ";
    private const string MethodInitializer = ") {";
    private const string MemberNameAssignment = MemberIndent + "MemberName = ";
    private const string ResultSchemaAssignment = MemberIndent + "ResultSchema = ";
    private const string DocumentationAssignment = MemberIndent + "Documentation = new " + HubSourceSyntax.GlobalPrefix
        + "PANiXiDA.Core.ApiDocumentation.ApiOperationMetadata(";
    private const string MethodEnd = ") },";
    private const string ParameterSchemaStart = " { Schema = ";
    private const string ParameterSchemaEnd = " }";
    private const string NullLiteral = "null";
    private const string TrueLiteral = "true";
    private const string FalseLiteral = "false";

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
                if (AttributeValue(method, HubOperationNames.EndpointNameAttribute) is { } name && string.IsNullOrWhiteSpace(name))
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

            result.AppendLine(RegistrationEnd);
        }

        return result.ToString();
    }

    private static void AppendRegistration(StringBuilder result, INamedTypeSymbol hub)
    {
        result.Append(RegistrationStart).Append(HubMethodPayload.TypeName(hub)).AppendLine(RegistrationArguments)
            .AppendLine(MethodCreation + ArrayInitializer);
    }

    private static string Target(IMethodSymbol method) => MethodAttributes(method).FirstOrDefault(attribute =>
        AttributeName(attribute) == HubMethodNameAttribute)
        ?.ConstructorArguments[0].Value as string ?? method.Name;

    private static void AppendMethod(StringBuilder result, IMethodSymbol method, string target, bool client)
    {
        var returnType = HubMethodPayload.Unwrap(method.ReturnType, out var resultStream);
        var parameters = method.Parameters.Where(parameter => HubMethodPayload.ShouldSerialize(parameter, resultStream, client));
        result.Append(MethodCreation).Append('(').Append(Literal(target)).AppendLine(ParameterArray);
        foreach (var parameter in parameters)
        {
            AppendParameter(result, parameter, client);
        }

        var resultType = returnType is null ? NullLiteral : HubSourceSyntax.TypeOfPrefix + HubMethodPayload.TypeName(returnType) + ')';
        var summary = Summary(method);
        result.Append(ResultTypeArgument).Append(resultType)
            .Append(ClientMethodArgument).Append(Literal(client))
            .Append(StreamArgument).Append(Literal(resultStream))
            .Append(SummaryArgument).Append(Literal(summary))
            .Append(AuthorizationArgument).Append(Literal(HasMetadata(method, AuthorizeData))).AppendLine(MethodInitializer)
            .Append(MemberNameAssignment).Append(Literal(method.Name)).AppendLine(InitializerSeparator);
        if (returnType is not null && HubPayloadSchemaEmitter.Emit(returnType, isOutput: !client) is { } schema)
        {
            result.Append(ResultSchemaAssignment).Append(schema).AppendLine(InitializerSeparator);
        }

        result.Append(DocumentationAssignment)
            .Append(Literal(AttributeValue(method, HubOperationNames.EndpointNameAttribute) ?? method.Name))
            .Append(HubSourceSyntax.ArgumentSeparator)
            .Append(Literal(AttributeValue(method, EndpointSummaryAttribute) ?? summary)).AppendLine(MethodEnd);
    }

    private static void AppendParameter(StringBuilder result, IParameterSymbol parameter, bool client)
    {
        var payload = HubMethodPayload.StreamItem(parameter.Type, out var stream);
        result.Append(MemberIndent + ParameterCreation).Append('(').Append(Literal(parameter.Name))
            .Append(HubSourceSyntax.ArgumentSeparator + HubSourceSyntax.TypeOfPrefix).Append(HubMethodPayload.TypeName(payload)).Append(')')
            .Append(HubSourceSyntax.ArgumentSeparator).Append(Literal(stream))
            .Append(ImplicitServicesArgument).Append(Literal(parameter.GetAttributes().Length == 0)).Append(')');
        if (HubPayloadSchemaEmitter.Emit(payload, isOutput: client) is { } schema)
        {
            result.Append(ParameterSchemaStart).Append(schema).Append(ParameterSchemaEnd);
        }

        result.AppendLine(InitializerSeparator);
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

    private static string Literal(string? value) => value is null ? NullLiteral : SymbolDisplay.FormatLiteral(value, true);

    private static string Literal(bool value) => value ? TrueLiteral : FalseLiteral;
}
