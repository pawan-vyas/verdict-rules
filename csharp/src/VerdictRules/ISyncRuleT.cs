namespace VerdictRules;

/// <summary>
/// A rule that evaluates without waiting, generic over the context it reads
/// from. Also an <see cref="IRule{TContext}"/>, so it sits inside any
/// asynchronous composite, evaluator or engine unchanged.
/// </summary>
/// <remarks>
/// <para>
/// The two forms agree: <see cref="Evaluate"/> and
/// <see cref="IRule{TContext}.EvaluateAsync"/> return equal results for the
/// same context, and <see cref="IRule{TContext}.EvaluateAsync"/> never throws
/// at the call -- an exception from the evaluation surfaces as a faulted
/// task, as <see cref="FunctionRule{TContext}"/>'s does.
/// </para>
/// <para>
/// A synchronous composite (<see cref="SyncAndRule{TContext}"/>,
/// <see cref="SyncOrRule{TContext}"/>, <see cref="SyncNotRule{TContext}"/>),
/// the synchronous <c>Evaluate</c> members of
/// <see cref="SequentialEvaluator{TContext}"/> and
/// <see cref="ShortCircuitEvaluator{TContext}"/>, and
/// <see cref="SyncRulesEngine{TContext}"/> accept only this type, so a tree
/// that could be pending does not compile.
/// </para>
/// </remarks>
/// <typeparam name="TContext">
/// The type this rule reads from. <see cref="ISyncRule"/> is the closed
/// specialization over <see cref="IReadOnlyDictionary{TKey, TValue}"/>.
/// </typeparam>
public interface ISyncRule<TContext> : IRule<TContext>
{
    /// <summary>Evaluates this rule against <paramref name="context"/>, returning at once.</summary>
    /// <param name="context">The facts this rule's predicate reads from.</param>
    /// <returns>The outcome, attributed back to this rule by <see cref="IRule{TContext}.Name"/>.</returns>
    /// <remarks>An exception from a predicate propagates from this call unwrapped.</remarks>
    RuleResult Evaluate(TContext context);
}
