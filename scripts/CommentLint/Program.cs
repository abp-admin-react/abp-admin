using System.Text.Json;
using Microsoft.CodeAnalysis.Text;

if (args is ["--self-test"])
{
    SelfTest.Run();
    return 0;
}

if (args is not [var root, var manifest])
{
    Console.Error.WriteLine("Usage: CommentLint <root> <paths.json> | --self-test");
    return 2;
}

var files = JsonSerializer.Deserialize<string[]>(File.ReadAllText(manifest))
    ?? throw new InvalidDataException("Expected an array of relative source paths.");
var errors = 0;
foreach (var path in files)
{
    var text = SourceText.From(File.ReadAllText(Path.Join(root, path)));
    foreach (var span in CommentPolicy.Violations(text))
    {
        var point = text.Lines.GetLinePosition(span.Start);
        Console.Error.WriteLine($"{path}({point.Line + 1},{point.Character + 1}): error ZC001: Remove the comment or document a public API or external constraint.");
        errors++;
    }
}

Console.WriteLine($"C# comment lint: {files.Length} files, {errors} errors.");
return errors == 0 ? 0 : 1;
