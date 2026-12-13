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
        var root = await context.Document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(token).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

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
            !invocation.Arguments.Any(argument => argument.Parameter?.Name == SummaryParameter &&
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
        if (node is not MethodDeclarationSyntax method || model.GetDeclaredSymbol(method, token) is not { } symbol)
        {
            return null;
        }

        var attribute = symbol.GetAttributes().FirstOrDefault(item =>
            item.AttributeClass?.ContainingAssembly.Name == RoutingAssembly &&
            item.AttributeClass.ToDisplayString() == HubOperationNames.EndpointNameAttribute);
        if (attribute?.ConstructorArguments.FirstOrDefault().Value is not string name || !string.IsNullOrWhiteSpace(name) ||
            attribute.ApplicationSyntaxReference?.GetSyntax(token) is not AttributeSyntax { Parent: AttributeListSyntax list } syntax ||
            list.Parent != method)
        {
            return null;
        }

        if (list.ContainsDiagnostics ||
            list.DescendantTrivia(list.Span).Any(trivia => !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
        {
            return null;
        }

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
        return updated is null ? null : document.WithSyntaxRoot(updated);
    }
}
