using VerdictRules;
using Xunit;

namespace GraduationVerdict.Tests;

/// <summary>
/// The shared fixture a second time, through the synchronous build: every
/// verdict the fixture states holds, and every result -- the composite, every
/// run mode, every lookup -- equals the asynchronous build's, field by field.
/// The asynchronous build is pinned to every fixture field elsewhere in this
/// suite, so equality pins the synchronous one to the same values.
/// </summary>
public class SynchronousBuildTests
{
    private static string Shape(RuleResult r) =>
        $"{r.RuleName}:{r.Passed}:{r.Detail}:[{string.Join(",", r.DecidedByIndices)}]({string.Join(";", r.SubResults.Select(Shape))})";

    private static string RunShape(RunResult run) => $"{run.Passed}|{string.Join("|", run.Results.Select(Shape))}";

    private static async Task AssertSameAsync(IReadOnlyList<SubjectPolicy> policies, int minimum, IReadOnlyDictionary<string, object?> student)
    {
        var (engine, graduates) = GraduationCheck.BuildGraduationCheck(policies, minimum);
        var (syncEngine, syncGraduates) = SyncGraduationCheck.BuildGraduationCheck(policies, minimum);

        Assert.Equal(Shape(await graduates.EvaluateAsync(student)), Shape(syncGraduates.Evaluate(student)));
        Assert.Equal(Shape(await graduates.EvaluateAsync(student)), Shape(await syncGraduates.EvaluateAsync(student)));
        Assert.Equal(RunShape(await engine.RunAllAsync(student)), RunShape(syncEngine.RunAll(student)));
        Assert.Equal(engine.RuleNames, syncEngine.RuleNames);
        Assert.Equal(engine.GroupNames, syncEngine.GroupNames);
        foreach (var group in engine.GroupNames)
        {
            Assert.Equal(RunShape(await engine.RunGroupAsync(group, student)), RunShape(syncEngine.RunGroup(group, student)));
        }
        foreach (var name in engine.RuleNames)
        {
            Assert.Equal(Shape(await engine.RunNamedAsync(name, student)), Shape(syncEngine.RunNamed(name, student)));
        }
        Assert.Null(syncEngine.TryRunGroup("no_such_group", student));
        Assert.Null(syncEngine.TryRunNamed("NO_SUCH_RULE", student));
        Assert.Throws<KeyNotFoundException>(() => syncEngine.RunGroup("no_such_group", student));
        Assert.Throws<KeyNotFoundException>(() => syncEngine.RunNamed("NO_SUCH_RULE", student));
    }

    public static IEnumerable<object[]> StudentIds() => SharedFixture.Students.Keys.Select(id => new object[] { id });

    public static IEnumerable<object[]> CaseNames() =>
        SharedFixture.EdgeCases.EnumerateObject().Select(p => new object[] { p.Name });

    [Theory]
    [MemberData(nameof(StudentIds))]
    public async Task EveryStudentMatchesTheFixtureAndTheAsyncBuild(string studentId)
    {
        var record = SharedFixture.Students[studentId];
        var (policies, minimum) = SharedFixture.Curriculum;

        var result = SyncGraduationCheck.BuildGraduationCheck(policies, minimum).Graduates.Evaluate(record.Context);

        Assert.Equal(record.Expected.GetProperty("passed").GetBoolean(), result.Passed);
        Assert.Equal(record.Expected.GetProperty("rules_evaluated").GetInt32(), result.SubResults.Count);
        Assert.Equal(
            record.Expected.GetProperty("leaves").EnumerateArray().Select(e => e.GetString()),
            result.GetLeaves().Select(l => l.RuleName));
        await AssertSameAsync(policies, minimum, record.Context);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task EveryEdgeCaseMatchesTheFixtureAndTheAsyncBuild(string caseName)
    {
        var testCase = SharedFixture.EdgeCases.GetProperty(caseName);
        var (policies, minimum) = GraduationCheck.CurriculumFromJson(testCase.GetProperty("curriculum"));
        var student = GraduationCheck.ContextFromJson(testCase.GetProperty("student"));

        var result = SyncGraduationCheck.BuildGraduationCheck(policies, minimum).Graduates.Evaluate(student);

        Assert.Equal(testCase.GetProperty("expected").GetProperty("passed").GetBoolean(), result.Passed);
        await AssertSameAsync(policies, minimum, student);
    }

    [Fact]
    public void AnUnknownSubjectTypeThrows()
    {
        Assert.Throws<ArgumentException>(() =>
            SyncGraduationCheck.RuleForSubject(SharedFixture.Policy("MATH101") with { SubjectType = "portfolio" }));
    }

    [Fact]
    public async Task TheSynchronousAtLeastNRulesAsyncFormMatchesAndReportsCancellation()
    {
        var rule = new SyncAtLeastNRule("two", [new SyncFunctionRule("a", _ => new PredicateOutcome(true))], 1);
        var empty = new Dictionary<string, object?>();

        Assert.Equal(Shape(rule.Evaluate(empty)), Shape(await rule.EvaluateAsync(empty)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rule.EvaluateAsync(empty, new CancellationToken(canceled: true)));
    }
}
