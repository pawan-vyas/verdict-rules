using Xunit;

namespace VerdictRules.Tests;

/// <summary>Synchronous-rule builders shared by the synchronous-rule tests.</summary>
internal static class SyncRules
{
    /// <summary>A synchronous rule that records every evaluation in <paramref name="log"/>.</summary>
    public static SyncFunctionRule<int> Counting(string name, bool passes, List<string> log, string? group = null) =>
        new(name, _ =>
        {
            log.Add(name);
            return new PredicateOutcome(passes, $"{name} detail");
        }, group);

    /// <summary>A synchronous rule whose predicate records itself in <paramref name="log"/>, then throws <paramref name="error"/>.</summary>
    public static SyncFunctionRule<int> Throwing(string name, Exception error, List<string> log) =>
        new(name, _ =>
        {
            log.Add(name);
            throw error;
        });

    /// <summary>Everything a result carries, recursively, as one comparable string.</summary>
    public static string Shape(RuleResult result) =>
        $"{result.RuleName}:{result.Passed}:{result.Detail}:{result.Data}:[{string.Join(",", result.DecidedByIndices)}]"
        + $"({string.Join(";", result.SubResults.Select(Shape))})";
}

public class SyncFunctionRuleTests
{
    [Fact]
    public void EvaluateBuildsTheResultFromThePredicatesOutcome()
    {
        var payload = new object();
        var rule = new SyncFunctionRule<int>("adult", age => new PredicateOutcome(age >= 18, "age check", payload), "eligibility");

        var result = rule.Evaluate(21);

        Assert.Equal("adult", result.RuleName);
        Assert.True(result.Passed);
        Assert.Equal("age check", result.Detail);
        Assert.Same(payload, result.Data);
        Assert.Empty(result.SubResults);
        Assert.Equal("eligibility", rule.Group);
        Assert.False(rule.Evaluate(17).Passed);
    }

    [Fact]
    public async Task EvaluateAsyncReturnsTheSameResultAsACompletedTask()
    {
        var rule = new SyncFunctionRule<int>("adult", age => new PredicateOutcome(age >= 18, "age check"));

        var task = rule.EvaluateAsync(21);

        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(SyncRules.Shape(rule.Evaluate(21)), SyncRules.Shape(await task));
    }

    [Fact]
    public void EvaluateThrowsThePredicatesExceptionUnwrapped()
    {
        var error = new InvalidOperationException("boom");
        var rule = SyncRules.Throwing("broken", error, []);

        var thrown = Assert.Throws<InvalidOperationException>(() => rule.Evaluate(0));

        Assert.Same(error, thrown);
    }

    [Fact]
    public async Task EvaluateAsyncNeverThrowsAtTheCallAndFaultsTheTaskInstead()
    {
        var error = new InvalidOperationException("boom");
        var rule = SyncRules.Throwing("broken", error, []);

        var task = rule.EvaluateAsync(0);

        Assert.True(task.IsFaulted);
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => task));
    }

    [Fact]
    public async Task EvaluateAsyncChecksTheTokenOnceBeforeThePredicateRuns()
    {
        var log = new List<string>();
        var rule = SyncRules.Counting("leaf", true, log);

        var task = rule.EvaluateAsync(0, new CancellationToken(canceled: true));

        Assert.True(task.IsCanceled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Empty(log);
    }

    [Fact]
    public void IsASyncRuleAndARuleButNotAComposite()
    {
        IRule<int> rule = new SyncFunctionRule<int>("leaf", _ => new PredicateOutcome(true));

        Assert.IsAssignableFrom<ISyncRule<int>>(rule);
        Assert.IsNotAssignableFrom<ICompositeRule<int>>(rule);
    }

    [Fact]
    public void ToStringAndDebuggerDisplayNameTheRuleAndItsGroup()
    {
        var plain = new SyncFunctionRule<int>("leaf", _ => new PredicateOutcome(true));
        var grouped = new SyncFunctionRule<int>("leaf", _ => new PredicateOutcome(true), "core");

        Assert.Equal("SyncFunctionRule \"leaf\"", plain.ToString());
        Assert.Equal("SyncFunctionRule \"leaf\" (core)", grouped.ToString());
        Assert.Equal(grouped.ToString(), DebuggerDisplayReflection.Of(grouped));
    }
}

public class SyncAndRuleTests
{
    [Fact]
    public void StopsAtTheFirstFailureAndRunsNothingAfterIt()
    {
        var log = new List<string>();
        var rule = new SyncAndRule<int>("all", [
            SyncRules.Counting("a", true, log),
            SyncRules.Counting("b", false, log),
            SyncRules.Counting("c", true, log),
        ]);

        var result = rule.Evaluate(0);

        Assert.False(result.Passed);
        Assert.Equal(["a", "b"], log);
        Assert.Equal(["a", "b"], result.SubResults.Select(r => r.RuleName));
        Assert.Equal([1], result.DecidedByIndices);
    }

    [Fact]
    public void RunsEverySubRuleWhenAllPassAndEveryOneDecides()
    {
        var log = new List<string>();
        var rule = new SyncAndRule<int>("all", [SyncRules.Counting("a", true, log), SyncRules.Counting("b", true, log)]);

        var result = rule.Evaluate(0);

        Assert.True(result.Passed);
        Assert.Equal(["a", "b"], log);
        Assert.Equal([0, 1], result.DecidedByIndices);
    }

    [Fact]
    public void AFailureOnTheLastSubRuleIsTheOneThatDecides()
    {
        var log = new List<string>();
        var rule = new SyncAndRule<int>("all", [SyncRules.Counting("a", true, log), SyncRules.Counting("b", false, log)]);

        Assert.Equal([1], rule.Evaluate(0).DecidedByIndices);
    }

    [Fact]
    public void EmptyRuleListVacuouslyPassesWithoutEvaluatingAnything()
    {
        var result = new SyncAndRule<int>("all", []).Evaluate(0);

        Assert.True(result.Passed);
        Assert.Empty(result.SubResults);
        Assert.Empty(result.DecidedByIndices);
        Assert.Equal(AndRule<int>.VacuousResult, SyncAndRule<int>.VacuousResult);
        Assert.True(SyncAndRule<int>.VacuousResult);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AThrowingSubRuleStopsEvaluationInBothForms(int position)
    {
        var error = new InvalidOperationException("boom");
        var syncLog = new List<string>();
        var asyncLog = new List<string>();
        SyncAndRule<int> Build(List<string> log) => new("all", [
            .. Enumerable.Range(0, 3).Select(index => index == position
                ? (ISyncRule<int>)SyncRules.Throwing($"r{index}", error, log)
                : SyncRules.Counting($"r{index}", true, log)),
        ]);

        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => Build(syncLog).Evaluate(0)));
        var task = Build(asyncLog).EvaluateAsync(0);
        Assert.True(task.IsFaulted);
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => task));

        var expected = Enumerable.Range(0, position + 1).Select(index => $"r{index}");
        Assert.Equal(expected, syncLog);
        Assert.Equal(expected, asyncLog);
    }

    [Fact]
    public async Task EvaluateAsyncChecksTheTokenOnceBeforeAnySubRuleRuns()
    {
        var log = new List<string>();
        var rule = new SyncAndRule<int>("all", [SyncRules.Counting("a", true, log)]);

        var task = rule.EvaluateAsync(0, new CancellationToken(canceled: true));

        Assert.True(task.IsCanceled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Empty(log);
    }

    [Fact]
    public async Task EvaluateAsyncCompletesOnceWithTheSynchronousResult()
    {
        var rule = new SyncAndRule<int>("all", [SyncRules.Counting("a", true, []), SyncRules.Counting("b", false, [])]);

        var task = rule.EvaluateAsync(0);

        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(SyncRules.Shape(rule.Evaluate(0)), SyncRules.Shape(await task));
    }

    [Fact]
    public void SubRulesAreACopyTakenAtConstruction()
    {
        var a = SyncRules.Counting("a", true, []);
        var passed = new List<ISyncRule<int>> { a };
        var rule = new SyncAndRule<int>("all", passed);

        passed.Add(SyncRules.Counting("b", false, []));

        Assert.Equal([a], rule.SubRules);
        Assert.True(rule.Evaluate(0).Passed);
        Assert.IsAssignableFrom<ICompositeRule<int>>(rule);
    }

    [Fact]
    public void ToStringAndDebuggerDisplayNameTheRuleItsGroupAndItsSize()
    {
        var rule = new SyncAndRule<int>("all", [SyncRules.Counting("a", true, [])], "core");

        Assert.Equal("SyncAndRule \"all\" (core) — 1 sub-rule(s)", rule.ToString());
        Assert.Equal("SyncAndRule \"all\" — 0 sub-rule(s)", new SyncAndRule<int>("all", []).ToString());
        Assert.Equal(rule.ToString(), DebuggerDisplayReflection.Of(rule));
    }
}

public class SyncOrRuleTests
{
    [Fact]
    public void StopsAtTheFirstPassAndRunsNothingAfterIt()
    {
        var log = new List<string>();
        var rule = new SyncOrRule<int>("any", [
            SyncRules.Counting("a", false, log),
            SyncRules.Counting("b", true, log),
            SyncRules.Counting("c", false, log),
        ]);

        var result = rule.Evaluate(0);

        Assert.True(result.Passed);
        Assert.Equal(["a", "b"], log);
        Assert.Equal([1], result.DecidedByIndices);
    }

    [Fact]
    public void RunsEverySubRuleWhenAllFailAndEveryOneDecides()
    {
        var log = new List<string>();
        var rule = new SyncOrRule<int>("any", [SyncRules.Counting("a", false, log), SyncRules.Counting("b", false, log)]);

        var result = rule.Evaluate(0);

        Assert.False(result.Passed);
        Assert.Equal(["a", "b"], log);
        Assert.Equal([0, 1], result.DecidedByIndices);
    }

    [Fact]
    public void EmptyRuleListVacuouslyFailsWithoutEvaluatingAnything()
    {
        var result = new SyncOrRule<int>("any", []).Evaluate(0);

        Assert.False(result.Passed);
        Assert.Empty(result.SubResults);
        Assert.Equal(OrRule<int>.VacuousResult, SyncOrRule<int>.VacuousResult);
        Assert.False(SyncOrRule<int>.VacuousResult);
    }

    [Fact]
    public async Task EvaluateAsyncChecksTheTokenAndOtherwiseReturnsTheSynchronousResult()
    {
        var log = new List<string>();
        var rule = new SyncOrRule<int>("any", [SyncRules.Counting("a", false, log)]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rule.EvaluateAsync(0, new CancellationToken(canceled: true)));
        Assert.Empty(log);
        Assert.Equal(SyncRules.Shape(rule.Evaluate(0)), SyncRules.Shape(await rule.EvaluateAsync(0)));
    }

    [Fact]
    public void SubRulesToStringAndDebuggerDisplay()
    {
        var a = SyncRules.Counting("a", true, []);
        var rule = new SyncOrRule<int>("any", [a], "core");

        Assert.Equal([a], rule.SubRules);
        Assert.Equal("SyncOrRule \"any\" (core) — 1 sub-rule(s)", rule.ToString());
        Assert.Equal("SyncOrRule \"any\" — 0 sub-rule(s)", new SyncOrRule<int>("any", []).ToString());
        Assert.Equal(rule.ToString(), DebuggerDisplayReflection.Of(rule));
    }
}

public class SyncNotRuleTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvertsTheWrappedRuleAndKeepsItAsTheOneDecidingChild(bool innerPasses)
    {
        var log = new List<string>();
        var rule = new SyncNotRule<int>("not", SyncRules.Counting("inner", innerPasses, log));

        var result = rule.Evaluate(0);

        Assert.Equal(!innerPasses, result.Passed);
        Assert.Equal(["inner"], log);
        Assert.Equal("inner", Assert.Single(result.SubResults).RuleName);
        Assert.Equal([0], result.DecidedByIndices);
    }

    [Fact]
    public async Task BothFormsAgreeAndTheAsyncFormChecksTheToken()
    {
        var log = new List<string>();
        var rule = new SyncNotRule<int>("not", SyncRules.Counting("inner", false, log));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rule.EvaluateAsync(0, new CancellationToken(canceled: true)));
        Assert.Empty(log);
        Assert.Equal(SyncRules.Shape(rule.Evaluate(0)), SyncRules.Shape(await rule.EvaluateAsync(0)));
    }

    [Fact]
    public async Task AThrowingInnerRuleThrowsSynchronouslyAndFaultsAsynchronously()
    {
        var error = new InvalidOperationException("boom");
        var rule = new SyncNotRule<int>("not", SyncRules.Throwing("inner", error, []));

        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => rule.Evaluate(0)));
        var task = rule.EvaluateAsync(0);
        Assert.True(task.IsFaulted);
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => task));
    }

    [Fact]
    public void SubRulesToStringAndDebuggerDisplay()
    {
        var inner = SyncRules.Counting("inner", true, []);
        var rule = new SyncNotRule<int>("not", inner, "core");

        Assert.Equal([inner], rule.SubRules);
        Assert.Equal("SyncNotRule \"not\" (core)", rule.ToString());
        Assert.Equal("SyncNotRule \"not\"", new SyncNotRule<int>("not", inner).ToString());
        Assert.Equal(rule.ToString(), DebuggerDisplayReflection.Of(rule));
    }
}

public class SyncEvaluatorTests
{
    /// <summary>Stops once two sub-rules have passed; never decides otherwise.</summary>
    private static bool? TwoPasses(RuleResult latest, IReadOnlyList<RuleResult> soFar, int total) =>
        soFar.Count(r => r.Passed) >= 2 ? true : null;

    [Fact]
    public void SequentialEvaluateStopsWhereTheDeciderStopsAndNamesTheOneThatFlippedIt()
    {
        var log = new List<string>();
        var evaluator = new SequentialEvaluator<int>(TwoPasses, vacuousResult: false);

        var result = evaluator.Evaluate("two", [
            SyncRules.Counting("a", true, log),
            SyncRules.Counting("b", false, log),
            SyncRules.Counting("c", true, log),
            SyncRules.Counting("d", true, log),
        ], 0);

        Assert.True(result.Passed);
        Assert.Equal("two", result.RuleName);
        Assert.Equal(["a", "b", "c"], log);
        Assert.Equal([2], result.DecidedByIndices);
    }

    [Fact]
    public void SequentialEvaluateFallsBackToTheVacuousResultWhenTheDeciderNeverDecides()
    {
        var log = new List<string>();
        var evaluator = new SequentialEvaluator<int>(TwoPasses, vacuousResult: false);

        var result = evaluator.Evaluate("two", [SyncRules.Counting("a", true, log), SyncRules.Counting("b", false, log)], 0);

        Assert.False(result.Passed);
        Assert.Equal(["a", "b"], log);
        Assert.Equal([0, 1], result.DecidedByIndices);
    }

    [Fact]
    public void SequentialEvaluateTakesTheDecidersVerdictOnceEverythingRan()
    {
        var evaluator = new SequentialEvaluator<int>((_, soFar, total) => soFar.Count == total ? true : null, vacuousResult: false);

        var result = evaluator.Evaluate("all-seen", [SyncRules.Counting("a", false, []), SyncRules.Counting("b", false, [])], 0);

        Assert.True(result.Passed);
        Assert.Equal([0, 1], result.DecidedByIndices);
    }

    [Fact]
    public void SequentialEvaluateCallsTheDeciderOnceMoreAfterExhaustionWithTheRealArguments()
    {
        var calls = new List<(string Latest, string SoFar, int Total)>();
        var evaluator = new SequentialEvaluator<int>((latest, soFar, total) =>
        {
            calls.Add((latest.RuleName, string.Join(",", soFar.Select(r => r.RuleName)), total));
            return null;
        }, vacuousResult: false);

        var result = evaluator.Evaluate("e", [SyncRules.Counting("a", true, []), SyncRules.Counting("b", true, []), SyncRules.Counting("c", true, [])], 0);

        Assert.Equal(4, calls.Count);
        Assert.Equal(("c", "a,b,c", 3), calls[^1]);
        Assert.Equal("e", result.RuleName);
        Assert.False(result.Passed);
        Assert.Equal([0, 1, 2], result.DecidedByIndices);
    }

    [Fact]
    public void SequentialEvaluateHonoursAVerdictReachedOnlyOnTheFinalDeciderCall()
    {
        var seen = 0;
        var evaluator = new SequentialEvaluator<int>((_, _, total) => ++seen <= total ? null : true, vacuousResult: false);

        Assert.True(evaluator.Evaluate("e", [SyncRules.Counting("a", true, []), SyncRules.Counting("b", true, [])], 0).Passed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SequentialEvaluateReturnsTheVacuousResultForNoRulesWithoutCallingTheDecider(bool vacuous)
    {
        var calls = 0;
        var evaluator = new SequentialEvaluator<int>((_, _, _) => { calls++; return null; }, vacuous);

        var result = evaluator.Evaluate("none", [], 0);

        Assert.Equal(vacuous, result.Passed);
        Assert.Empty(result.SubResults);
        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(false, new[] { true, false, true }, false, 2, new[] { 1 })]
    [InlineData(false, new[] { true, true }, true, 2, new[] { 0, 1 })]
    [InlineData(true, new[] { false, true, false }, true, 2, new[] { 1 })]
    [InlineData(true, new[] { false, false }, false, 2, new[] { 0, 1 })]
    public void ShortCircuitEvaluateMatchesItsAsyncForm(bool stopOn, bool[] outcomes, bool passed, int ran, int[] decidedBy)
    {
        var log = new List<string>();
        var evaluator = new ShortCircuitEvaluator<int>(stopOn);

        var result = evaluator.Evaluate("x", [.. outcomes.Select((outcome, index) => SyncRules.Counting($"r{index}", outcome, log))], 0);

        Assert.Equal(passed, result.Passed);
        Assert.Equal(ran, log.Count);
        Assert.Equal(decidedBy, result.DecidedByIndices);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShortCircuitEvaluateReturnsNotStopOnForNoRules(bool stopOn)
    {
        var result = new ShortCircuitEvaluator<int>(stopOn).Evaluate("none", [], 0);

        Assert.Equal(!stopOn, result.Passed);
        Assert.Empty(result.DecidedByIndices);
    }

    [Fact]
    public void AnEvaluatorsSynchronousFormLetsAThrowPropagateUnwrapped()
    {
        var error = new InvalidOperationException("boom");
        var log = new List<string>();
        ISyncRule<int>[] rules = [SyncRules.Counting("a", true, log), SyncRules.Throwing("b", error, log), SyncRules.Counting("c", true, log)];

        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => new ShortCircuitEvaluator<int>(false).Evaluate("x", rules, 0)));
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => new SequentialEvaluator<int>(TwoPasses, false).Evaluate("x", rules, 0)));
        Assert.Equal(["a", "b", "a", "b"], log);
    }
}

public class SyncRuleInsideAsyncTreeTests
{
    [Fact]
    public async Task AnAsyncCompositeEvaluatesASyncRuleAndShortCircuitsPastIt()
    {
        var log = new List<string>();
        var tree = new AndRule<int>("mixed", [
            SyncRules.Counting("sync-pass", true, log),
            new FunctionRule<int>("async-fail", (_, _) =>
            {
                log.Add("async-fail");
                return Task.FromResult(new PredicateOutcome(false));
            }),
            SyncRules.Counting("sync-never", true, log),
        ]);

        var result = await tree.EvaluateAsync(0);

        Assert.False(result.Passed);
        Assert.Equal(["sync-pass", "async-fail"], log);
    }

    [Fact]
    public async Task AnAsyncCompositeSurfacesASyncRulesThrowAsAFaultedTask()
    {
        var error = new InvalidOperationException("boom");
        var tree = new OrRule<int>("mixed", [SyncRules.Throwing("broken", error, [])]);

        var task = tree.EvaluateAsync(0);

        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => task));
    }

    [Fact]
    public async Task AnAsyncNegationAndEngineAcceptSyncRules()
    {
        var sync = SyncRules.Counting("leaf", true, [], "core");

        Assert.False((await new NotRule<int>("not", sync).EvaluateAsync(0)).Passed);
        var run = await new RulesEngine<int>([sync]).RunGroupAsync("core", 0);
        Assert.True(run.Passed);
    }

    [Fact]
    public async Task ASyncCompositeEvaluatesInsideAnAsyncComposite()
    {
        var log = new List<string>();
        var inner = new SyncOrRule<int>("inner", [SyncRules.Counting("a", false, log), SyncRules.Counting("b", true, log)]);
        var outer = new AndRule<int>("outer", [inner, new NotRule<int>("not", SyncRules.Counting("c", false, log))]);

        var result = await outer.EvaluateAsync(0);

        Assert.True(result.Passed);
        Assert.Equal(["a", "b", "c"], log);
        Assert.Equal(SyncRules.Shape(inner.Evaluate(0)), SyncRules.Shape(result.SubResults[0]));
    }

    [Fact]
    public async Task AnAsyncCompositeObservesCancellationBeforeASyncRule()
    {
        var log = new List<string>();
        var tree = new AndRule<int>("mixed", [SyncRules.Counting("a", true, log)]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tree.EvaluateAsync(0, new CancellationToken(canceled: true)));
        Assert.Empty(log);
    }
}

public class SyncDictionaryContextTwinTests
{
    private static readonly IReadOnlyDictionary<string, object?> Adult = new Dictionary<string, object?> { ["age"] = 21 };

    private static SyncFunctionRule AgeAtLeast(int minimum, string? group = null) =>
        new($"age>={minimum}", context => new PredicateOutcome((int)context["age"]! >= minimum, $"min {minimum}"), group);

    [Fact]
    public async Task TheLeafTwinEvaluatesInBothForms()
    {
        var rule = AgeAtLeast(18, "core");

        Assert.True(rule.Evaluate(Adult).Passed);
        Assert.Equal("age>=18", rule.Name);
        Assert.Equal("core", rule.Group);
        Assert.Equal(SyncRules.Shape(rule.Evaluate(Adult)), SyncRules.Shape(await rule.EvaluateAsync(Adult)));
        Assert.Equal("SyncFunctionRule \"age>=18\" (core)", rule.ToString());
        Assert.Equal(rule.ToString(), DebuggerDisplayReflection.Of(rule));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rule.EvaluateAsync(Adult, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task TheCompositeTwinsEvaluateInBothFormsAndExposeTheirParts()
    {
        var and = new SyncAndRule("and", [AgeAtLeast(18), AgeAtLeast(30)], "g");
        var or = new SyncOrRule("or", [AgeAtLeast(30), AgeAtLeast(18)], "g");
        var not = new SyncNotRule("not", AgeAtLeast(30), "g");

        Assert.False(and.Evaluate(Adult).Passed);
        Assert.True(or.Evaluate(Adult).Passed);
        Assert.True(not.Evaluate(Adult).Passed);
        foreach (ISyncRule rule in new ISyncRule[] { and, or, not })
        {
            Assert.Equal("g", rule.Group);
            Assert.Equal(SyncRules.Shape(rule.Evaluate(Adult)), SyncRules.Shape(await rule.EvaluateAsync(Adult)));
            Assert.Equal(rule.ToString(), DebuggerDisplayReflection.Of(rule));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rule.EvaluateAsync(Adult, new CancellationToken(canceled: true)));
        }

        Assert.Equal(2, and.SubRules.Count);
        Assert.Equal(2, or.SubRules.Count);
        Assert.Equal("age>=30", Assert.Single(not.SubRules).Name);
        Assert.Equal("SyncAndRule \"and\" (g) — 2 sub-rule(s)", and.ToString());
        Assert.Equal("SyncOrRule \"or\" (g) — 2 sub-rule(s)", or.ToString());
        Assert.Equal("SyncNotRule \"not\" (g)", not.ToString());
    }

    [Fact]
    public async Task TheTwinsFitTheNonGenericAsyncCompositesAndEngine()
    {
        IRule[] rules = [AgeAtLeast(18, "core"), new SyncNotRule("minor", AgeAtLeast(18), "core")];

        var and = await new AndRule("all", rules).EvaluateAsync(Adult);
        var run = await new RulesEngine(rules).RunGroupAsync("core", Adult);

        Assert.False(and.Passed);
        Assert.Equal("minor", Assert.Single(and.GetDecidedBy()).RuleName);
        Assert.Equal(["age>=18", "minor"], run.Results.Select(r => r.RuleName));
    }
}
