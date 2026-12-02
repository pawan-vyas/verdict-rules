using System.Diagnostics;

namespace VerdictRules;

/// <inheritdoc cref="SyncNotRule{TContext}" />
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[DebuggerTypeProxy(typeof(SyncNotRuleDebugView))]
public sealed class SyncNotRule(string name, ISyncRule rule, string? group = null)
    : ISyncRule, IValueRule<IReadOnlyDictionary<string, object?>>, ICompositeRule<IReadOnlyDictionary<string, object?>>
{
    /// <summary>The generic composite this type is a closed specialization of.</summary>
    private readonly SyncNotRule<IReadOnlyDictionary<string, object?>> _inner = new(name, rule, group);

    /// <inheritdoc />
    public string Name => _inner.Name;

    /// <inheritdoc />
    public string? Group => _inner.Group;

    /// <summary>The negated rule, for <see cref="SyncNotRuleDebugView"/> to reach through <c>_inner</c>.</summary>
    internal IRule<IReadOnlyDictionary<string, object?>> Rule => _inner.Rule;

    /// <inheritdoc />
    public IReadOnlyList<IRule<IReadOnlyDictionary<string, object?>>> SubRules => _inner.SubRules;

    /// <inheritdoc cref="SyncNotRule{TContext}.Evaluate" />
    public RuleResult Evaluate(IReadOnlyDictionary<string, object?> context) => _inner.Evaluate(context);

    /// <inheritdoc cref="SyncNotRule{TContext}.EvaluateAsync" />
    public Task<RuleResult> EvaluateAsync(IReadOnlyDictionary<string, object?> context, CancellationToken cancellationToken = default) =>
        _inner.EvaluateAsync(context, cancellationToken);

    /// <inheritdoc />
    ValueTask<RuleResult> IValueRule<IReadOnlyDictionary<string, object?>>.EvaluateValueAsync(IReadOnlyDictionary<string, object?> context, CancellationToken cancellationToken) =>
        _inner.EvaluateAsCompletedValue(context, cancellationToken);

    /// <inheritdoc />
    public override string ToString() => _inner.ToString();

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}

/// <summary>Makes a debugger expand a <see cref="SyncNotRule"/> straight to its negated rule.</summary>
/// <param name="rule">The composite this proxy presents to the debugger.</param>
internal sealed class SyncNotRuleDebugView(SyncNotRule rule)
{
    /// <summary>The composite this proxy presents to the debugger.</summary>
    private readonly SyncNotRule _rule = rule;

    /// <summary>The negated rule, expanded directly rather than behind another property.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
    public IRule<IReadOnlyDictionary<string, object?>> Rule => _rule.Rule;
}
