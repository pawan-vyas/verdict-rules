using System.Diagnostics;

namespace VerdictRules;

/// <summary>
/// Composite that passes exactly when its one wrapped synchronous rule fails,
/// evaluated synchronously, generic over the context the wrapped rule reads
/// from.
/// </summary>
/// <remarks>
/// The synchronous sibling of <see cref="NotRule{TContext}"/>, with the same
/// result. Accepts only an <see cref="ISyncRule{TContext}"/>, so an
/// asynchronous rule cannot be placed inside it.
/// </remarks>
/// <typeparam name="TContext">The context type the wrapped rule reads from.</typeparam>
/// <param name="name"><inheritdoc cref="IRule{TContext}.Name" path="/summary/node()" /></param>
/// <param name="rule">The single rule this negates.</param>
/// <param name="group"><inheritdoc cref="IRule{TContext}.Group" path="/summary/node()" /></param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[DebuggerTypeProxy(typeof(SyncNotRuleDebugView<>))]
public sealed class SyncNotRule<TContext>(string name, ISyncRule<TContext> rule, string? group = null)
    : ISyncRule<TContext>, ICompositeRule<TContext>, IValueRule<TContext>
{
    /// <summary>The negated rule, which this composite's one part wraps.</summary>
    internal ISyncRule<TContext> Rule { get; } = rule;

    /// <inheritdoc />
    /// <remarks>Exactly one part, always, stored once at construction.</remarks>
    public IReadOnlyList<IRule<TContext>> SubRules { get; } = [rule];

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public string? Group { get; } = group;

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="RuleResult.GetDecidedBy"/> is the one inner result
    /// unconditionally, in both directions, as for <see cref="NotRule{TContext}"/>.
    /// </remarks>
    public RuleResult Evaluate(TContext context)
    {
        var inner = Rule.Evaluate(context);
        return new RuleResult(Name, !inner.Passed, subResults: [inner], decidedByIndices: [0]);
    }

    /// <summary>
    /// <see cref="Evaluate"/> as a task: the wrapped rule evaluates
    /// synchronously and the task completes once.
    /// </summary>
    /// <param name="context">Forwarded to the wrapped rule as-is.</param>
    /// <param name="cancellationToken">Checked once, before the wrapped rule runs.</param>
    /// <returns>The result <see cref="Evaluate"/> returns.</returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is already cancelled; surfaces as a
    /// cancelled task, and the wrapped rule's exception as a faulted task.
    /// Neither is thrown at the call.
    /// </exception>
    public async Task<RuleResult> EvaluateAsync(TContext context, CancellationToken cancellationToken = default) =>
        await ((IValueRule<TContext>)this).EvaluateValueAsync(context, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    ValueTask<RuleResult> IValueRule<TContext>.EvaluateValueAsync(TContext context, CancellationToken cancellationToken) =>
        this.EvaluateAsCompletedValue(context, cancellationToken);

    /// <inheritdoc />
    public override string ToString() =>
        $"SyncNotRule \"{Name}\"" + (string.IsNullOrEmpty(Group) ? string.Empty : $" ({Group})");

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}

/// <summary>Makes a debugger expand a <see cref="SyncNotRule{TContext}"/> straight to its negated rule.</summary>
/// <param name="rule">The composite this proxy presents to the debugger.</param>
internal sealed class SyncNotRuleDebugView<TContext>(SyncNotRule<TContext> rule)
{
    /// <summary>The composite this proxy presents to the debugger.</summary>
    private readonly SyncNotRule<TContext> _rule = rule;

    /// <summary>The negated rule, expanded directly rather than behind another property.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
    public IRule<TContext> Rule => _rule.Rule;
}
