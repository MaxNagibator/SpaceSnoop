using System.Text.RegularExpressions;
using KeepShell.Testing.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SpaceSnoop.Wpf.Tests;

public sealed partial class LanguageNeutralCodeTests
{
    [Test]
    public void Код_приложения_не_ветвится_по_конкретному_языку()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "SpaceSnoop.sln")))
            root = root.Parent;
        Assert.That(root, Is.Not.Null, "Не найден корень SpaceSnoop.");

        var violations = new List<string>();
        foreach (var project in new[] { "SpaceSnoop.Core", "SpaceSnoop.Wpf", "classic/SpaceSnoop" })
        {
            foreach (var file in ProjectFiles.Enumerate(Path.Combine(root!.FullName, project), "*.cs"))
            {
                var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
                foreach (var node in syntax.GetRoot().DescendantNodes().Where(IsLanguageComparison))
                {
                    var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    violations.Add($"{Path.GetRelativePath(root.FullName, file)}:{line}: {node}");
                }
            }
        }

        Assert.That(violations, Is.Empty, () => string.Join(Environment.NewLine, violations));
    }

    private static bool IsLanguageComparison(SyntaxNode node)
    {
        var comparison = node.IsKind(SyntaxKind.EqualsExpression) || node.IsKind(SyntaxKind.NotEqualsExpression) ||
            node is IsPatternExpressionSyntax or SwitchLabelSyntax or SwitchExpressionArmSyntax ||
            node is InvocationExpressionSyntax invocation &&
            invocation.Expression.GetLastToken().ValueText is "Equals" or "StartsWith" or "EndsWith" or "Compare" or "CompareOrdinal";
        if (!comparison)
            return false;

        var context = node switch
        {
            SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax expression } => expression.GoverningExpression,
            SwitchLabelSyntax { Parent.Parent: SwitchStatementSyntax statement } => statement.Expression,
            _ => node,
        };
        var usesCulture = context.DescendantTokens().Any(token =>
            token.ValueText is "TwoLetterISOLanguageName" or "IetfLanguageTag" or "CultureInfo" or "AppLanguage" ||
            token.ValueText.EndsWith("Culture", StringComparison.OrdinalIgnoreCase) ||
            token.ValueText.EndsWith("Language", StringComparison.OrdinalIgnoreCase));
        return node.DescendantNodes().OfType<LiteralExpressionSyntax>().Any(literal =>
            literal.IsKind(SyntaxKind.StringLiteralExpression) &&
            (literal.Token.ValueText.ToLowerInvariant() is "ru" or "ru-ru" or "en" or "en-us" ||
             usesCulture && CultureTag().IsMatch(literal.Token.ValueText)));
    }

    [GeneratedRegex(@"^[a-zA-Z]{2,3}(?:-[a-zA-Z0-9]{1,8})*$")]
    private static partial Regex CultureTag();
}
