using VerdictRules;

namespace GraduationVerdict;

/// <summary>
/// The synchronous <see cref="AtLeastNRule"/>: the same evaluator, through
/// <see cref="SequentialEvaluator{TContext}.Evaluate"/>.
/// </summary>
/// <remarks>
/// Both forms agree, as every synchronous rule's must: <see cref="EvaluateAsync"/>
/// returns what <see cref="Evaluate"/> returns, as a completed task, and never
/// throws at the call.
/// </remarks>
public sealed class SyncAtLeastNRule(string name, IReadOnlyList<ISyncRule> rules, int minimum, string? group = null) : ISyncRule
{
    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public string? Group { get; } = group;

    /// <summary>How many sub-rules must pass.</summary>
    public int Minimum { get; } = minimum;

    private readonly SequentialEvaluator<IReadOnlyDictionary<string, object?>> _evaluator = AtLeastNRule.Evaluator(minimum);

    /// <inheritdoc />
    public RuleResult Evaluate(IReadOnlyDictionary<string, object?> context)
    {
        var result = _evaluator.Evaluate(Name, rules, context);
        var passedCount = result.SubResults.Count(r => r.Passed);
        return new RuleResult(
            result.RuleName,
            result.Passed,
            $"{passedCount} of {rules.Count} passed, needed {Minimum}",
            result.Data,
            result.SubResults,
            result.DecidedByIndices);
    }

    /// <inheritdoc />
    public Task<RuleResult> EvaluateAsync(IReadOnlyDictionary<string, object?> context, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<RuleResult>(cancellationToken);
        }

        try
        {
            return Task.FromResult(Evaluate(context));
        }
        catch (Exception error)
        {
            return Task.FromException<RuleResult>(error);
        }
    }
}
