using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace VerdictRules.Tests;

/// <summary>
/// Compiles small programs against this package and requires the compiler to
/// reject every shape that would let a synchronous evaluation meet an
/// asynchronous rule, and to accept the shapes the synchronous family allows.
/// </summary>
public class SyncTypeCheckTests
{
    /// <summary>Every assembly the running test host loaded from the platform, plus this package.</summary>
    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path)),
        MetadataReference.CreateFromFile(typeof(ISyncRule<>).GetTypeInfo().Assembly.Location),
    ];

    /// <summary>The error codes the compiler reports for <paramref name="body"/>, placed inside a method.</summary>
    private static string[] ErrorsFor(string body)
    {
        var source = $$"""
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using VerdictRules;

            public static class Sample
            {
                public static async Task Run()
                {
                    var asyncLeaf = new FunctionRule<int>("async", (n, ct) => Task.FromResult(new PredicateOutcome(n > 0)));
                    var syncLeaf = new SyncFunctionRule<int>("sync", n => new PredicateOutcome(n > 0));
                    await Task.CompletedTask;
                    {{body}}
                }
            }
            """;
        var compilation = CSharpCompilation.Create(
            "SyncTypeCheckSample",
            [CSharpSyntaxTree.ParseText(source)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return [.. compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Id)
            .Distinct()];
    }

    [Theory]
    [InlineData("new SyncFunctionRule<int>(\"x\", async n => new PredicateOutcome(n > 0));")]
    [InlineData("new SyncFunctionRule<int>(\"x\", n => Task.FromResult(new PredicateOutcome(n > 0)));")]
    [InlineData("new SyncAndRule<int>(\"x\", [syncLeaf, asyncLeaf]);")]
    [InlineData("new SyncOrRule<int>(\"x\", new IRule<int>[] { syncLeaf });")]
    [InlineData("new SyncNotRule<int>(\"x\", asyncLeaf);")]
    [InlineData("new ShortCircuitEvaluator<int>(false).Evaluate(\"x\", new IRule<int>[] { syncLeaf }, 0);")]
    [InlineData("new SequentialEvaluator<int>((l, s, t) => null, true).Evaluate(\"x\", [asyncLeaf], 0);")]
    [InlineData("new SyncRulesEngine<int>([asyncLeaf]);")]
    [InlineData("ISyncRule<int> rule = asyncLeaf;")]
    [InlineData("new SyncAndRule<int>(\"x\", [new AndRule<int>(\"y\", [syncLeaf])]);")]
    [InlineData("new SyncAndRule(\"x\", [new FunctionRule(\"y\", (c, ct) => Task.FromResult(new PredicateOutcome(true)))]);")]
    [InlineData("new SyncFunctionRule<int>(\"x\", n => n > 0);")]
    public void TheCompilerRejectsAnAsynchronousRuleOrPredicateInASynchronousPosition(string body)
    {
        Assert.NotEmpty(ErrorsFor(body));
    }

    [Theory]
    [InlineData("RuleResult result = new SyncAndRule<int>(\"x\", [syncLeaf, new SyncNotRule<int>(\"n\", syncLeaf)]).Evaluate(1);")]
    [InlineData("var mixed = await new AndRule<int>(\"x\", [syncLeaf, asyncLeaf]).EvaluateAsync(1);")]
    [InlineData("var leaves = new List<SyncFunctionRule<int>> { syncLeaf }; RuleResult result = new ShortCircuitEvaluator<int>(false).Evaluate(\"x\", leaves, 1);")]
    [InlineData("RunResult run = new SyncRulesEngine<int>([syncLeaf]).RunAll(1);")]
    [InlineData("IRule<int> asAsync = syncLeaf; var engine = new RulesEngine<int>([asAsync, asyncLeaf]);")]
    [InlineData("RuleResult result = new SyncAndRule(\"x\", [new SyncFunctionRule(\"y\", c => new PredicateOutcome(true))]).Evaluate(new Dictionary<string, object?>());")]
    public void TheCompilerAcceptsTheShapesTheSynchronousFamilyAllows(string body)
    {
        Assert.Empty(ErrorsFor(body));
    }
}
