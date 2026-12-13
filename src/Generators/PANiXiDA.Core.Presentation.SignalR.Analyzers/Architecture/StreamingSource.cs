using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Presentation.SignalR.Analyzers.Architecture;

internal sealed class StreamingSource(string? projectDirectory)
{
    private const string MissingDirectory = "requires the project directory (MSBuild ProjectDir) to verify its streaming layout.";
    private const string MissingDeclaration = "must have a matching source declaration in the project.";
    private const string SourceExtension = ".cs";
    private const string GeneratedExtension = ".g.cs";
    private const string IntermediateFolder = "obj";
    private const string OutputFolder = "bin";
    private readonly string? _root = string.IsNullOrWhiteSpace(projectDirectory) ? null : Normalize(projectDirectory!).TrimEnd('/') + "/";

    internal void Check(SymbolAnalysisContext context, INamedTypeSymbol type, string folder)
    {
        if (_root is null)
        {
            Report(context, type, type.Locations[0], MissingDirectory);
            return;
        }

        var expectedDirectory = _root + folder + "/";
        var found = false;
        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            var path = Normalize(reference.SyntaxTree.FilePath);
            if (!IsSource(path, _root) || type.IsFileLocal || reference.GetSyntax(context.CancellationToken) is not BaseTypeDeclarationSyntax declaration)
            {
                continue;
            }

            found = true;
            if (!string.Equals(path.Substring(0, path.LastIndexOf('/') + 1), expectedDirectory, StringComparison.OrdinalIgnoreCase))
            {
                Report(context, type, declaration.Identifier.GetLocation(), $"must be declared in '{folder}' relative to the project.");
            }
        }

        if (!found)
        {
            Report(context, type, type.Locations[0], MissingDeclaration);
        }
    }

    private static bool IsSource(string path, string root)
    {
        if (!path.EndsWith(SourceExtension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var inProject = path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        if (!inProject && IsGeneratedHint(path))
        {
            return false;
        }

        var relative = inProject ? path.Substring(root.Length) : path;
        return !relative.Split('/').Any(segment => string.Equals(segment, IntermediateFolder, StringComparison.OrdinalIgnoreCase)
            || string.Equals(segment, OutputFolder, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsGeneratedHint(string path) =>
        !path.StartsWith("/", StringComparison.Ordinal) && !path.Contains(':')
        && path.EndsWith(GeneratedExtension, StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path) => path.Replace('\\', '/');

    private static void Report(SymbolAnalysisContext context, INamedTypeSymbol type, Location location, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(StreamingLayoutAnalyzer.Rule, location, type, message));
}
