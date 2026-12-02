# Python — agent notes

What is specific to the Python SDK, and to writing Python that uses it.
The engine's own general guarantees are in `SKILL.md`, not repeated here.

## Install and import

```bash
pip install verdict-rules
```

```python
from verdict import (
    AndRule, CompositeRule, FunctionRule, NotRule, OrRule,
    PredicateOutcome, Rule, RuleResult, RulesEngine, RunResult,
    SyncAndRule, SyncFunctionRule, SyncNotRule, SyncOrRule, SyncRule, SyncRulesEngine,
)
```

> Note: The distribution is **`verdict-rules`**; the import is **`verdict`**.

## The API, in one screen

```python
Rule[TContext]             # Protocol: name, group, async evaluate(context: TContext) -> RuleResult
                           # dict and typed (dataclass, TypedDict) contexts are equally first-class
FunctionRule(name, predicate, group=None) # TContext inferred from the predicate's own annotation
AndRule(name, rules, group=None)          # passes only if every sub-rule passes
OrRule(name, rules, group=None)           # passes as soon as one does
NotRule(name, rule, group=None)           # passes exactly when the one wrapped rule fails

rule.sub_rules                            # a composite's parts, un-evaluated; one element for NotRule
isinstance(rule, CompositeRule)           # is it a composite? a leaf is not one

engine = RulesEngine(rules)
await engine.run_all(context)             # every rule, never short-circuits
await engine.run_named(name, context)     # one rule; raises KeyError if absent
await engine.run_group(group, context)    # one group;  raises KeyError if absent
await engine.try_run_named(name, context) # -> RuleResult | None
await engine.try_run_group(group, context)# -> RunResult  | None
engine.rule_names, engine.group_names     # tuples of what exists

PredicateOutcome(passed, detail="", data=None)   # what a predicate returns; it has no name field
RuleResult(rule_name, passed, detail="", data=None, sub_results=(), decided_by_indices=())
RunResult(passed, results)                       # all three are frozen dataclasses
```

A predicate reports a `PredicateOutcome`; the `FunctionRule` wrapping it
owns the name and builds the `RuleResult`:

```python
async def over_18(context: dict) -> PredicateOutcome:
    age = context["age"]
    return PredicateOutcome(passed=age >= 18, detail=f"age {age}")

rule = FunctionRule("over_18", over_18)
```

## Reading a result

```python
result.sub_results     # this result's own children, exactly what it evaluated
result.decided_by      # which of those explain this result's own verdict
result.leaves          # every leaf reachable from here, flattened
result.failing_leaves  # the leaves explaining a failure
```

`RunResult` exposes `leaves`/`failing_leaves` too, flattened across every
rule the run evaluated. Both forward to each result's own view -- in
particular `failing_leaves` is **not** a filter over `leaves`, because a
result's verdict is not a function of its leaves' verdicts (a failed
`NotRule` is its own failing leaf; a passed `OrRule` may hold a failed
branch it recovered from).

**Only `sub_results` and `decided_by_indices` are stored.** The other three
are `@property` accessors computed on access, so a result is a finite tree
and `json.dumps(dataclasses.asdict(result))` works -- use that, not a
hand-written tree walker. Build one by passing
positions, not children:

```python
RuleResult(rule_name="pair", passed=False, sub_results=(a, b), decided_by_indices=(1,))
```

An index naming a child the result does not have raises `IndexError` at
construction.

Key an audit trail on a leaf's own `rule_name`, never a composite's:

```python
verdict = await graduates.evaluate(student)
if not verdict.passed:
    log.warning(
        "refused by %s",
        ", ".join(leaf.rule_name for leaf in verdict.failing_leaves),
    )
```

Composites short-circuit, so these hold only what was evaluated: a passing
`OrRule` has no failing leaves even when an earlier branch failed on the
way to that pass. **A failed `AndRule` reports the failing leaves of the
one sub-rule that stopped it** -- a single leaf only when that sub-rule is
itself a leaf, and several when it is a composite that failed on more than
one of its own. Read the whole list; indexing `[0]` names one of several
causes without saying so.

## Walking a rule tree

A composite exposes the rules it was built from, before anything is
evaluated. Test for the `CompositeRule` protocol, never for concrete types —
an `isinstance` chain over `AndRule`/`OrRule`/`NotRule` silently walks past
any other composite, your own included, and reports the rules inside it as
absent rather than failing:

```python
def leaf_names(rule: Rule[TContext]) -> list[str]:
    if isinstance(rule, CompositeRule):
        return [n for part in rule.sub_rules for n in leaf_names(part)]
    return [rule.name]
```

Your own composite satisfies the protocol by having `sub_rules`; nothing to
register. `sub_rules` is what was *built* — the result views are what *ran*,
and they differ because a composite short-circuits.

## Synchronous rules

```python
SyncRule[TContext]                        # Protocol: a Rule with evaluate_sync(context) -> RuleResult
SyncFunctionRule(name, predicate, group=None)  # predicate: plain def (context) -> PredicateOutcome
SyncAndRule(name, rules, group=None)      # rules: Sequence[SyncRule[TContext]]
SyncOrRule(name, rules, group=None)
SyncNotRule(name, rule, group=None)
evaluator.evaluate_sync(name, rules, context)  # on SequentialEvaluator and ShortCircuitEvaluator

engine = SyncRulesEngine(rules)           # run_all_sync, run_named_sync, try_run_named_sync,
                                          # run_group_sync, try_run_group_sync
```

```python
def adult(person: dict) -> PredicateOutcome:
    return PredicateOutcome(passed=person["age"] >= 18)

eligible = SyncAndRule("eligible", [SyncFunctionRule("adult", adult)])
verdict = eligible.evaluate_sync({"age": 21})   # a RuleResult, no event loop
```

Every `Sync*` rule is also a `Rule`: it fits an `AndRule` beside
`FunctionRule`s, and `await rule.evaluate(ctx)` returns what
`evaluate_sync` returns. A `FunctionRule` in a `SyncAndRule` is a pyright
error (no `evaluate_sync`); without a checker the constructor (or the
evaluator's `evaluate_sync`) raises `TypeError` before any rule runs. An `async def` passed to `SyncFunctionRule` is rejected with
the predicate-shape `TypeError`.

Your own synchronous rule: `name`, `group`, `def evaluate_sync(self,
context) -> RuleResult`, and `async def evaluate(self, context): return
self.evaluate_sync(context)`. Never wrap `asyncio.run(rule.evaluate(...))`
around each decision when the tree can be synchronous. The synchronous
composites take `Sequence`, so a `list[SyncFunctionRule[T]]` is accepted;
`AndRule` takes `list[Rule[T]]`, so a variable annotated
`list[SyncRule[T]]` needs a `list[Rule[T]]` annotation to pass to it under
pyright.

## Which run mode

| Need | Reach for |
| --- | --- |
| One fast pass/fail verdict | A composite's own `evaluate()` |
| Every rule's own outcome (a status page, an audit trail) | `engine.run_all()` |
| One named rule/group; absence would be a bug | The strict lookup — raises |
| One named rule/group; absence is expected, your domain decides what it means | The non-raising lookup |
