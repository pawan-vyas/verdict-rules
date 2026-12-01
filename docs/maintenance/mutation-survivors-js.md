<!-- Title: Mutation Survivors -- JS/TS -->
# Mutation survivors -- JS/TS

> The JS/TS package's surviving mutants, each with the proof it is
> behaviorally equivalent rather than a real gap. The bar a survivor has to
> clear to be listed instead of fixed is in
> [`mutation-testing.md`](mutation-testing.md#a-surviving-mutant-needs-one-of-two-things);
> the run itself is
> [`../../scripts/run_mutation_js.sh`](../../scripts/run_mutation_js.sh).

## Score: 250/252 detected (99.2%), two equivalent mutants, zero real gaps

[StrykerJS](https://stryker-mutator.io/docs/stryker-js/guides/nodejs/) against
[`js/packages/verdict-rules/src/`](../../js/packages/verdict-rules/src/),
through the 162-test suite, consuming `node --test`'s own TAP output. Of the
250 detected, 248 are killed by a failing test and 2 by a timeout.

| Module | Score | Survivors |
| :-- | --: | --: |
| `result.ts` | 100.0% | 0 |
| `errors.ts` | 100.0% | 0 |
| `engine.ts` | 98.3% | 1 (equivalent) |
| `rule.ts` | 99.2% | 1 (equivalent) |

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

## Equivalent: the unreachable half of a defensive group guard

`engine.ts`, `ConditionalExpression` -- in
`if (rules === undefined || rules.length === 0) return undefined;`, the
second clause is replaced with `false`.

`#byGroup` entries are only ever created as `set(rule.group, [rule])`, with
one rule already in them, and only ever grown by `push`. A stored empty
array is unconstructible, so `rules.length === 0` is unreachable and
deleting it changes nothing. The first clause does all the real work: an
absent group yields `undefined`, and removing *that* clause is caught.

Kept rather than deleted, deliberately: the degenerate case stays explicit
at the guard rather than relying on a reader reconstructing the
index-construction argument above. That makes it dead code with a purpose,
which is why it is listed here instead of removed.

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
