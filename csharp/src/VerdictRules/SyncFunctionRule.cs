using System.Diagnostics;

namespace VerdictRules;

/// <inheritdoc cref="SyncFunctionRule{TContext}" />
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public sealed class SyncFunctionRule(string name, SyncRulePredicate predicate, string? group = null)
    : ISyncRule, IValueRule<IReadOnlyDictionary<string, object?>>
{
    /// <summary>The generic rule this type is a closed specialization of.</summary>
    private readonly SyncFunctionRule<IReadOnlyDictionary<string, object?>> _inner =
        new(
            name,
            new SyncRulePredicate<IReadOnlyDictionary<string, object?>>(predicate.Invoke),
            group);

    /// <inheritdoc />
    public string Name => _inner.Name;

    /// <inheritdoc />
    public string? Group => _inner.Group;

    /// <inheritdoc cref="SyncFunctionRule{TContext}.Evaluate" />
    public RuleResult Evaluate(IReadOnlyDictionary<string, object?> context) => _inner.Evaluate(context);

    /// <inheritdoc cref="SyncFunctionRule{TContext}.EvaluateAsync" />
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
