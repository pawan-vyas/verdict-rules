using System.Diagnostics;

namespace VerdictRules;

/// <inheritdoc cref="SyncAndRule{TContext}" />
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[DebuggerTypeProxy(typeof(SyncAndRuleDebugView))]
public sealed class SyncAndRule(string name, IReadOnlyList<ISyncRule> rules, string? group = null)
    : ISyncRule, IValueRule<IReadOnlyDictionary<string, object?>>, ICompositeRule<IReadOnlyDictionary<string, object?>>
{
    /// <summary>The generic composite this type is a closed specialization of.</summary>
    private readonly SyncAndRule<IReadOnlyDictionary<string, object?>> _inner = new(name, rules, group);

    /// <inheritdoc />
    public string Name => _inner.Name;

    /// <inheritdoc />
    public string? Group => _inner.Group;

    /// <inheritdoc cref="AndRule.SubRules" />
    public IReadOnlyList<IRule<IReadOnlyDictionary<string, object?>>> SubRules => _inner.SubRules;

    /// <inheritdoc cref="SyncAndRule{TContext}.Evaluate" />
    public RuleResult Evaluate(IReadOnlyDictionary<string, object?> context) => _inner.Evaluate(context);

    /// <inheritdoc cref="SyncAndRule{TContext}.EvaluateAsync" />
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

/// <summary>Makes a debugger expand a <see cref="SyncAndRule"/> straight to its sub-rules.</summary>
/// <param name="rule">The composite this proxy presents to the debugger.</param>
internal sealed class SyncAndRuleDebugView(SyncAndRule rule)
{
    /// <summary>The composite this proxy presents to the debugger.</summary>
    private readonly SyncAndRule _rule = rule;

    /// <summary>Every sub-rule, expanded directly rather than behind another property.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
    public IRule<IReadOnlyDictionary<string, object?>>[] SubRules => [.. _rule.SubRules];
}
