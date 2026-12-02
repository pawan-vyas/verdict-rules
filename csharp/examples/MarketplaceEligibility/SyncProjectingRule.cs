using VerdictRules;

namespace MarketplaceEligibility;

/// <summary>
/// The synchronous <see cref="ProjectingRule{TOuter, TInner}"/>: adapts an
/// <see cref="ISyncRule{TContext}"/> written against <typeparamref name="TInner"/>
/// to run inside a synchronous composite built on <typeparamref name="TOuter"/>.
/// </summary>
/// <remarks>
/// Both forms agree, as every synchronous rule's must: <see cref="EvaluateAsync"/>
/// returns what <see cref="Evaluate"/> returns, and never throws at the call.
/// </remarks>
public sealed class SyncProjectingRule<TOuter, TInner>(
    ISyncRule<TInner> inner,
    Func<TOuter, TInner> project) : ISyncRule<TOuter>
{
    /// <inheritdoc />
    public string Name { get; } = inner.Name;

    /// <inheritdoc />
    public string? Group { get; } = inner.Group;

    /// <inheritdoc />
    public RuleResult Evaluate(TOuter context) => inner.Evaluate(project(context));

    /// <inheritdoc />
    public Task<RuleResult> EvaluateAsync(TOuter context, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<RuleResult>(cancellationToken);
        }

        try
        {
            return Task.FromResult(Evaluate(context));
        }
        catch (Exception error)
        {
            return Task.FromException<RuleResult>(error);
        }
    }
}
