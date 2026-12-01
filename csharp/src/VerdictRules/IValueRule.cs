namespace VerdictRules;

/// <summary>
/// A rule this package ships, evaluable without allocating a task when
/// everything under it completes synchronously.
/// </summary>
/// <remarks>
/// Internal on purpose: the public contract stays
/// <see cref="IRule{TContext}.EvaluateAsync"/>. The composites and evaluators
/// in this package reach a sub-rule through
/// <see cref="ValueRules.EvaluateAsValueAsync{TContext}"/>, which takes this
/// path when the sub-rule has it and the public one otherwise, so a rule
/// written outside this package evaluates exactly as before.
/// </remarks>
/// <typeparam name="TContext">The type this rule reads from.</typeparam>
internal interface IValueRule<TContext> : IRule<TContext>
{
    /// <summary>
    /// Evaluates this rule with the same result, ordering, short-circuiting
    /// and exceptions as <see cref="IRule{TContext}.EvaluateAsync"/>, as a
    /// <see cref="ValueTask{TResult}"/> that is already complete when every
    /// predicate underneath returned a completed task.
    /// </summary>
    /// <param name="context">The facts this rule's predicate reads from.</param>
    /// <param name="cancellationToken">Observed exactly where <see cref="IRule{TContext}.EvaluateAsync"/> observes it.</param>
    /// <returns>The outcome, attributed back to this rule by <see cref="IRule{TContext}.Name"/>.</returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is cancelled; may be thrown
    /// synchronously, which every caller in this package observes the same
    /// way as a faulted task because it awaits the call at once.
    /// </exception>
    ValueTask<RuleResult> EvaluateValueAsync(TContext context, CancellationToken cancellationToken);
}

/// <summary>Evaluates any rule through the allocation-free path when it has one.</summary>
internal static class ValueRules
{
    /// <summary>
    /// <see cref="IValueRule{TContext}.EvaluateValueAsync"/> for a rule this
    /// package ships; <see cref="IRule{TContext}.EvaluateAsync"/> wrapped in a
    /// <see cref="ValueTask{TResult}"/> for any other rule.
    /// </summary>
    /// <param name="rule">The rule to evaluate.</param>
    /// <param name="context">Forwarded to the rule as-is.</param>
    /// <param name="cancellationToken">Forwarded to the rule as-is.</param>
    /// <returns>The rule's result.</returns>
    internal static ValueTask<RuleResult> EvaluateAsValueAsync<TContext>(
        this IRule<TContext> rule, TContext context, CancellationToken cancellationToken) =>
        rule is IValueRule<TContext> valueRule
            ? valueRule.EvaluateValueAsync(context, cancellationToken)
            : new ValueTask<RuleResult>(rule.EvaluateAsync(context, cancellationToken));
}
