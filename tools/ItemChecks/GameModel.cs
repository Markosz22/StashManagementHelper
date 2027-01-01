using System.Diagnostics;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace ItemChecks;

internal static class GameModel
{
    // Ask the plugin project for its actual compile references, including transitive IL2CPP types.
    public static CSharpCompilation Load()
    {
        var output = Path.GetFullPath("tools/ItemChecks/obj/references.json");
        using var process = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList =
            {
                "msbuild", "src/StashManagementHelper/StashManagementHelper.csproj", "-nologo", "-v:q", "-t:ResolveReferences",
                "-p:Configuration=Release", "-getItem:ReferencePath,Compile", "-getProperty:DefineConstants",
                $"-getResultOutputFile:{output}"
            },
            UseShellExecute = false
        })!;
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Cannot resolve plugin references. Restore the plugin first.");

        using var result = JsonDocument.Parse(File.ReadAllText(output));
        var root = result.RootElement;
        var references = root.GetProperty("Items").GetProperty("ReferencePath").EnumerateArray()
            .Select(item => MetadataReference.CreateFromFile(item.GetProperty("FullPath").GetString()!));
        var symbols = root.GetProperty("Properties").GetProperty("DefineConstants").GetString()!.Split(';');
        var syntax = root.GetProperty("Items").GetProperty("Compile").EnumerateArray()
            .Select(item => item.GetProperty("FullPath").GetString()!)
            .Where(path => Path.GetFileName(path).StartsWith("ItemTypes", StringComparison.Ordinal))
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path),
                new CSharpParseOptions(preprocessorSymbols: symbols), path));
        return CSharpCompilation.Create("ItemChecks", syntax, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.All));
    }

    public static (List<ItemClass> Classes, List<Rule> Rules, string[] Categories) Read(CSharpCompilation compilation)
    {
        var item = compilation.GetTypeByMetadataName("EFT.InventoryLogic.Item")
            ?? throw new InvalidDataException("Missing or ambiguous EFT.InventoryLogic.Item reference.");
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count != 0)
            throw new InvalidDataException(string.Join("\n", errors));

        var classes = new List<ItemClass>();
        foreach (var type in AllTypes(item.ContainingAssembly.GlobalNamespace))
        {
            if (type.TypeKind != TypeKind.Class || !Inherits(type, item))
                continue;
            classes.Add(new ItemClass(Name(type), Name(type.BaseType!)));
        }
        if (classes.Count == 0)
            throw new InvalidDataException("No item subclasses found.");

        var catalog = compilation.GetTypeByMetadataName("StashManagementHelper.SortingStrategy.ItemTypes")!;
        var categories = catalog.GetTypeMembers("ItemType").Single().GetMembers()
            .OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name).ToArray();
        var field = (VariableDeclaratorSyntax)catalog.GetMembers("Matchers").Single().DeclaringSyntaxReferences.Single().GetSyntax();
        var model = compilation.GetSemanticModel(field.SyntaxTree);
        var rules = new List<Rule>();
        if (field.Initializer?.Value is not CollectionExpressionSyntax collection)
            throw new InvalidDataException("Expected a collection of item matchers.");
        foreach (var element in collection.Elements)
        {
            if (element is not ExpressionElementSyntax { Expression: TupleExpressionSyntax tuple } ||
                model.GetSymbolInfo(tuple.Arguments[0].Expression).Symbol is not IFieldSymbol { HasConstantValue: true } category ||
                tuple.Arguments[1].Expression is not SimpleLambdaExpressionSyntax lambda)
                throw new InvalidDataException($"Unsupported matcher: {element}");

            // Bind names semantically (including aliases) and reject any non-type condition.
            var types = model.GetOperation(lambda.Body) switch
            {
                IIsTypeOperation { ValueOperand: IParameterReferenceOperation, IsNegated: false } test => [test.TypeOperand],
                IIsPatternOperation { Value: IParameterReferenceOperation } test => PatternTypes(test.Pattern),
                _ => throw new InvalidDataException($"Unsupported matcher: {element}")
            };
            foreach (var type in types)
            {
                if (!Inherits(type, item))
                    throw new InvalidDataException($"Expected an EFT item subclass: {type}");
                rules.Add(new Rule(Name(type), category.Name));
            }
        }
        return (classes, rules, categories);
    }

    private static IEnumerable<ITypeSymbol> PatternTypes(IPatternOperation pattern) => pattern switch
    {
        ITypePatternOperation type => [type.MatchedType],
        IBinaryPatternOperation { OperatorKind: BinaryOperatorKind.Or } alternatives =>
            PatternTypes(alternatives.LeftPattern).Concat(PatternTypes(alternatives.RightPattern)),
        _ => throw new InvalidDataException($"Unsupported matcher pattern: {pattern.Syntax}")
    };

    private static bool Inherits(ITypeSymbol type, ITypeSymbol item)
    {
        for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
            if (SymbolEqualityComparer.Default.Equals(parent, item))
                return true;
        return false;
    }

    private static string Name(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

    private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceOrTypeSymbol owner)
    {
        if (owner is INamespaceSymbol ns)
            foreach (var child in ns.GetNamespaceMembers())
                foreach (var type in AllTypes(child))
                    yield return type;
        foreach (var type in owner.GetTypeMembers())
        {
            yield return type;
            foreach (var nested in AllTypes(type))
                yield return nested;
        }
    }
}
