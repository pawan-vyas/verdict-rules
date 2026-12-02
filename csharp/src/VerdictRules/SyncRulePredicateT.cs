namespace VerdictRules;

/// <summary>
/// The shape a synchronous rule predicate has, generic over the context it
/// reads from: given the current facts, decide at once whether one named
/// condition passed.
/// </summary>
/// <remarks>
/// Takes no <see cref="CancellationToken"/>: a predicate that returns at once
/// has no point at which to observe one. A lambda returning a
/// <see cref="Task{TResult}"/> does not convert to this delegate, so an
/// asynchronous predicate cannot reach a <see cref="SyncFunctionRule{TContext}"/>.
/// </remarks>
/// <typeparam name="TContext">The type this predicate reads from.</typeparam>
/// <param name="context">The facts this predicate reads from.</param>
/// <returns>The outcome of the one condition this predicate decides.</returns>
public delegate PredicateOutcome SyncRulePredicate<TContext>(TContext context);
