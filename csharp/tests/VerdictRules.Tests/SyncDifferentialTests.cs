using Xunit;

namespace VerdictRules.Tests;

/// <summary>
/// Builds the same tree twice over the same predicates -- once from the
/// synchronous family, once from <see cref="FunctionRule{TContext}"/> and the
/// asynchronous composites with each predicate made asynchronous -- and
/// requires equal results and the same evaluation order for every
/// combination of leaf outcomes, in every form.
/// </summary>
public class SyncDifferentialTests
{
    /// <summary>How many leaves the tree has; every bit pattern of this width is one context.</summary>
    private const int Leaves = 7;

    /// <summary>The predicate for leaf <paramref name="index"/>: passes when that bit of the context is set.</summary>
    private static SyncRulePredicate<int> Bit(int index, List<string> log) => mask =>
    {
        log.Add($"leaf{index}");
        return new PredicateOutcome((mask & (1 << index)) != 0, $"bit {index}", index);
    };

    /// <summary>Passes once two sub-rules have passed; fails once that is out of reach.</summary>
    private static bool? AtLeastTwo(RuleResult latest, IReadOnlyList<RuleResult> soFar, int total)
    {
        var passed = soFar.Count(r => r.Passed);
        return passed >= 2 ? true : passed + (total - soFar.Count) < 2 ? false : null;
    }

    /// <summary>The synchronous tree: every synchronous composite, and a custom one over the sequential evaluator.</summary>
    private static ISyncRule<int> SyncTree(List<string> log)
    {
        ISyncRule<int> Leaf(int index) => new SyncFunctionRule<int>($"leaf{index}", Bit(index, log));
        return new SyncAndRule<int>("all", [
            new SyncOrRule<int>("any", [Leaf(0), Leaf(1)]),
            new SyncNotRule<int>("not", Leaf(2)),
            new SyncAtLeastTwo("two", [Leaf(3), Leaf(4), Leaf(5)]),
            new SyncOrRule<int>("empty-or", []),
            Leaf(6),
        ]);
    }

    /// <summary>The same tree from the asynchronous family, over the same predicates made asynchronous.</summary>
    private static IRule<int> AsyncTree(List<string> log)
    {
        IRule<int> Leaf(int index)
        {
            var predicate = Bit(index, log);
            return new FunctionRule<int>($"leaf{index}", (mask, _) => Task.FromResult(predicate(mask)));
        }

        return new AndRule<int>("all", [
            new OrRule<int>("any", [Leaf(0), Leaf(1)]),
            new NotRule<int>("not", Leaf(2)),
            new AsyncAtLeastTwo("two", [Leaf(3), Leaf(4), Leaf(5)]),
            new OrRule<int>("empty-or", []),
            Leaf(6),
        ]);
    }

    public static TheoryData<int> EveryContext()
    {
        var data = new TheoryData<int>();
        for (var mask = 0; mask < 1 << Leaves; mask++)
        {
            data.Add(mask);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryContext))]
    public async Task EveryFormReturnsTheSameResultInTheSameOrder(int mask)
    {
        var syncLog = new List<string>();
        var syncAsyncLog = new List<string>();
        var asyncLog = new List<string>();

        var sync = SyncTree(syncLog).Evaluate(mask);
        var syncAsync = await SyncTree(syncAsyncLog).EvaluateAsync(mask);
        var async = await AsyncTree(asyncLog).EvaluateAsync(mask);

        Assert.Equal(SyncRules.Shape(async), SyncRules.Shape(sync));
        Assert.Equal(SyncRules.Shape(async), SyncRules.Shape(syncAsync));
        Assert.Equal(asyncLog, syncLog);
        Assert.Equal(asyncLog, syncAsyncLog);
    }

    [Theory]
    [MemberData(nameof(EveryContext))]
    public async Task TheEnginesReturnTheSameRunResults(int mask)
    {
        var syncEngine = new SyncRulesEngine<int>([
            new SyncFunctionRule<int>("a", Bit(0, []), "g"),
            new SyncNotRule<int>("b", new SyncFunctionRule<int>("b-inner", Bit(1, [])), "g"),
            new SyncFunctionRule<int>("c", Bit(2, [])),
        ]);
        var asyncEngine = new RulesEngine<int>([
            new FunctionRule<int>("a", (m, _) => Task.FromResult(Bit(0, [])(m)), "g"),
            new NotRule<int>("b", new FunctionRule<int>("b-inner", (m, _) => Task.FromResult(Bit(1, [])(m))), "g"),
            new FunctionRule<int>("c", (m, _) => Task.FromResult(Bit(2, [])(m))),
        ]);

        static string RunShape(RunResult run) => $"{run.Passed}|{string.Join("|", run.Results.Select(SyncRules.Shape))}";

        Assert.Equal(RunShape(await asyncEngine.RunAllAsync(mask)), RunShape(syncEngine.RunAll(mask)));
        Assert.Equal(RunShape(await asyncEngine.RunGroupAsync("g", mask)), RunShape(syncEngine.RunGroup("g", mask)));
        Assert.Equal(SyncRules.Shape(await asyncEngine.RunNamedAsync("b", mask)), SyncRules.Shape(syncEngine.RunNamed("b", mask)));
    }

    /// <summary>A consumer's own synchronous composite over the sequential evaluator's synchronous member.</summary>
    private sealed class SyncAtLeastTwo(string name, IReadOnlyList<ISyncRule<int>> rules) : ISyncRule<int>
    {
        private static readonly SequentialEvaluator<int> Evaluator = new(AtLeastTwo, vacuousResult: false);

        public string Name { get; } = name;

        public string? Group => null;

        public RuleResult Evaluate(int context) => Evaluator.Evaluate(Name, rules, context);

        public Task<RuleResult> EvaluateAsync(int context, CancellationToken cancellationToken = default) =>
            Task.FromResult(Evaluate(context));
    }

    /// <summary>The same composite over the sequential evaluator's asynchronous member.</summary>
    private sealed class AsyncAtLeastTwo(string name, IReadOnlyList<IRule<int>> rules) : IRule<int>
    {
        private static readonly SequentialEvaluator<int> Evaluator = new(AtLeastTwo, vacuousResult: false);

        public string Name { get; } = name;

        public string? Group => null;

        public Task<RuleResult> EvaluateAsync(int context, CancellationToken cancellationToken = default) =>
            Evaluator.EvaluateAsync(Name, rules, context, cancellationToken);
    }
}
