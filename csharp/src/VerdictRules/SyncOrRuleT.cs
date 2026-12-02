using System.Diagnostics;

namespace VerdictRules;

/// <summary>
/// Composite that passes as soon as any sub-rule passes, evaluated synchronously, generic over the context
/// every sub-rule shares.
/// </summary>
/// <remarks>
/// The synchronous sibling of <see cref="OrRule{TContext}"/>, with the same
/// result, order, short-circuit and vacuous result. Short-circuits on the first
/// passing sub-rule. Accepts only <see cref="ISyncRule{TContext}"/> sub-rules,
/// so an asynchronous rule cannot be placed inside it. Composes a single, shared
/// <see cref="ShortCircuitEvaluator{TContext}"/> through its synchronous
/// <see cref="ShortCircuitEvaluator{TContext}.Evaluate"/> member.
/// </remarks>
/// <typeparam name="TContext">The context type every sub-rule shares.</typeparam>
/// <param name="name"><inheritdoc cref="IRule{TContext}.Name" path="/summary/node()" /></param>
/// <param name="rules">Sub-rules, evaluated in this order.</param>
/// <param name="group"><inheritdoc cref="IRule{TContext}.Group" path="/summary/node()" /></param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[DebuggerTypeProxy(typeof(SyncOrRuleDebugView<>))]
public sealed class SyncOrRule<TContext>(string name, IReadOnlyList<ISyncRule<TContext>> rules, string? group = null)
    : ISyncRule<TContext>, ICompositeRule<TContext>, IValueRule<TContext>
{
    /// <summary>What an empty <see cref="SyncOrRule{TContext}"/> evaluates to, the same as <see cref="OrRule{TContext}.VacuousResult"/>.</summary>
    public const bool VacuousResult = false;

    /// <summary>The one true implementation this composite forwards to.</summary>
    private static readonly ShortCircuitEvaluator<TContext> Evaluator = new(stopOn: true);

    /// <summary>Sub-rules, evaluated in order, copied at construction.</summary>
    private readonly IReadOnlyList<ISyncRule<TContext>> _rules = [.. rules];

    /// <inheritdoc />
    /// <remarks>
    /// The stored list itself, which is already a copy taken at construction,
    /// so handing it out cannot let a caller reach the original they passed.
    /// </remarks>
    public IReadOnlyList<IRule<TContext>> SubRules => _rules;

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public string? Group { get; } = group;

    /// <inheritdoc />
    public RuleResult Evaluate(TContext context) => Evaluator.Evaluate(Name, _rules, context);

    /// <summary>
    /// <see cref="Evaluate"/> as a task: the whole subtree evaluates
    /// synchronously and the task completes once.
    /// </summary>
    /// <param name="context">Forwarded to every sub-rule as-is.</param>
    /// <param name="cancellationToken">Checked once, before any sub-rule runs.</param>
    /// <returns>The result <see cref="Evaluate"/> returns.</returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is already cancelled; surfaces as a
    /// cancelled task, and a sub-rule's exception as a faulted task. Neither is
    /// thrown at the call.
    /// </exception>
    public async Task<RuleResult> EvaluateAsync(TContext context, CancellationToken cancellationToken = default) =>
        await ((IValueRule<TContext>)this).EvaluateValueAsync(context, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    ValueTask<RuleResult> IValueRule<TContext>.EvaluateValueAsync(TContext context, CancellationToken cancellationToken) =>
        this.EvaluateAsCompletedValue(context, cancellationToken);

    /// <inheritdoc />
    public override string ToString() =>
        $"SyncOrRule \"{Name}\""
        + (string.IsNullOrEmpty(Group) ? string.Empty : $" ({Group})")
        + $" — {_rules.Count} sub-rule(s)";

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}

/// <summary>Makes a debugger expand a <see cref="SyncOrRule{TContext}"/> straight to its sub-rules.</summary>
/// <param name="rule">The composite this proxy presents to the debugger.</param>
internal sealed class SyncOrRuleDebugView<TContext>(SyncOrRule<TContext> rule)
{
    /// <summary>The composite this proxy presents to the debugger.</summary>
    private readonly SyncOrRule<TContext> _rule = rule;

    /// <summary>Every sub-rule, expanded directly rather than behind another property.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
    public IRule<TContext>[] SubRules => [.. _rule.SubRules];
}
