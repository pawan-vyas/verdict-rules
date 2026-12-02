using System.Diagnostics;

namespace VerdictRules;

/// <summary>
/// Wraps a plain synchronous predicate as an <see cref="ISyncRule{TContext}"/>.
/// </summary>
/// <remarks>
/// The synchronous sibling of <see cref="FunctionRule{TContext}"/>:
/// <see cref="Evaluate"/> returns the result at once, and
/// <see cref="EvaluateAsync"/> returns the same result as a completed task, so
/// this rule also sits inside any asynchronous composite.
/// <typeparamref name="TContext"/> is inferred from the wrapped predicate's own
/// parameter type.
/// </remarks>
/// <typeparam name="TContext">The type this rule's predicate reads from.</typeparam>
/// <param name="name"><inheritdoc cref="IRule{TContext}.Name" path="/summary/node()" /></param>
/// <param name="predicate">The wrapped predicate <see cref="Evaluate"/> delegates to.</param>
/// <param name="group"><inheritdoc cref="IRule{TContext}.Group" path="/summary/node()" /></param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public sealed class SyncFunctionRule<TContext>(string name, SyncRulePredicate<TContext> predicate, string? group = null)
    : ISyncRule<TContext>, IValueRule<TContext>
{
    /// <summary>The wrapped predicate, run by <see cref="Evaluate"/>.</summary>
    private readonly SyncRulePredicate<TContext> _predicate = predicate;

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public string? Group { get; } = group;

    /// <summary>
    /// Runs the wrapped predicate and builds the <see cref="RuleResult"/> from
    /// whatever it reports -- this is the one place that owns
    /// <see cref="Name"/>, never the predicate itself.
    /// </summary>
    /// <param name="context">Forwarded to the wrapped predicate as-is.</param>
    /// <returns>
    /// A <see cref="RuleResult"/> attributed to <see cref="Name"/>, carrying the
    /// wrapped predicate's own <see cref="PredicateOutcome.Passed"/>,
    /// <see cref="PredicateOutcome.Detail"/>, and <see cref="PredicateOutcome.Data"/>.
    /// </returns>
    /// <remarks>An exception from the predicate propagates from this call unwrapped.</remarks>
    public RuleResult Evaluate(TContext context)
    {
        var outcome = _predicate(context);
        return new RuleResult(Name, outcome.Passed, outcome.Detail, outcome.Data);
    }

    /// <summary>
    /// <see cref="Evaluate"/> as a task: the same result, already complete.
    /// </summary>
    /// <param name="context">Forwarded to the wrapped predicate as-is.</param>
    /// <param name="cancellationToken">Checked once, before the predicate runs.</param>
    /// <returns>The result <see cref="Evaluate"/> returns.</returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is already cancelled, in which case
    /// the predicate is not invoked at all. Surfaces as a cancelled task; an
    /// exception from the predicate surfaces as a faulted task. Neither is
    /// thrown at the call.
    /// </exception>
    public async Task<RuleResult> EvaluateAsync(TContext context, CancellationToken cancellationToken = default) =>
        await ((IValueRule<TContext>)this).EvaluateValueAsync(context, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    ValueTask<RuleResult> IValueRule<TContext>.EvaluateValueAsync(TContext context, CancellationToken cancellationToken) =>
        this.EvaluateAsCompletedValue(context, cancellationToken);

    /// <inheritdoc />
    public override string ToString() =>
        $"SyncFunctionRule \"{Name}\"" + (string.IsNullOrEmpty(Group) ? string.Empty : $" ({Group})");

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}
