namespace VerdictRules;

/// <summary>
/// The contract every synchronous dict-context rule satisfies -- a closed
/// specialization of <see cref="ISyncRule{TContext}"/> over
/// <see cref="IReadOnlyDictionary{TKey, TValue}"/>, and an <see cref="IRule"/>,
/// so it fits the non-generic <see cref="AndRule"/> and <see cref="RulesEngine"/>.
/// </summary>
public interface ISyncRule : ISyncRule<IReadOnlyDictionary<string, object?>>, IRule
{
}
