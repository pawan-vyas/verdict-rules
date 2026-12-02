using System.Diagnostics;

namespace VerdictRules;

/// <summary>
/// Stops at the first sub-rule whose own <see cref="RuleResult.Passed"/>
/// equals <see langword="stopOn"/> -- the shape <see cref="AndRule{TContext}"/>
/// and <see cref="OrRule{TContext}"/> both are.
/// </summary>
/// <remarks>
/// Wraps <see cref="SequentialEvaluator{TContext}"/> internally; a caller
/// never needs to know that type exists unless it needs more than this
/// covers (a running-history-dependent decision, which this type's own
/// <c>decider</c> cannot express -- compose <see cref="SequentialEvaluator{TContext}"/>
/// directly for that instead).
/// </remarks>
/// <typeparam name="TContext">The context type every sub-rule shares.</typeparam>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public sealed class ShortCircuitEvaluator<TContext>
{
    /// <summary>What <see cref="EvaluateAsync"/> was constructed to stop on, kept for display only.</summary>
    private readonly bool _stopOn;

    /// <summary>The <see cref="SequentialEvaluator{TContext}"/> this type composes rather than reimplements.</summary>
    private readonly SequentialEvaluator<TContext> _inner;

    /// <param name="stopOn">
    /// The <see cref="RuleResult.Passed"/> value that ends evaluation early.
    /// The empty-list result (<c>!stopOn</c>) is not a second, independently-set
    /// argument -- it is the same fact the exhaustion case already computes,
    /// so stating it twice could only ever agree or silently contradict it.
    /// </param>
    public ShortCircuitEvaluator(bool stopOn)
    {
        _stopOn = stopOn;
        _inner = new SequentialEvaluator<TContext>(
            decider: (latest, soFar, total) =>
            {
                if (latest.Passed == stopOn)
                {
                    return stopOn;
                }

                return soFar.Count == total ? !stopOn : null;
            },
            vacuousResult: !stopOn);
    }

    /// <inheritdoc cref="SequentialEvaluator{TContext}.EvaluateAsync" />
    /// <remarks>
    /// Same result <see cref="SequentialEvaluator{TContext}.EvaluateAsync"/>
    /// would produce, except <see cref="RuleResult.GetDecidedBy"/> is recomputed
    /// here rather than trusting that type's own generic rule. That generic
    /// rule can't distinguish "found the trigger, which happened to be the
    /// last item evaluated" from "genuinely exhausted every item without ever
    /// finding it" using count alone -- a composite failing on its own *last*
    /// sub-rule has <c>SubResults.Count == rules.Count</c> exactly like a
    /// genuine full pass does. This type's own <c>stopOn</c> is the one extra
    /// fact that tells them apart.
    /// </remarks>
    public async Task<RuleResult> EvaluateAsync(
        string name, IReadOnlyList<IRule<TContext>> rules, TContext context, CancellationToken cancellationToken = default) =>
        await EvaluateValueAsync(name, rules, context, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// <see cref="EvaluateAsync"/> as a <see cref="ValueTask{TResult}"/> that is
    /// already complete when every sub-rule completes synchronously; the
    /// result is built once, from the inner evaluator's steps.
    /// </summary>
    /// <param name="name">The name attributed to the returned <see cref="RuleResult"/>.</param>
    /// <param name="rules">Sub-rules, evaluated in this order.</param>
    /// <param name="context">Forwarded to every sub-rule as-is.</param>
    /// <param name="cancellationToken">Checked exactly as <see cref="EvaluateAsync"/> documents.</param>
    /// <returns>The same result <see cref="EvaluateAsync"/> returns.</returns>
    internal async ValueTask<RuleResult> EvaluateValueAsync(
        string name, IReadOnlyList<IRule<TContext>> rules, TContext context, CancellationToken cancellationToken)
    {
        var steps = await _inner.EvaluateStepsAsync(rules, context, cancellationToken).ConfigureAwait(false);
        return BuildResult(name, steps);
    }

    /// <inheritdoc cref="SequentialEvaluator{TContext}.Evaluate" />
    /// <remarks>
    /// The synchronous form of <see cref="EvaluateAsync"/>: the same result,
    /// with <see cref="RuleResult.GetDecidedBy"/> recomputed from
    /// <c>stopOn</c> by the same builder. Takes no
    /// <see cref="CancellationToken"/>, and an exception from a sub-rule
    /// propagates from this call unwrapped.
    /// </remarks>
    public RuleResult Evaluate(string name, IReadOnlyList<ISyncRule<TContext>> rules, TContext context) =>
        BuildResult(name, _inner.EvaluateSteps(rules, context));

    /// <summary>The result both forms return through, built once from the steps.</summary>
    /// <param name="name">The name attributed to the returned <see cref="RuleResult"/>.</param>
    /// <param name="steps">What the inner loop produced.</param>
    /// <returns>The composite's result.</returns>
    private RuleResult BuildResult(string name, Steps steps)
    {
        var total = steps.Results.Count;
        var triggered = total > 0 && steps.Results[total - 1].Passed == _stopOn;
        IReadOnlyList<int> decidedByIndices = triggered
            ? [total - 1]                       // the trigger was found -- regardless of position
            : DecidingIndices.All(total);       // exhausted without ever finding it (or vacuous) -- every evaluated child explains it
        return new RuleResult(name, steps.Passed, subResults: steps.Results, decidedByIndices: decidedByIndices);
    }

    /// <inheritdoc />
    public override string ToString() => $"ShortCircuitEvaluator<{typeof(TContext).Name}> (stopOn: {_stopOn})";

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}
