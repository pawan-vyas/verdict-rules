using System.Diagnostics;

namespace VerdictRules;

/// <summary>
/// Evaluates a list of sub-rules sequentially against one context, letting
/// <see cref="StepDecider"/> choose when to stop.
/// </summary>
/// <remarks>
/// Composable -- hold one as a field and delegate to it, the same way
/// <see cref="FunctionRule{TContext}"/> holds a predicate. This is the one
/// true sequential, cancellation-checked, <see cref="RuleResult.SubResults"/>-
/// correct implementation in this package; <see cref="ShortCircuitEvaluator{TContext}"/>
/// is built on top of it rather than reimplementing it, and a custom
/// composite should do the same rather than hand-rolling its own loop.
/// </remarks>
/// <typeparam name="TContext">The context type every sub-rule shares.</typeparam>
/// <param name="decider">Called once per sub-rule evaluated; see <see cref="StepDecider"/>.</param>
/// <param name="vacuousResult">
/// What to return, without evaluating anything, when the sub-rule list is
/// empty. Independent of <paramref name="decider"/> -- not every decider's
/// own exhaustion behavior generalizes to the zero-iteration case (a fixed
/// threshold like "at least N" does not derive this from any single fact
/// the decider closes over).
/// </param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public sealed class SequentialEvaluator<TContext>(StepDecider decider, bool vacuousResult)
{
    /// <summary>
    /// Evaluates every rule in <paramref name="rules"/>, in order, against
    /// <paramref name="context"/>, stopping as soon as this evaluator's own
    /// <see cref="StepDecider"/> returns a non-null verdict.
    /// </summary>
    /// <param name="name">The name attributed to the returned <see cref="RuleResult"/>.</param>
    /// <param name="rules">Sub-rules, evaluated in this order.</param>
    /// <param name="context">Forwarded to every sub-rule as-is.</param>
    /// <param name="cancellationToken">
    /// Checked before anything runs -- including when <paramref name="rules"/>
    /// is empty, so an already-cancelled token never returns the vacuous
    /// result silently -- and again before every sub-rule, so cancellation
    /// raised mid-run stops before the next one starts.
    /// </param>
    /// <returns>
    /// A <see cref="RuleResult"/> named <paramref name="name"/>, whose
    /// <see cref="RuleResult.SubResults"/> is exactly the sub-results actually
    /// produced -- every one of them when <paramref name="rules"/> is
    /// exhausted without an early stop, or every one up to and including the
    /// sub-result that triggered an early stop. <see cref="RuleResult.GetDecidedBy"/>
    /// is the generic default: just the sub-result that flipped the verdict
    /// when the decision landed before exhaustion, or every evaluated
    /// sub-result when it only landed once everything was seen.
    /// </returns>
    public async Task<RuleResult> EvaluateAsync(
        string name, IReadOnlyList<IRule<TContext>> rules, TContext context, CancellationToken cancellationToken = default)
    {
        var steps = await EvaluateStepsAsync(rules, context, cancellationToken).ConfigureAwait(false);
        return BuildResult(name, steps, rules.Count);
    }

    /// <summary>
    /// Evaluates every synchronous rule in <paramref name="rules"/>, in order,
    /// against <paramref name="context"/>, stopping as soon as this evaluator's
    /// own <see cref="StepDecider"/> returns a non-null verdict -- and returns
    /// at once.
    /// </summary>
    /// <remarks>
    /// The synchronous form of <see cref="EvaluateAsync"/>: the same result,
    /// order, short-circuit and vacuous result, from the same decider and the
    /// same result builder. Takes no <see cref="CancellationToken"/>, and an
    /// exception from a sub-rule propagates from this call unwrapped.
    /// </remarks>
    /// <param name="name">The name attributed to the returned <see cref="RuleResult"/>.</param>
    /// <param name="rules">Synchronous sub-rules, evaluated in this order.</param>
    /// <param name="context">Forwarded to every sub-rule as-is.</param>
    /// <returns>The result <see cref="EvaluateAsync"/> returns for the same rules and context.</returns>
    public RuleResult Evaluate(string name, IReadOnlyList<ISyncRule<TContext>> rules, TContext context) =>
        BuildResult(name, EvaluateSteps(rules, context), rules.Count);

    /// <summary>
    /// The result both forms return through, built once from the steps.
    /// </summary>
    /// <param name="name">The name attributed to the returned <see cref="RuleResult"/>.</param>
    /// <param name="steps">What the loop produced.</param>
    /// <param name="total">How many sub-rules there were.</param>
    /// <returns>The composite's result.</returns>
    private static RuleResult BuildResult(string name, Steps steps, int total)
    {
        // Generic default, correct for a custom decider with no simpler
        // shortcut available: decided with items still unevaluated -> the one
        // sub-result that flipped the verdict; decided only once everything
        // was seen (or nothing to see) -> every evaluated child. Provably
        // wrong for ShortCircuitEvaluator specifically, which builds its own
        // result from the same steps using the one extra fact (its own
        // stopOn) a fully generic decider has no access to -- see that type.
        var decidedByIndices = steps.Results.Count < total
            ? [steps.Results.Count - 1]
            : DecidingIndices.All(steps.Results.Count);
        return new RuleResult(name, steps.Passed, subResults: steps.Results, decidedByIndices: decidedByIndices);
    }

    /// <summary>
    /// The sequential, cancellation-checked loop behind <see cref="EvaluateAsync"/>,
    /// without building a result: the sub-results produced and the verdict.
    /// </summary>
    /// <remarks>
    /// A <see cref="ValueTask{TResult}"/> that is already complete when every
    /// sub-rule completes synchronously, so a composite in this package that
    /// builds its own result from the steps allocates no task for this layer.
    /// </remarks>
    /// <param name="rules">Sub-rules, evaluated in this order.</param>
    /// <param name="context">Forwarded to every sub-rule as-is.</param>
    /// <param name="cancellationToken">Checked exactly as <see cref="EvaluateAsync"/> documents.</param>
    /// <returns>The sub-results actually produced, in order, and the verdict.</returns>
    internal async ValueTask<Steps> EvaluateStepsAsync(
        IReadOnlyList<IRule<TContext>> rules, TContext context, CancellationToken cancellationToken)
    {
        // Checked here, before the empty-list check below: an already-cancelled
        // token must throw even for an empty rule list, rather than silently
        // returning the vacuous result as though cancellation never happened.
        cancellationToken.ThrowIfCancellationRequested();

        if (rules.Count == 0)
        {
            return new Steps([], vacuousResult);
        }

        var soFar = new List<RuleResult>(rules.Count);
        foreach (var rule in rules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var latest = await rule.EvaluateAsValueAsync(context, cancellationToken).ConfigureAwait(false);
            soFar.Add(latest);
            if (decider(latest, soFar, rules.Count) is { } early)
            {
                return new Steps(soFar, early);
            }
        }

        return Conclude(soFar, rules.Count);
    }

    /// <summary>
    /// The synchronous loop behind <see cref="Evaluate"/>: the same steps as
    /// <see cref="EvaluateStepsAsync"/>, without a cancellation check or a task.
    /// </summary>
    /// <param name="rules">Synchronous sub-rules, evaluated in this order.</param>
    /// <param name="context">Forwarded to every sub-rule as-is.</param>
    /// <returns>The sub-results actually produced, in order, and the verdict.</returns>
    internal Steps EvaluateSteps(IReadOnlyList<ISyncRule<TContext>> rules, TContext context)
    {
        if (rules.Count == 0)
        {
            return new Steps([], vacuousResult);
        }

        var soFar = new List<RuleResult>(rules.Count);
        foreach (var rule in rules)
        {
            var latest = rule.Evaluate(context);
            soFar.Add(latest);
            if (decider(latest, soFar, rules.Count) is { } early)
            {
                return new Steps(soFar, early);
            }
        }

        return Conclude(soFar, rules.Count);
    }

    /// <summary>
    /// The verdict once every sub-rule ran without an early stop: the
    /// decider's last word, or the vacuous result when it has none.
    /// </summary>
    /// <param name="soFar">Every sub-result, in order; never empty.</param>
    /// <param name="total">How many sub-rules there were.</param>
    /// <returns>The sub-results and the verdict.</returns>
    private Steps Conclude(List<RuleResult> soFar, int total) =>
        new(soFar, decider(soFar[^1], soFar, total) ?? vacuousResult);

    /// <inheritdoc />
    public override string ToString() => $"SequentialEvaluator<{typeof(TContext).Name}>";

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}

/// <summary>What a <see cref="SequentialEvaluator{TContext}"/> loop produced: the sub-results, in order, and the verdict.</summary>
/// <param name="results">The sub-results actually produced, in evaluation order.</param>
/// <param name="passed">The verdict the decider reached, or the vacuous result.</param>
internal readonly struct Steps(IReadOnlyList<RuleResult> results, bool passed)
{
    /// <summary>The sub-results actually produced, in evaluation order.</summary>
    public IReadOnlyList<RuleResult> Results { get; } = results;

    /// <summary>The verdict the decider reached, or the vacuous result.</summary>
    public bool Passed { get; } = passed;
}

/// <summary>Deciding-index lists built without LINQ.</summary>
internal static class DecidingIndices
{
    /// <summary>Every position from 0 to <paramref name="count"/> - 1, in order.</summary>
    /// <param name="count">How many sub-results there are.</param>
    /// <returns>The positions; empty when <paramref name="count"/> is 0.</returns>
    internal static int[] All(int count)
    {
        var indices = new int[count];
        for (var index = 0; index < count; index++)
        {
            indices[index] = index;
        }

        return indices;
    }
}
