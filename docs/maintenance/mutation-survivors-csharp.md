<!-- Title: Mutation Survivors -- C# SDK -->
# Mutation survivors -- C# SDK

> The C# package's surviving mutants, each with the proof it is behaviorally
> equivalent or that the suite does catch it. The bar a survivor has to clear
> to be listed instead of fixed is in
> [`mutation-testing.md`](mutation-testing.md#a-surviving-mutant-needs-one-of-two-things);
> the run itself is
> [`../../scripts/run_mutation_csharp.sh`](../../scripts/run_mutation_csharp.sh).

## Score: 235/240 killed (97.9%), five survivors, zero real gaps

[Stryker.NET](https://stryker-mutator.io/docs/stryker-net/introduction/)
against [`csharp/src/VerdictRules/`](../../csharp/src/VerdictRules/), through
the 527-test suite in
[`csharp/tests/VerdictRules.Tests/`](../../csharp/tests/VerdictRules.Tests/).
345 mutants are generated; 67 fail to compile and 38 are dropped by Stryker's
own already-covered-block filter, leaving 240 actually tested.

All five survivors are provably equivalent. One is in
[`ShortCircuitEvaluator.cs`](../../csharp/src/VerdictRules/ShortCircuitEvaluator.cs);
the other four are one mutant repeated in each synchronous rule's
asynchronous form.

## Equivalent: the decider returning `null` instead of the exhausted verdict

Line 44, `Conditional (false)` -- `return soFar.Count == total ? !stopOn : null;`
becomes `return null;`.

The mutated decider stops answering the exhausted-without-trigger case and
falls through. [`SequentialEvaluator`](../../csharp/src/VerdictRules/SequentialEvaluator.cs)'s
post-loop line is `decider(...) ?? vacuousResult`, and this evaluator
constructs its inner one with `vacuousResult: !stopOn` -- the identical
value the deleted branch returned. `SubResults` is the same list either way,
and `ShortCircuitEvaluator` builds `DecidedByIndices` itself, from its own
`stopOn` and the sub-results the shared loop returns, regardless of which
path ended the loop -- it never reads `SequentialEvaluator`'s generic
indices, which are the one thing the two branches would differ in.

That is load-bearing to the equivalence. **If `ShortCircuitEvaluator` ever
takes `SequentialEvaluator`'s generic `DecidedByIndices` instead of building
its own, this mutant becomes distinguishable and needs a test** -- the
post-loop branch names every evaluated child, where the in-loop branch names
only the one that stopped it.

## Equivalent: `ConfigureAwait(true)` on an already-completed value

`SyncFunctionRuleT.cs`, `SyncAndRuleT.cs`, `SyncOrRuleT.cs` and
`SyncNotRuleT.cs`, `Boolean mutation` -- in each synchronous rule's
`EvaluateAsync`, `ConfigureAwait(false)` becomes `ConfigureAwait(true)`.

`EvaluateAsync` awaits `EvaluateAsCompletedValue`, which either throws
before returning (a cancelled token, or the synchronous evaluation's own
exception) or returns `new ValueTask<RuleResult>(result)` -- a value that is
already complete. Awaiting a completed `ValueTask` continues synchronously
on the same stack and never schedules a continuation, so there is no
synchronization context for `ConfigureAwait` to choose between, and no
input on which the two spellings behave differently. This is the opposite
of the `ConfigureAwait` mutants described below, which were real: those
await sites can suspend, and these cannot.

The `ConfigureAwait(false)` stays, because the package convention is that
every `await` in library code carries it; a site that could later start
suspending then needs no second edit. **If a synchronous rule's
asynchronous form ever awaits something that can be pending, these
mutants become distinguishable and need a `ContextCaptureTests` case.**

An earlier run listed `vacuousResult: !stopOn` -> `stopOn` as caught by
four tests that Stryker did not credit. That mutant is now killed and
credited, because the synchronous composites' tests exercise the vacuous
polarity through the same evaluator constructor.

## What a previous run got wrong, and what fixed it

An earlier record listed nine `ConfigureAwait(false)` to
`ConfigureAwait(true)` mutants -- one at every await site in the package --
as an equivalence class. They were not equivalent. `ConfigureAwait` changes
only *where* a continuation resumes, never the value computed, so no
assertion on a `RuleResult` can tell them apart; but the difference is real
and matters to a consumer on a platform with a synchronization context, who
deadlocks if a continuation tries to resume on a context their
sync-over-async wrapper is still blocking.

That is testable, and
[`ContextCaptureTests.cs`](../../csharp/tests/VerdictRules.Tests/ContextCaptureTests.cs)
tests it: install a recording `SynchronizationContext`, run each entry point,
and assert nothing was posted back to it. The suite carries its own control
test, because without one every assertion would also pass against a context
nothing consults. Flipping a single `ConfigureAwait(false)` to `true` fails
seven of them.

This moved the score from 92.0% to 98.9% and is the reason to re-derive an
equivalence claim rather than carry it forward: "no test can distinguish
these" and "no test *does* distinguish these" are different statements, and
only the first justifies the listing.

## Related docs

- [`mutation-testing.md`](mutation-testing.md) -- why mutation testing, which
  tool per language, what a survivor obliges.
- [`../testing/csharp.md`](../testing/csharp.md) -- the suite these mutants
  are run against.
