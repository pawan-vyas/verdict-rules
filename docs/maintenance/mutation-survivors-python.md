<!-- Title: Mutation Survivors — Python -->
# Mutation survivors — Python

> The Python package's surviving mutants, each with the proof it is
> behaviorally equivalent rather than a real gap (none today), plus the one thing
> mutmut cannot reach here. The bar a survivor has to clear to be listed
> instead of fixed is in
> [`mutation-testing.md`](mutation-testing.md#a-surviving-mutant-needs-one-of-two-things);
> the run itself is
> [`../../scripts/run_mutation_python.sh`](../../scripts/run_mutation_python.sh).

## Score: 462/462 killed (100%), no survivors

mutmut 3.8.0, against `python/packages/verdict-rules/src/verdict/`:

| Module | Mutants | Survivors |
| :-- | --: | --: |
| `rule.py` | 266 | 0 |
| `sync_rule.py` | 108 | 0 |
| `engine.py` | 45 | 0 |
| `result.py` | 43 | 0 |
| `__init__.py` | 0 | -- |

The first run with the synchronous family left ten survivors, all real
gaps the new tests then closed: six on `_evaluate_steps_sync`'s
post-exhaustion decider call and its fallback (no test had a decider that
answers only on that final call, or that reads the final call's
arguments), two on `SyncOrRule.evaluate`/`SyncNotRule.evaluate` passing
the context through (every asynchronous-form test had used
context-independent rules), one on closing a coroutine an `async`
predicate returned (the test had only checked the `TypeError`, not that
the coroutine ended closed), and the matching `evaluate_sync` argument.

`rm -rf python/packages/verdict-rules/mutants/` before re-running after a
source change. A stale cache reports against code that no longer exists and
understates the mutant count, which reads as a clean run rather than a
skipped one.

The equivalent mutant earlier runs listed -- an explicit `sub_results=()`
on `SequentialEvaluator`'s empty-list branch -- no longer exists: both
evaluators now build their result through one shared loop, whose empty
branch hands an empty sequence to the evaluator's own result builder.

## What mutation testing does not cover here: the derived accessors

`result.py`'s two `__post_init__` methods mutate normally (43 mutants, all
killed, by
[`tests/test_immutability.py`](../../python/packages/verdict-rules/tests/test_immutability.py)).
Its five `@property` accessors — `decided_by`, `leaves` and `failing_leaves`
on `RuleResult`, `leaves` and `failing_leaves` on `RunResult` — generate
**zero** mutants, despite containing real conditional logic (`if not
self.sub_results`, `if self.passed`, three independent comprehensions, one of
them the index-to-child mapping `decided_by` is entirely made of).

This is a mutmut 3.8.0 limitation, isolated to a minimal reproduction: a
`@property`- or `@functools.cached_property`-decorated method inside a
`@dataclass`-decorated class — frozen or not — produces zero mutants. The
identical body as a `@staticmethod`, or as an undecorated method, mutates
normally; a `@property` in a plain non-dataclass class mutates normally.
mutmut finds the candidate mutations when its generator
(`mutmut.mutation.file_mutation.create_mutations`) is called directly, and
drops them at the next step up (`mutate_file_contents`), which is what a real
run uses.

Nothing here is listed as equivalent, because equivalence requires an actual
mutant to be indistinguishable from the original and there is no mutant to
begin with. The accessors are instead held by direct unit tests —
`TestLeaves`/`TestFailingLeaves`/`TestSerialization` in
[`tests/test_result.py`](../../python/packages/verdict-rules/tests/test_result.py),
`TestDecidedBy` in
[`tests/test_composition.py`](../../python/packages/verdict-rules/tests/test_composition.py)
— whose adequacy was confirmed the way a survivor would otherwise confirm it:
by reverting each property's logic by hand and watching those tests fail.
Replacing `decided_by`'s body with `list(self.sub_results)`, for instance,
fails seven tests across three files.

`__init__.py` generates zero mutants for the ordinary reason — it re-exports
and holds no logic.

## Related docs

- [`mutation-testing.md`](mutation-testing.md) — why mutation testing, which
  tool per language, what a survivor obliges.
- [`../testing/python.md`](../testing/python.md) — the suite these mutants are
  run against.
