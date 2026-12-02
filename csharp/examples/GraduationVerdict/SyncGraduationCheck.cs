using VerdictRules;

namespace GraduationVerdict;

/// <summary>
/// The same graduation verdict as <see cref="GraduationCheck"/>, built from
/// the synchronous rule family.
/// </summary>
/// <remarks>
/// Every check in this example only reads its context, so the whole decision
/// also builds from <see cref="SyncFunctionRule"/>, <see cref="SyncAndRule"/>/
/// <see cref="SyncOrRule"/>, <see cref="SyncAtLeastNRule"/> and
/// <see cref="SyncRulesEngine"/>, evaluated with <c>Evaluate</c> and the
/// engine's synchronous run modes. The test suite runs the shared fixture
/// through both builds and requires identical results.
/// </remarks>
public static class SyncGraduationCheck
{
    /// <summary>One builder per SubjectType, keyed by the value itself.</summary>
    private static readonly Dictionary<string, Func<SubjectPolicy, string, string, ISyncRule>> SubjectRuleBuilders = new()
    {
        ["vocational"] = (policy, sid, group) => new SyncAndRule(
            sid,
            [new SyncFunctionRule($"{sid}:written", Written(policy)), new SyncFunctionRule($"{sid}:practical", Practical(policy))],
            group),
        ["language"] = (policy, sid, group) => policy.ExemptionAllowed
            ? new SyncOrRule(
                sid,
                [new SyncFunctionRule($"{sid}:written", Written(policy)), new SyncFunctionRule($"{sid}:exemption", Exemption(policy))],
                group)
            : new SyncFunctionRule(sid, Written(policy), group),
        ["academic"] = (policy, sid, group) => new SyncFunctionRule(sid, Written(policy), group),
    };

    /// <summary>The synchronous <see cref="GraduationCheck.RuleForSubject"/>: the same shape per subject type.</summary>
    /// <exception cref="ArgumentException">The subject type is unknown.</exception>
    public static ISyncRule RuleForSubject(SubjectPolicy policy)
    {
        if (!SubjectRuleBuilders.TryGetValue(policy.SubjectType, out var builder))
        {
            throw new ArgumentException($"unknown SubjectType '{policy.SubjectType}' for subject '{policy.SubjectId}'", nameof(policy));
        }
        return builder(policy, policy.SubjectId, policy.IsElective ? "elective" : "core");
    }

    /// <summary>The synchronous <see cref="GraduationCheck.BuildGraduationCheck"/>: the same engine and composite.</summary>
    public static (SyncRulesEngine Engine, SyncAndRule Graduates) BuildGraduationCheck(
        IReadOnlyList<SubjectPolicy> policies, int electiveMinimum)
    {
        var subjectRules = policies.Select(RuleForSubject).ToList();
        var graduates = new SyncAndRule("graduates",
        [
            new SyncAndRule("all_core_subjects_pass", [.. subjectRules.Where(r => r.Group == "core")]),
            new SyncAtLeastNRule("elective_requirement", [.. subjectRules.Where(r => r.Group == "elective")], electiveMinimum),
            new SyncFunctionRule("cgpa_met", c => new PredicateOutcome((double)c["cgpa"]! >= (double)c["cgpa_floor"]!)),
            new SyncFunctionRule("attendance_met", c => new PredicateOutcome((double)c["attendance_pct"]! >= (double)c["attendance_floor"]!)),
        ]);
        return (new SyncRulesEngine(subjectRules), graduates);
    }

    private static IReadOnlyDictionary<string, object?> Scores(IReadOnlyDictionary<string, object?> context, SubjectPolicy policy) =>
        (IReadOnlyDictionary<string, object?>)((IReadOnlyDictionary<string, object?>)context["scores"]!)[policy.SubjectId]!;

    private static SyncRulePredicate Written(SubjectPolicy policy) => context =>
    {
        var pct = (double)Scores(context, policy)["written_pct"]!;
        return new PredicateOutcome(pct >= policy.WrittenMinPct, $"{pct} vs {policy.WrittenMinPct}");
    };

    private static SyncRulePredicate Practical(SubjectPolicy policy) => context =>
    {
        var pct = (double)Scores(context, policy)["practical_pct"]!;
        return new PredicateOutcome(pct >= policy.PracticalMinPct, $"{pct} vs {policy.PracticalMinPct}");
    };

    private static SyncRulePredicate Exemption(SubjectPolicy policy) => context =>
        new PredicateOutcome(Scores(context, policy).TryGetValue("has_exemption", out var v) && v is true);
}
