namespace VerdictRules;

/// <summary>The asynchronous form every synchronous rule this package ships shares.</summary>
internal static class SyncRules
{
    /// <summary>
    /// <see cref="ISyncRule{TContext}.Evaluate"/> as an already-completed
    /// <see cref="ValueTask{TResult}"/>, after one cancellation check.
    /// </summary>
    /// <param name="rule">The rule to evaluate.</param>
    /// <param name="context">Forwarded to the rule as-is.</param>
    /// <param name="cancellationToken">Checked once, before the rule evaluates.</param>
    /// <returns>The rule's synchronous result, already complete.</returns>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is already cancelled; thrown
    /// synchronously, which every caller in this package observes as a
    /// cancelled task because it awaits the call inside an <c>async</c> method.
    /// </exception>
    internal static ValueTask<RuleResult> EvaluateAsCompletedValue<TContext>(
        this ISyncRule<TContext> rule, TContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<RuleResult>(rule.Evaluate(context));
    }
}
