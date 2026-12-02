using System.Diagnostics;

namespace VerdictRules;

/// <inheritdoc cref="SyncRulesEngine{TContext}" />
/// <param name="rules">Rules this engine holds, indexed by name and group.</param>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[DebuggerTypeProxy(typeof(SyncRulesEngineDebugView))]
public sealed class SyncRulesEngine(IReadOnlyList<ISyncRule> rules)
{
    /// <summary>The generic engine this type is a closed specialization of.</summary>
    private readonly SyncRulesEngine<IReadOnlyDictionary<string, object?>> _inner = new(rules);

    /// <inheritdoc cref="SyncRulesEngine{TContext}.RuleNames" />
    public IReadOnlyCollection<string> RuleNames => _inner.RuleNames;

    /// <inheritdoc cref="SyncRulesEngine{TContext}.GroupNames" />
    public IReadOnlyCollection<string> GroupNames => _inner.GroupNames;

    /// <summary>Rules, for <see cref="SyncRulesEngineDebugView"/> to reach through <c>_inner</c>.</summary>
    internal IReadOnlyList<ISyncRule<IReadOnlyDictionary<string, object?>>> Rules => _inner.Rules;

    /// <inheritdoc cref="SyncRulesEngine{TContext}.RunAll" />
    public RunResult RunAll(IReadOnlyDictionary<string, object?> context) => _inner.RunAll(context);

    /// <inheritdoc cref="SyncRulesEngine{TContext}.TryRunNamed" />
    public RuleResult? TryRunNamed(string name, IReadOnlyDictionary<string, object?> context) => _inner.TryRunNamed(name, context);

    /// <inheritdoc cref="SyncRulesEngine{TContext}.RunNamed" />
    public RuleResult RunNamed(string name, IReadOnlyDictionary<string, object?> context) => _inner.RunNamed(name, context);

    /// <inheritdoc cref="SyncRulesEngine{TContext}.TryRunGroup" />
    public RunResult? TryRunGroup(string group, IReadOnlyDictionary<string, object?> context) => _inner.TryRunGroup(group, context);

    /// <inheritdoc cref="SyncRulesEngine{TContext}.RunGroup" />
    public RunResult RunGroup(string group, IReadOnlyDictionary<string, object?> context) => _inner.RunGroup(group, context);

    /// <inheritdoc />
    public override string ToString() => _inner.ToString();

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}

/// <summary>Makes a debugger expand a <see cref="SyncRulesEngine"/> straight to its rules.</summary>
/// <param name="engine">The engine this proxy presents to the debugger.</param>
internal sealed class SyncRulesEngineDebugView(SyncRulesEngine engine)
{
    /// <summary>The engine this proxy presents to the debugger.</summary>
    private readonly SyncRulesEngine _engine = engine;

    /// <summary>Every registered rule, expanded directly rather than behind another property.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
    public IRule<IReadOnlyDictionary<string, object?>>[] Rules => [.. _engine.Rules];
}
