<!-- Title: Mutation Survivors -- JS/TS -->
# Mutation survivors -- JS/TS

> The JS/TS package's surviving mutants, each with the proof it is
> behaviorally equivalent rather than a real gap. The bar a survivor has to
> clear to be listed instead of fixed is in
> [`mutation-testing.md`](mutation-testing.md#a-surviving-mutant-needs-one-of-two-things);
> the run itself is
> [`../../scripts/run_mutation_js.sh`](../../scripts/run_mutation_js.sh).

## Score: 367/368 detected (99.7%), one equivalent mutant, zero real gaps

[StrykerJS](https://stryker-mutator.io/docs/stryker-js/guides/nodejs/) against
[`js/packages/verdict-rules/src/`](../../js/packages/verdict-rules/src/),
through the 217-test suite, consuming `node --test`'s own TAP output. Of the
367 detected, 365 are killed by a failing test and 2 by a timeout.

| Module | Score | Survivors |
| :-- | --: | --: |
| `result.ts` | 100.0% | 0 |
| `errors.ts` | 100.0% | 0 |
| `engine.ts` | 100.0% | 0 |
| `sync-rule.ts` | 100.0% | 0 |
| `rule.ts` | 99.4% | 1 (equivalent) |

Every survivor is provably equivalent, and each has a proof below rather
than only an absence of failures.

## Equivalent: the decider returning `undefined` instead of the exhausted verdict

`rule.ts`, `ConditionalExpression` -- `if (soFar.length === total) return !stopOn;`
has its condition replaced with `false`, so the branch never runs.

The mutated decider falls through to `return undefined`, and
`SequentialEvaluator`'s post-loop line is `final ?? this.#vacuousResult` --
where `ShortCircuitEvaluator` runs the shared loop with `!stopOn`, the exact
value the skipped branch returned. `subResults` is the same array either
way, and `ShortCircuitEvaluator` builds `decidedByIndices` itself from its
own `stopOn`, regardless of which branch ended the loop, so the one field
that would differ between the in-loop and post-loop branches is never taken
from the generic rule.

That is load-bearing to the equivalence: **if `ShortCircuitEvaluator` ever
takes `SequentialEvaluator`'s generic `decidedByIndices` instead of building
its own, this mutant becomes distinguishable and needs a test.** C#'s run
carries the identical mutant with the identical proof.

## No longer present: the unreachable half of a defensive group guard

Earlier runs listed `rules.length === 0` in the engine's group lookup as an
equivalent survivor. The guard is gone: both engines now read groups
through one shared `RuleIndex`, whose buckets are created holding a rule,
so the lookup checks only for an absent group.

The first run with the synchronous family also surfaced one real gap,
closed since: `evaluateStepsSync`'s post-exhaustion decider call read
`soFar[soFar.length + 1]` without failing a test, because no test had a
decider that read the final call's arguments. `sync-rule.test.js` now
pins that call's arguments and a verdict reached only on it.

## What a previous run missed, and what fixed it

The run against the new result shape scored 94.65% with 13 survivors, 8 of
them in `result.ts`. All eight were real gaps in genuinely new code, and
five tests in
[`test/immutability.test.js`](../../js/packages/verdict-rules/test/immutability.test.js)
close them, taking `result.ts` to 100%:

| Gap | Closed by |
| :-- | :-- |
| Nothing covered a negative `decidedByIndices` entry, so three mutants on the bounds predicate survived -- the lower bound was unverified | `a negative index is rejected, not read from the end` |
| Nothing covered a non-integer entry | `a non-integer index is rejected` |
| The `RangeError` message was never asserted, so three mutants wiping it survived -- including the `join(", ")` separator, invisible to a single-index case | `the error names every offending index, the count, and the rule` |
| Nothing asserted the instances are actually frozen -- `readonly` is erased at runtime, so removing `Object.freeze` was unobservable | `a result instance is frozen, not merely typed readonly` |

The frozen one is worth singling out: a `readonly` field is a compile-time
claim only, so without that test the suite proved nothing about whether a
result a consumer already holds can be changed under them.

## Related docs

- [`mutation-testing.md`](mutation-testing.md) -- why mutation testing, which
  tool per language, what a survivor obliges.
- [`../testing/js.md`](../testing/js.md) -- the suite these mutants are run
  against.
