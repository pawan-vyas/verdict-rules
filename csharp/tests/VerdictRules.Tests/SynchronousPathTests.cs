using Xunit;

namespace VerdictRules.Tests;

/// <summary>
/// Proves the shipped rules evaluate the shipped sub-rules under them without
/// a task per layer when every predicate completes synchronously, and that
/// this changes nothing observable: the same results, the same faulted or
/// cancelled task for a throw, and the same results again when a predicate
/// really suspends.
/// </summary>
public class SynchronousPathTests
{
    /// <summary>One completed predicate task, shared, so a measurement counts only what the rules allocate.</summary>
    private static readonly Task<PredicateOutcome> Yes = Task.FromResult(new PredicateOutcome(true));

    /// <summary>A rule whose predicate returns the shared completed task.</summary>
    private static FunctionRule<int> Ready(string name) => new(name, (_, _) => Yes);

    /// <summary>A rule whose predicate suspends before reporting <paramref name="passes"/>.</summary>
    private static FunctionRule<int> Suspending(string name, bool passes) =>
        new(name, async (_, _) =>
        {
            await Task.Yield();
            return new PredicateOutcome(passes, $"{name} detail");
        });

    /// <summary>A rule whose predicate reports <paramref name="passes"/> at once.</summary>
    private static FunctionRule<int> Immediate(string name, bool passes) =>
        new(name, (_, _) => Task.FromResult(new PredicateOutcome(passes, $"{name} detail")));

    /// <summary>The same tree of every shipped composite over leaves built by <paramref name="leaf"/>.</summary>
    private static IRule<int> Tree(Func<string, bool, FunctionRule<int>> leaf) =>
        new AndRule<int>("all", [
            new OrRule<int>("any", [leaf("a", false), leaf("b", true)]),
            new NotRule<int>("not", leaf("c", false)),
            new AndRule<int>("inner", [leaf("d", true), leaf("e", false), leaf("f", true)]),
        ]);

    /// <summary>Everything a result carries, recursively, as one comparable string.</summary>
    private static string Shape(RuleResult result) =>
        $"{result.RuleName}:{result.Passed}:{result.Detail}:[{string.Join(",", result.DecidedByIndices)}]"
        + $"({string.Join(";", result.SubResults.Select(Shape))})";

    /// <summary>Bytes the current thread allocates while <paramref name="evaluate"/> runs, averaged over many runs.</summary>
    private static async Task<double> BytesPerRunAsync(Func<Task<RuleResult>> evaluate)
    {
        const int Runs = 1000;
        for (var warm = 0; warm < Runs; warm++)
        {
            await evaluate();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var run = 0; run < Runs; run++)
        {
            await evaluate();
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / (double)Runs;
    }

    [Fact]
    public async Task ACompositeReachesAShippedLeafWithoutTheLeafsTask()
    {
        var leaf = Ready("leaf");
        var shipped = new AndRule<int>("all", [leaf, leaf, leaf, leaf, leaf]);
        var opaque = new AndRule<int>("all", [.. Enumerable.Repeat<IRule<int>>(new Opaque<int>(leaf), 5)]);

        Assert.Equal(Shape(await opaque.EvaluateAsync(0)), Shape(await shipped.EvaluateAsync(0)));
        var throughValuePath = await BytesPerRunAsync(() => shipped.EvaluateAsync(0));
        var throughTasks = await BytesPerRunAsync(() => opaque.EvaluateAsync(0));

        // The opaque wrapper hands back the leaf's public task, so the only
        // difference is the five tasks the value path does not allocate.
        Assert.True(throughValuePath < throughTasks, $"value path {throughValuePath} B, tasks {throughTasks} B");
    }

    [Fact]
    public async Task ACompositeReachesASynchronousRuleWithoutTheRulesTask()
    {
        var leaf = new SyncFunctionRule<int>("leaf", _ => new PredicateOutcome(true));
        var shipped = new AndRule<int>("all", [leaf, leaf, leaf, leaf, leaf]);
        var opaque = new AndRule<int>("all", [.. Enumerable.Repeat<IRule<int>>(new Opaque<int>(leaf), 5)]);

        Assert.Equal(Shape(await opaque.EvaluateAsync(0)), Shape(await shipped.EvaluateAsync(0)));
        var throughValuePath = await BytesPerRunAsync(() => shipped.EvaluateAsync(0));
        var throughTasks = await BytesPerRunAsync(() => opaque.EvaluateAsync(0));

        // The opaque wrapper hands back the synchronous rule's public task, so
        // the only difference is the five tasks the value path does not allocate.
        Assert.True(throughValuePath < throughTasks, $"value path {throughValuePath} B, tasks {throughTasks} B");
    }

    [Fact]
    public async Task ANegationReachesAShippedRuleWithoutItsTask()
    {
        var leaf = Ready("leaf");
        var shipped = new NotRule<int>("not", new OrRule<int>("any", [leaf]));
        var opaque = new NotRule<int>("not", new Opaque<int>(new OrRule<int>("any", [leaf])));

        Assert.Equal(Shape(await opaque.EvaluateAsync(0)), Shape(await shipped.EvaluateAsync(0)));
        var throughValuePath = await BytesPerRunAsync(() => shipped.EvaluateAsync(0));
        var throughTasks = await BytesPerRunAsync(() => opaque.EvaluateAsync(0));

        Assert.True(throughValuePath < throughTasks, $"value path {throughValuePath} B, tasks {throughTasks} B");
    }

    [Fact]
    public async Task SuspendingAndImmediatePredicatesProduceTheSameResult()
    {
        var immediate = await Tree(Immediate).EvaluateAsync(0);
        var suspending = await Tree(Suspending).EvaluateAsync(0);

        Assert.Equal(Shape(immediate), Shape(suspending));
        Assert.False(immediate.Passed);
        Assert.Equal(["e"], immediate.GetFailingLeaves().Select(leaf => leaf.RuleName));
    }

    [Fact]
    public async Task TheDictionaryRulesNestTheSameWayAsTheGenericOnes()
    {
        IRule tree = new AndRule("all", [
            new OrRule("any", [Rules.Fail("a"), Rules.Pass("b")]),
            new NotRule("not", Rules.Fail("c")),
            new AndRule("inner", [Rules.Pass("d"), Rules.Fail("e", detail: "e detail")]),
        ]);

        var result = await tree.EvaluateAsync(Rules.Empty);

        Assert.Equal(
            "all:False::[2](any:True::[1](a:False::[]();b:True::[]());not:True::[0](c:False::[]());"
            + "inner:False::[1](d:True::[]();e:False:e detail:[]()))",
            Shape(result));
    }

    [Fact]
    public async Task APredicateThrowingSynchronouslyFaultsTheReturnedTaskAtEveryLayer()
    {
        var thrower = new FunctionRule<int>("throws", (_, _) => throw new InvalidOperationException("boom"));
        IRule<int>[] rules =
        [
            thrower,
            new NotRule<int>("not", thrower),
            new AndRule<int>("all", [Ready("first"), thrower]),
            new OrRule<int>("any", [new NotRule<int>("not", Ready("first")), thrower]),
        ];

        foreach (var rule in rules)
        {
            var task = rule.EvaluateAsync(0);
            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => task);
            Assert.Equal("boom", thrown.Message);
            Assert.True(task.IsFaulted, rule.Name);
        }
    }

    [Fact]
    public async Task APredicateReturningAFaultedTaskFaultsTheComposite()
    {
        var faulted = new FunctionRule<int>(
            "faulted", (_, _) => Task.FromException<PredicateOutcome>(new InvalidOperationException("faulted")));

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new AndRule<int>("all", [new NotRule<int>("not", faulted)]).EvaluateAsync(0));

        Assert.Equal("faulted", thrown.Message);
    }

    [Fact]
    public async Task AnAlreadyCancelledTokenCancelsTheReturnedTaskAtEveryLayer()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var log = new List<string>();
        var counted = new FunctionRule<int>("counted", (_, _) =>
        {
            log.Add("counted");
            return Yes;
        });
        IRule<int>[] rules =
        [
            counted,
            new NotRule<int>("not", counted),
            new AndRule<int>("all", [counted]),
            new OrRule<int>("any", [counted]),
        ];

        foreach (var rule in rules)
        {
            var task = rule.EvaluateAsync(0, cancelled.Token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            Assert.True(task.IsCanceled, rule.Name);
        }

        Assert.Empty(log);
    }

    [Fact]
    public async Task ATokenCancelledByAnEarlierSubRuleStopsBeforeTheNextOne()
    {
        using var source = new CancellationTokenSource();
        var log = new List<string>();
        var cancelling = new FunctionRule<int>("cancelling", (_, _) =>
        {
            log.Add("cancelling");
            source.Cancel();
            return Yes;
        });
        var next = new FunctionRule<int>("next", (_, _) =>
        {
            log.Add("next");
            return Yes;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new AndRule<int>("all", [new NotRule<int>("not", new NotRule<int>("inner", cancelling)), next])
                .EvaluateAsync(0, source.Token));

        Assert.Equal(["cancelling"], log);
    }

    /// <summary>A rule defined outside this package that forwards to another rule's public method.</summary>
    private sealed class Opaque<TContext>(IRule<TContext> inner) : IRule<TContext>
    {
        public string Name => inner.Name;

        public string? Group => inner.Group;

        public Task<RuleResult> EvaluateAsync(TContext context, CancellationToken cancellationToken = default) =>
            inner.EvaluateAsync(context, cancellationToken);
    }
}
