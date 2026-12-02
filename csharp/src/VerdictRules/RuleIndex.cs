namespace VerdictRules;

/// <summary>
/// The rules an engine holds, in registration order, indexed by name and by
/// group once at construction -- the one lookup path
/// <see cref="RulesEngine{TContext}"/> and <see cref="SyncRulesEngine{TContext}"/> share.
/// </summary>
/// <typeparam name="TContext">The context type every held rule shares.</typeparam>
/// <typeparam name="TRule">The rule type held: any rule, or only synchronous ones.</typeparam>
internal sealed class RuleIndex<TContext, TRule>
    where TRule : IRule<TContext>
{
    /// <summary>Registered rules, indexed by <see cref="IRule{TContext}.Name"/>; a later rule replaces an earlier one of the same name.</summary>
    private readonly Dictionary<string, TRule> _byName;

    /// <summary>Registered rules, bucketed by <see cref="IRule{TContext}.Group"/>; a rule with no group is in no bucket.</summary>
    private readonly Dictionary<string, List<TRule>> _byGroup;

    /// <summary>Indexes <paramref name="rules"/>, copying the list first.</summary>
    /// <param name="rules">The rules to hold, in order.</param>
    internal RuleIndex(IReadOnlyList<TRule> rules)
    {
        // Copied, because the name and group indexes below are snapshots taken
        // here: aliasing the caller's list would let RuleNames report what was
        // registered while a run iterated whatever the list held by then.
        Rules = [.. rules];
        _byName = new Dictionary<string, TRule>(rules.Count, StringComparer.Ordinal);
        _byGroup = new Dictionary<string, List<TRule>>(StringComparer.Ordinal);

        foreach (var rule in rules)
        {
            _byName[rule.Name] = rule;
            if (string.IsNullOrEmpty(rule.Group))
            {
                continue;
            }

            if (!_byGroup.TryGetValue(rule.Group!, out var bucket))
            {
                bucket = [];
                _byGroup[rule.Group!] = bucket;
            }

            bucket.Add(rule);
        }
    }

    /// <summary>Every held rule, in registration order.</summary>
    internal IReadOnlyList<TRule> Rules { get; }

    /// <summary>Every rule name registered, in registration order.</summary>
    internal IReadOnlyCollection<string> RuleNames => _byName.Keys;

    /// <summary>Every group label carried by at least one rule.</summary>
    internal IReadOnlyCollection<string> GroupNames => _byGroup.Keys;

    /// <summary>How many groups there are.</summary>
    internal int GroupCount => _byGroup.Count;

    /// <summary>Looks up a rule by name.</summary>
    /// <param name="name">The rule name to look up.</param>
    /// <param name="rule">The matched rule, when found.</param>
    /// <returns>Whether a rule has this name.</returns>
    internal bool TryGetNamed(string name, out TRule rule) => _byName.TryGetValue(name, out rule!);

    /// <summary>Looks up a group's rules, in registration order.</summary>
    /// <param name="group">The group label to look up.</param>
    /// <returns>The rules carrying this label, or <see langword="null"/> when none does.</returns>
    /// <remarks>A bucket exists only once a rule has been added to it, so a found group is never empty.</remarks>
    internal IReadOnlyList<TRule>? Group(string group) =>
        _byGroup.TryGetValue(group, out var bucket) ? bucket : null;
}
