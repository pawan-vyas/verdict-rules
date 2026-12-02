<!-- Title: Extending — Synchronous Rules (C#) -->
# Synchronous rules: C\#

> The concept, the diagram, and the contract are in
> [`README.md`](README.md) — read that first. This page is the concrete
> C# code.

## A decision with no task

```csharp
using VerdictRules;

var adult = new SyncFunctionRule<Person>("adult", p => new PredicateOutcome(p.Age >= 18, $"age {p.Age}"));
var resident = new SyncFunctionRule<Person>("resident", p => new PredicateOutcome(p.Country == "nz"));
var eligible = new SyncAndRule<Person>("eligible", [adult, resident]);

RuleResult verdict = eligible.Evaluate(new Person(21, "nz"));
Console.WriteLine(verdict.Passed); // True
Console.WriteLine(string.Join(", ", eligible.Evaluate(new Person(15, "nz")).GetFailingLeaves().Select(l => l.RuleName))); // adult

public sealed record Person(int Age, string Country);
```

The predicate takes no `CancellationToken`: a check that returns at once
has nowhere to observe one. A lambda returning `Task<PredicateOutcome>`
does not convert to `SyncRulePredicate<TContext>`.

## A synchronous rule inside an asynchronous tree

```csharp
var creditCheck = new FunctionRule<Person>("credit", async (p, ct) =>
{
    await Task.Yield(); // stands in for a real call
    return new PredicateOutcome(true);
});
var mixed = new AndRule<Person>("eligible", [adult, creditCheck]);
Console.WriteLine((await mixed.EvaluateAsync(new Person(21, "nz"))).Passed); // True
```

The reverse — a `FunctionRule<T>` inside a `SyncAndRule<T>`, or passed to
`ShortCircuitEvaluator<T>.Evaluate` — is a compile error: `IRule<T>` does
not convert to `ISyncRule<T>`.

## Your own synchronous rule

Implement `Evaluate`, and an `EvaluateAsync` that returns the same result
as a completed task, reports a cancelled token as a cancelled task, and
returns an exception as a faulted task rather than throwing it.

```csharp
public sealed class AtLeastTwo(string name, IReadOnlyList<ISyncRule<Person>> rules) : ISyncRule<Person>
{
    private static readonly SequentialEvaluator<Person> Evaluator = new(
        (latest, soFar, total) =>
        {
            var passed = soFar.Count(r => r.Passed);
            return passed >= 2 ? true : passed + (total - soFar.Count) < 2 ? false : null;
        },
        vacuousResult: false);

    private readonly IReadOnlyList<ISyncRule<Person>> _rules = [.. rules];

    public string Name { get; } = name;

    public string? Group => null;

    public RuleResult Evaluate(Person context) => Evaluator.Evaluate(Name, _rules, context);

    public Task<RuleResult> EvaluateAsync(Person context, CancellationToken cancellationToken = default)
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
```

```csharp
var two = new AtLeastTwo("two_of_two", [adult, resident]);
Console.WriteLine(new SyncAndRule<Person>("outer", [two]).Evaluate(new Person(30, "nz")).Passed); // True
Console.WriteLine((await two.EvaluateAsync(new Person(30, "au"))).Passed); // False
```

Never reach the synchronous result through the asynchronous form —
`rule.EvaluateAsync(context).Result` or `.GetAwaiter().GetResult()`
allocates the task the synchronous family exists to avoid, and blocks a
thread that can deadlock under a synchronization context. Call `Evaluate`.

The dictionary-context twins — `SyncFunctionRule`, `SyncAndRule`,
`SyncOrRule`, `SyncNotRule`, `SyncRulesEngine` and `ISyncRule` — work the
same way over `IReadOnlyDictionary<string, object?>`, and fit the
non-generic `AndRule` and `RulesEngine`.

## Related

- [`README.md`](README.md) — the spec this implements.
- [`../../../csharp/examples/GraduationVerdict/SyncGraduationCheck.cs`](../../../csharp/examples/GraduationVerdict/SyncGraduationCheck.cs)
  — the full worked version, with
  [`SyncAtLeastNRule`](../../../csharp/examples/GraduationVerdict/SyncAtLeastNRule.cs),
  run against the shared fixture.
