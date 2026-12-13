using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Presentation.SignalR.Shared.Hubs;

namespace PANiXiDA.Core.Presentation.SignalR.CodeFixes.Hubs;

/// <summary>Restores inherited display names without changing SignalR method targets.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(HubOperationNameCodeFixProvider)), System.Composition.Shared]
public sealed class HubOperationNameCodeFixProvider : CodeFixProvider
{
    private const string InheritTitle = "Inherit the operation name and keep the summary";
    private const string RemoveTitle = "Remove empty EndpointName and use the method name";
    private const string SummaryParameter = "summary";
    private const string RoutingAssembly = "Microsoft.AspNetCore.Routing";

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        [HubDiagnosticIds.BlankNameOverride, HubDiagnosticIds.InvalidOperationName];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var token = context.CancellationToken;
        var model = await context.Document.GetSemanticModelAsync(token).ConfigureAwait(false);
        if (model is null)
        {
            return;
        }

        var root = await model.SyntaxTree.GetRootAsync(token).ConfigureAwait(false);
        var node = root.FindNode(context.Span, getInnermostNodeForTie: true);
        var id = context.Diagnostics[0].Id;
        var updated = id switch
        {
            HubDiagnosticIds.BlankNameOverride => InheritName(context.Document, root, model, node, token),
            HubDiagnosticIds.InvalidOperationName => RemoveEmptyAttribute(context.Document, root, model, node, token),
            _ => null
        };

        if (updated is not null)
        {
            var title = id == HubDiagnosticIds.BlankNameOverride ? InheritTitle : RemoveTitle;
            context.RegisterCodeFix(CodeAction.Create(title, _ => Task.FromResult(updated), id),
                context.Diagnostics);
        }
    }

    private static Document? InheritName(Document document, SyntaxNode root, SemanticModel model, SyntaxNode node, CancellationToken token)
    {
        if (node is not LiteralExpressionSyntax literal ||
            node.FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { } call ||
            model.GetOperation(call, token) is not IInvocationOperation invocation)
        {
            return null;
        }

        if (HubOperationNames.FindBlankOverride(invocation)?.Value.Syntax != literal ||
            !HubOperationNames.ArgumentsFor(invocation, SummaryParameter).Any(argument =>
                argument.Value.ConstantValue is { HasValue: true, Value: string }))
        {
            return null;
        }

        var inherited = SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression).WithTriviaFrom(literal);
        var replacement = call.ReplaceNode(literal, inherited);
        var original = model.GetSymbolInfo(call, token).Symbol;
        var rebound = model.GetSpeculativeSymbolInfo(call.SpanStart, replacement, SpeculativeBindingOption.BindAsExpression).Symbol;
        return original is not null && SymbolEqualityComparer.Default.Equals(original, rebound)
            ? document.WithSyntaxRoot(root.ReplaceNode(literal, inherited))
            : null;
    }

    private static Document? RemoveEmptyAttribute(Document document, SyntaxNode root, SemanticModel model, SyntaxNode node, CancellationToken token)
    {
        if (node is not MethodDeclarationSyntax method)
        {
            return null;
        }

        foreach (var list in method.AttributeLists)
        {
            if (list.Target is { } target && !target.Identifier.IsKind(SyntaxKind.MethodKeyword) ||
                list.ContainsDiagnostics || list.DescendantTrivia(list.Span).Any(trivia =>
                    !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
            {
                continue;
            }

            var attribute = list.Attributes.FirstOrDefault(item => IsBlankEndpointName(item, model, token));
            if (attribute is not null)
            {
                return RemoveAttribute(document, root, list, attribute, token);
            }
        }

        return null;
    }

    private static bool IsBlankEndpointName(AttributeSyntax attribute, SemanticModel model, CancellationToken token)
    {
        if (attribute.ArgumentList is not { Arguments.Count: 1 } arguments ||
            model.GetSymbolInfo(attribute, token).Symbol is not IMethodSymbol constructor ||
            constructor.ContainingAssembly.Name != RoutingAssembly ||
            constructor.ContainingType.ToDisplayString() != HubOperationNames.EndpointNameAttribute)
        {
            return false;
        }

        var value = model.GetConstantValue(arguments.Arguments[0].Expression, token);
        return value is { HasValue: true, Value: string name } && string.IsNullOrWhiteSpace(name);
    }

    private static Document RemoveAttribute(Document document, SyntaxNode root, AttributeListSyntax list, AttributeSyntax syntax, CancellationToken token)
    {
        if (list.Attributes.Count == 1)
        {
            var text = root.SyntaxTree.GetText(token);
            var line = text.Lines.GetLineFromPosition(list.SpanStart);
            if (line.ToString().Trim() == list.ToString())
            {
                return document.WithText(text.WithChanges(new TextChange(line.SpanIncludingLineBreak, string.Empty)));
            }
        }

        var updated = root.RemoveNode(list.Attributes.Count == 1 ? list : syntax, SyntaxRemoveOptions.KeepExteriorTrivia);
        return document.WithSyntaxRoot(updated!);
    }
}
