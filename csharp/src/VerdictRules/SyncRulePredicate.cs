namespace VerdictRules;

/// <summary>
/// The shape a synchronous dict-context rule predicate has: given the current
/// facts, decide at once whether one named condition passed.
/// </summary>
/// <remarks>
/// The closed specialization of <see cref="SyncRulePredicate{TContext}"/> over
/// <see cref="IReadOnlyDictionary{TKey, TValue}"/>, wrapped by
/// <see cref="SyncFunctionRule"/>.
/// </remarks>
/// <param name="context">The facts this predicate reads from.</param>
/// <returns>The outcome of the one condition this predicate decides.</returns>
public delegate PredicateOutcome SyncRulePredicate(IReadOnlyDictionary<string, object?> context);
