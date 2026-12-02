<!-- Title: Extending — Synchronous Rules (Python) -->
# Synchronous rules: Python

> The concept, the diagram, and the contract are in
> [`README.md`](README.md) — read that first. This page is the concrete
> Python code.

## A decision with no event loop

```python
from dataclasses import dataclass

from verdict import AndRule, FunctionRule, PredicateOutcome, SyncAndRule, SyncFunctionRule


@dataclass(frozen=True)
class Person:
    age: int
    country: str


def adult(person: Person) -> PredicateOutcome:
    return PredicateOutcome(person.age >= 18, f"age {person.age}")


def resident(person: Person) -> PredicateOutcome:
    return PredicateOutcome(person.country == "nz")


eligible = SyncAndRule("eligible", [SyncFunctionRule("adult", adult), SyncFunctionRule("resident", resident)])

verdict = eligible.evaluate_sync(Person(age=21, country="nz"))
print(verdict.passed)  # True
print([leaf.rule_name for leaf in eligible.evaluate_sync(Person(age=15, country="nz")).failing_leaves])  # ['adult']
```

## A synchronous rule inside an asynchronous tree

```python
import asyncio


async def credit_check(person: Person) -> PredicateOutcome:
    await asyncio.sleep(0)  # stands in for a real call
    return PredicateOutcome(True)


mixed = AndRule("eligible", [SyncFunctionRule("adult", adult), FunctionRule("credit", credit_check)])
print(asyncio.run(mixed.evaluate(Person(age=21, country="nz"))).passed)  # True
```

The reverse — a `FunctionRule` inside a `SyncAndRule`, or passed to
`ShortCircuitEvaluator.evaluate_sync` — is rejected by pyright in strict
mode (protocol member `evaluate_sync` missing). Without a type checker it
raises `TypeError` at construction or at the call, before any rule runs.

## Your own synchronous rule

Implement `evaluate_sync`, and an `evaluate` coroutine that returns it.
Calling `evaluate` only creates the coroutine, so the asynchronous form
never raises at the call; awaiting it raises what `evaluate_sync` would.

```python
from typing import Sequence

from verdict import RuleResult, SequentialEvaluator, SyncRule


def _at_least_two(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
    passed = sum(r.passed for r in so_far)
    if passed >= 2:
        return True
    return False if passed + (total - len(so_far)) < 2 else None


class AtLeastTwo:
    """Passes once two sub-rules pass; a synchronous rule."""

    _evaluator: SequentialEvaluator[Person] = SequentialEvaluator(_at_least_two, vacuous_result=False)

    def __init__(self, name: str, rules: Sequence[SyncRule[Person]], group: str | None = None) -> None:
        self.name = name
        self.group = group
        self._rules = tuple(rules)

    def evaluate_sync(self, context: Person) -> RuleResult:
        return self._evaluator.evaluate_sync(self.name, self._rules, context)

    async def evaluate(self, context: Person) -> RuleResult:
        return self.evaluate_sync(context)


two = AtLeastTwo("two_of_three", [SyncFunctionRule("adult", adult), SyncFunctionRule("resident", resident)])
print(isinstance(two, SyncRule))  # True
print(SyncAndRule("outer", [two]).evaluate_sync(Person(age=30, country="nz")).passed)  # True
print(asyncio.run(two.evaluate(Person(age=30, country="au"))).passed)  # False
```

`asyncio.run(rule.evaluate(...))` appears above only to show the
asynchronous form. When a decision is synchronous, call `evaluate_sync`
rather than starting an event loop per call.

## Related

- [`README.md`](README.md) — the spec this implements.
- [`../../../python/examples/graduation_verdict/graduation_verdict.py`](../../../python/examples/graduation_verdict/graduation_verdict.py)
  — `build_graduation_check_sync` and `SyncAtLeastNRule`, the full worked
  version, run against the shared fixture.
