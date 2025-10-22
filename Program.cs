using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

// See https://aka.ms/new-console-template for more information
Console.WriteLine("Hello, World!");

if (args.Length == 0)
{
    Console.WriteLine("Usage: dotnet run -- <path-to-project-directory>");
    return;
}

string projectDir = args[0];
if (!Directory.Exists(projectDir))
{
    Console.WriteLine($"Directory not found: {projectDir}");
    return;
}

var csFiles = Directory.GetFiles(projectDir, "*.cs", SearchOption.AllDirectories);
var sb = new StringBuilder();
sb.AppendLine($"# API Documentation for {projectDir}\n");

foreach (var file in csFiles)
{
    var code = File.ReadAllText(file);
    var tree = CSharpSyntaxTree.ParseText(code);
    var root = tree.GetRoot();
    var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>();
    foreach (var cls in classes)
    {
        if (!cls.Modifiers.Any(m => m.Text == "public")) continue;
        var className = cls.Identifier.Text;
        var routeAttr = cls.AttributeLists.SelectMany(a => a.Attributes)
            .FirstOrDefault(a => a.Name.ToString().Contains("Route"));
        string classRoute = routeAttr != null && routeAttr.ArgumentList != null && routeAttr.ArgumentList.Arguments.Count > 0
            ? routeAttr.ArgumentList.Arguments[0].ToString().Trim('"')
            : "";
        // Generate a default summary for the controller if no XML doc exists
        string classSummary = "";
        var classTrivia = cls.GetLeadingTrivia().Select(i => i.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().FirstOrDefault();
        // Helper to clean XML doc content
        string CleanXmlDoc(string xmlContent)
        {
            if (string.IsNullOrWhiteSpace(xmlContent)) return "";
            // Remove ///, <summary>, </summary>, <remarks>, </remarks>, and trim whitespace
            return Regex.Replace(xmlContent, @"///|<.*?>", "").Trim();
        }
        if (classTrivia != null)
        {
            classSummary = CleanXmlDoc(classTrivia.Content.OfType<XmlElementSyntax>().FirstOrDefault(e => e.StartTag.Name.LocalName.Text == "summary")?.Content.ToString());
        }
        else
        {
            classSummary = $"Controller for {className.Replace("Controller", "").ToLower()}-related endpoints.";
        }
        sb.AppendLine($"## {className}");
        if (!string.IsNullOrWhiteSpace(classSummary)) sb.AppendLine($"> **Summary:** {classSummary}");
        var methods = cls.Members.OfType<MethodDeclarationSyntax>().Where(m => m.Modifiers.Any(mod => mod.Text == "public"));
        foreach (var method in methods)
        {
            var httpAttr = method.AttributeLists.SelectMany(a => a.Attributes)
                .FirstOrDefault(a => a.Name.ToString().StartsWith("Http"));
            string httpVerb = httpAttr != null ? Regex.Match(httpAttr.Name.ToString(), "Http(\\w+)").Groups[1].Value.ToUpper() : "GET";
            string methodRoute = httpAttr != null && httpAttr.ArgumentList != null && httpAttr.ArgumentList.Arguments.Count > 0
                ? httpAttr.ArgumentList.Arguments[0].ToString().Trim('"')
                : "";
            string endpointPath = classRoute.Replace("[controller]", className.Replace("Controller", "")).TrimEnd('/') + (string.IsNullOrEmpty(methodRoute) ? "" : "/" + methodRoute);
            // Summary and description from XML doc comments (if present), otherwise generate
            string summary = "";
            string description = "";
            var trivia = method.GetLeadingTrivia().Select(i => i.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().FirstOrDefault();
            if (trivia != null)
            {
                summary = CleanXmlDoc(trivia.Content.OfType<XmlElementSyntax>().FirstOrDefault(e => e.StartTag.Name.LocalName.Text == "summary")?.Content.ToString());
                description = CleanXmlDoc(trivia.Content.OfType<XmlElementSyntax>().FirstOrDefault(e => e.StartTag.Name.LocalName.Text == "remarks")?.Content.ToString());
            }
            else
            {
                // Generate a default summary based on method name and parameters
                var paramList = string.Join(", ", method.ParameterList.Parameters.Select(p => p.Type + " " + p.Identifier));
                summary = $"{httpVerb} {endpointPath} - {method.Identifier.Text}({paramList})";
                if (method.ParameterList.Parameters.Count > 0)
                {
                    description = "Parameters: " + string.Join(", ", method.ParameterList.Parameters.Select(p => p.Identifier.Text + ": " + p.Type));
                }
                else
                {
                    description = "No parameters.";
                }
                description += $" Returns: {method.ReturnType}";
            }
            sb.AppendLine($"### `{httpVerb} /{endpointPath}`");
            if (!string.IsNullOrWhiteSpace(summary)) sb.AppendLine($"> **Summary:** {summary}");
            if (!string.IsNullOrWhiteSpace(description)) sb.AppendLine($"> **Description:** {description}");
            // Sample curl
            var parameters = method.ParameterList.Parameters;
            string curl = $"curl -X {httpVerb} http://localhost:5000/{endpointPath}";
            if (httpVerb == "POST" || httpVerb == "PUT")
            {
                var bodyParam = parameters.FirstOrDefault(p => p.AttributeLists.Any(a => a.Attributes.Any(attr => attr.Name.ToString().Contains("FromBody"))));
                if (bodyParam != null)
                {
                    curl += $" -H 'Content-Type: application/json' -d '{{\"{bodyParam.Identifier.Text}\": <value>}}'";
                }
            }
            sb.AppendLine("```");
            sb.AppendLine(curl);
            sb.AppendLine("```");
            sb.AppendLine();
        }
        sb.AppendLine();
    }
}
File.WriteAllText("ApiDocs.md", sb.ToString());
Console.WriteLine("Markdown API documentation generated: ApiDocs.md");

// Add XML doc comments to public classes and methods if missing
foreach (var file in csFiles)
{
    var code = File.ReadAllText(file);
    var tree = CSharpSyntaxTree.ParseText(code);
    var root = tree.GetRoot();
    var rewriter = new XmlDocCommentRewriter();
    var newRoot = rewriter.Visit(root);
    if (rewriter.Changed)
    {
        File.WriteAllText(file, newRoot.NormalizeWhitespace().ToFullString());
        Console.WriteLine($"Added XML doc comments to: {file}");
    }
}

// Helper class to add XML doc comments
class XmlDocCommentRewriter : CSharpSyntaxRewriter
{
    public bool Changed { get; private set; } = false;
    public override SyntaxNode VisitClassDeclaration(ClassDeclarationSyntax node)
    {
        if (!node.Modifiers.Any(m => m.Text == "public")) return base.VisitClassDeclaration(node);
        if (!HasXmlDoc(node))
        {
            var doc = SyntaxFactory.DocumentationCommentTrivia(SyntaxKind.SingleLineDocumentationCommentTrivia)
                .AddContent(SyntaxFactory.XmlText("/// <summary>\n/// TODO: Add summary for class.\n/// </summary>\n"));
            node = node.WithLeadingTrivia(SyntaxFactory.Trivia(doc));
            Changed = true;
        }
        return base.VisitClassDeclaration(node);
    }
    public override SyntaxNode VisitMethodDeclaration(MethodDeclarationSyntax node)
    {
        if (!node.Modifiers.Any(m => m.Text == "public")) return base.VisitMethodDeclaration(node);
        if (!HasXmlDoc(node))
        {
            var doc = SyntaxFactory.DocumentationCommentTrivia(SyntaxKind.SingleLineDocumentationCommentTrivia)
                .AddContent(SyntaxFactory.XmlText("/// <summary>\n/// TODO: Add summary for method.\n/// </summary>\n"));
            node = node.WithLeadingTrivia(SyntaxFactory.Trivia(doc));
            Changed = true;
        }
        return base.VisitMethodDeclaration(node);
    }
    private bool HasXmlDoc(SyntaxNode node)
    {
        return node.GetLeadingTrivia().Any(t => t.GetStructure() is DocumentationCommentTriviaSyntax);
    }
}
