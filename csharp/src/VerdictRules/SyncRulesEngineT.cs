using System.Diagnostics;

namespace VerdictRules;

/// <summary>
/// Holds a set of synchronous rules sharing one context type and answers
/// questions about them at once.
/// </summary>
/// <remarks>
/// The synchronous sibling of <see cref="RulesEngine{TContext}"/>: the same
/// three run modes, the same lookups and the same results, over
/// <see cref="ISyncRule{TContext}"/> only, so no run can meet a pending rule.
/// The run modes never short-circuit, take no <see cref="CancellationToken"/>,
/// and let a rule's exception propagate unwrapped. The same rules also fit a
/// <see cref="RulesEngine{TContext}"/>, for an asynchronous run.
/// </remarks>
/// <typeparam name="TContext">The context type every held rule shares.</typeparam>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
[DebuggerTypeProxy(typeof(SyncRulesEngineDebugView<>))]
public sealed class SyncRulesEngine<TContext>
{
    /// <summary>Every registered rule, in registration order, indexed by name and group.</summary>
    private readonly RuleIndex<TContext, ISyncRule<TContext>> _index;

    /// <summary>
    /// Every registered rule, in registration order, for the debugger proxies
    /// to reach without widening this type's public surface.
    /// </summary>
    internal IReadOnlyList<ISyncRule<TContext>> Rules => _index.Rules;

    /// <summary>Creates an engine over the given synchronous rules, in order.</summary>
    /// <param name="rules">Rules this engine holds, indexed by name and group.</param>
    public SyncRulesEngine(IReadOnlyList<ISyncRule<TContext>> rules)
    {
        _index = new RuleIndex<TContext, ISyncRule<TContext>>(rules);
    }

    /// <inheritdoc cref="RulesEngine{TContext}.RuleNames" />
    public IReadOnlyCollection<string> RuleNames => _index.RuleNames;

    /// <inheritdoc cref="RulesEngine{TContext}.GroupNames" />
    public IReadOnlyCollection<string> GroupNames => _index.GroupNames;

    /// <summary>Evaluates every registered rule. Never short-circuits.</summary>
    /// <param name="context">The facts every registered rule's predicate reads from.</param>
    /// <returns>One aggregate result carrying every rule's own outcome, in registration order.</returns>
    public RunResult RunAll(TContext context) => Run(_index.Rules, context);

    /// <summary>
    /// Evaluates one rule by name, or returns <c>null</c> if no such rule exists.
    /// </summary>
    /// <remarks><c>null</c> means absent, never failed.</remarks>
    /// <param name="name">The rule name to look up, matching some <see cref="IRule{TContext}.Name"/>.</param>
    /// <param name="context">The facts the matched rule's predicate reads from.</param>
    /// <returns>The rule's outcome, or <c>null</c> if <paramref name="name"/> matches no rule.</returns>
    public RuleResult? TryRunNamed(string name, TContext context) =>
        _index.TryGetNamed(name, out var rule) ? rule.Evaluate(context) : null;

    /// <summary>Evaluates exactly one rule, looked up by name.</summary>
    /// <param name="name">The rule name to look up, matching some <see cref="IRule{TContext}.Name"/>.</param>
    /// <param name="context">The facts the matched rule's predicate reads from.</param>
    /// <returns>The rule's outcome.</returns>
    /// <exception cref="KeyNotFoundException">No rule has this name.</exception>
    public RuleResult RunNamed(string name, TContext context) =>
        TryRunNamed(name, context) ?? throw new KeyNotFoundException($"No rule named '{name}' in this engine");

    /// <summary>
    /// Evaluates a group, or returns <c>null</c> if no such group exists.
    /// </summary>
    /// <remarks><c>null</c> means absent, never vacuously passed.</remarks>
    /// <param name="group">The group label to look up, matching some <see cref="IRule{TContext}.Group"/>.</param>
    /// <param name="context">The facts every rule in the matched group reads from.</param>
    /// <returns>The group's aggregate result, or <c>null</c> if <paramref name="group"/> matches no rule.</returns>
    public RunResult? TryRunGroup(string group, TContext context) =>
        _index.Group(group) is { } rules ? Run(rules, context) : null;

    /// <summary>
    /// Evaluates every rule sharing a group label. Never short-circuits.
    /// </summary>
    /// <param name="group">The group label to look up, matching some <see cref="IRule{TContext}.Group"/>.</param>
    /// <param name="context">The facts every rule in the matched group reads from.</param>
    /// <returns>The group's aggregate result.</returns>
    /// <exception cref="KeyNotFoundException">No rule carries this label.</exception>
    public RunResult RunGroup(string group, TContext context) =>
        TryRunGroup(group, context) ?? throw new KeyNotFoundException($"No rules in group '{group}' in this engine");

    /// <summary>Evaluates every rule in <paramref name="rules"/>, in order, never stopping early.</summary>
    /// <param name="rules">The rules to run.</param>
    /// <param name="context">Forwarded to every rule as-is.</param>
    /// <returns>The aggregate result.</returns>
    private static RunResult Run(IReadOnlyList<ISyncRule<TContext>> rules, TContext context)
    {
        var results = new List<RuleResult>(rules.Count);
        foreach (var rule in rules)
        {
            results.Add(rule.Evaluate(context));
        }

        return new RunResult(results.TrueForAll(r => r.Passed), results);
    }

    /// <inheritdoc />
    public override string ToString() =>
        $"SyncRulesEngine — {_index.Rules.Count} rule(s), {_index.GroupCount} group(s)";

    /// <summary>What a debugger shows without expanding the object.</summary>
    private string DebuggerDisplay => ToString();
}

/// <summary>Makes a debugger expand a <see cref="SyncRulesEngine{TContext}"/> straight to its rules.</summary>
/// <param name="engine">The engine this proxy presents to the debugger.</param>
internal sealed class SyncRulesEngineDebugView<TContext>(SyncRulesEngine<TContext> engine)
{
    /// <summary>The engine this proxy presents to the debugger.</summary>
    private readonly SyncRulesEngine<TContext> _engine = engine;

    /// <summary>Every registered rule, expanded directly rather than behind another property.</summary>
    [DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
    public IRule<TContext>[] Rules => [.. _engine.Rules];
}
