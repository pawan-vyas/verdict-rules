using Xunit;

namespace VerdictRules.Tests;

public class SyncRulesEngineTests
{
    private static SyncRulesEngine<int> Engine(List<string> log) => new([
        SyncRules.Counting("a", true, log, "core"),
        SyncRules.Counting("b", false, log, "core"),
        SyncRules.Counting("c", true, log, "elective"),
        SyncRules.Counting("d", true, log),
    ]);

    [Fact]
    public void RunAllEvaluatesEveryRuleInOrderAndNeverShortCircuits()
    {
        var log = new List<string>();

        var run = Engine(log).RunAll(0);

        Assert.False(run.Passed);
        Assert.Equal(["a", "b", "c", "d"], log);
        Assert.Equal(["a", "b", "c", "d"], run.Results.Select(r => r.RuleName));
    }

    [Fact]
    public void RunAllOverNoRulesPassesVacuously()
    {
        var run = new SyncRulesEngine<int>([]).RunAll(0);

        Assert.True(run.Passed);
        Assert.Empty(run.Results);
    }

    [Fact]
    public void TryRunNamedReportsAPresentButFailingRuleAndNullForAnAbsentOne()
    {
        var log = new List<string>();
        var engine = Engine(log);

        var failing = engine.TryRunNamed("b", 0);

        Assert.NotNull(failing);
        Assert.False(failing.Passed);
        Assert.Null(engine.TryRunNamed("missing", 0));
        Assert.Equal(["b"], log);
    }

    [Fact]
    public void RunNamedReturnsTheResultOrThrowsForAnUnknownName()
    {
        var engine = Engine([]);

        Assert.True(engine.RunNamed("a", 0).Passed);
        var error = Assert.Throws<KeyNotFoundException>(() => engine.RunNamed("missing", 0));
        Assert.Equal("No rule named 'missing' in this engine", error.Message);
    }

    [Fact]
    public void TryRunGroupRunsEveryRuleInTheGroupAndNullForAnAbsentGroup()
    {
        var log = new List<string>();
        var engine = Engine(log);

        var core = engine.TryRunGroup("core", 0);

        Assert.NotNull(core);
        Assert.False(core.Passed);
        Assert.Equal(["a", "b"], log);
        Assert.Null(engine.TryRunGroup("missing", 0));
        Assert.Null(engine.TryRunGroup("", 0));
    }

    [Fact]
    public void RunGroupReturnsTheResultOrThrowsForAnUnknownGroup()
    {
        var engine = Engine([]);

        Assert.True(engine.RunGroup("elective", 0).Passed);
        var error = Assert.Throws<KeyNotFoundException>(() => engine.RunGroup("missing", 0));
        Assert.Equal("No rules in group 'missing' in this engine", error.Message);
    }

    [Fact]
    public void AnEmptyCompositeInAGroupStillPassesVacuously()
    {
        var engine = new SyncRulesEngine<int>([new SyncAndRule<int>("empty", [], "g")]);

        Assert.True(engine.RunGroup("g", 0).Passed);
    }

    [Fact]
    public void ARulesThrowPropagatesFromEveryRunMode()
    {
        var error = new InvalidOperationException("boom");
        var engine = new SyncRulesEngine<int>([new SyncAndRule<int>("all", [SyncRules.Throwing("broken", error, [])], "g")]);

        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => engine.RunAll(0)));
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => engine.RunNamed("all", 0)));
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => engine.RunGroup("g", 0)));
    }

    [Fact]
    public void NamesAndGroupsAreSnapshotsTakenAtConstruction()
    {
        var rules = new List<ISyncRule<int>> { SyncRules.Counting("a", true, [], "g") };
        var engine = new SyncRulesEngine<int>(rules);

        rules.Add(SyncRules.Counting("b", false, [], "h"));

        Assert.Equal(["a"], engine.RuleNames);
        Assert.Equal(["g"], engine.GroupNames);
        Assert.True(engine.RunAll(0).Passed);
    }

    [Fact]
    public void ToStringAndDebuggerDisplayCountRulesAndGroups()
    {
        var engine = Engine([]);

        Assert.Equal("SyncRulesEngine — 4 rule(s), 2 group(s)", engine.ToString());
        Assert.Equal(engine.ToString(), DebuggerDisplayReflection.Of(engine));
    }

    [Fact]
    public void TheDictionaryContextTwinForwardsEveryMember()
    {
        IReadOnlyDictionary<string, object?> context = new Dictionary<string, object?> { ["ok"] = true };
        var engine = new SyncRulesEngine([
            new SyncFunctionRule("yes", c => new PredicateOutcome((bool)c["ok"]!), "g"),
            new SyncFunctionRule("no", c => new PredicateOutcome(!(bool)c["ok"]!)),
        ]);

        Assert.Equal(["yes", "no"], engine.RuleNames);
        Assert.Equal(["g"], engine.GroupNames);
        Assert.False(engine.RunAll(context).Passed);
        Assert.True(engine.RunNamed("yes", context).Passed);
        Assert.False(engine.TryRunNamed("no", context)!.Passed);
        Assert.Null(engine.TryRunNamed("missing", context));
        Assert.True(engine.RunGroup("g", context).Passed);
        Assert.Null(engine.TryRunGroup("missing", context));
        Assert.Throws<KeyNotFoundException>(() => engine.RunGroup("missing", context));
        Assert.Equal("SyncRulesEngine — 2 rule(s), 1 group(s)", engine.ToString());
        Assert.Equal(engine.ToString(), DebuggerDisplayReflection.Of(engine));
    }
}
