"""Type-level proof for the synchronous rule family, checked by pyright in
strict mode (see ``test_sync_rule_typecheck.py``), never run.

Every ``# pyright: ignore[...]`` marks a line pyright must reject for exactly
that rule: ``reportUnnecessaryTypeIgnoreComment`` is an error here, so a
shape that stops being rejected fails the check. Every other line must
type-check cleanly.
"""

from __future__ import annotations

from verdict import (
    AndRule,
    FunctionRule,
    PredicateOutcome,
    Rule,
    RuleResult,
    RunResult,
    SequentialEvaluator,
    ShortCircuitEvaluator,
    SyncAndRule,
    SyncFunctionRule,
    SyncNotRule,
    SyncOrRule,
    SyncRule,
    SyncRulesEngine,
)


async def positive_async(n: int) -> PredicateOutcome:
    return PredicateOutcome(n > 0)


def positive(n: int) -> PredicateOutcome:
    return PredicateOutcome(n > 0)


def positive_bool(n: int) -> bool:
    return n > 0


def never(latest: RuleResult, so_far: object, total: int) -> bool | None:
    return None


async_leaf: FunctionRule[int] = FunctionRule("async", positive_async)
sync_leaf: SyncFunctionRule[int] = SyncFunctionRule("sync", positive)

# Rejected: a coroutine function, or a bare boolean, given to SyncFunctionRule.
SyncFunctionRule("x", positive_async)  # pyright: ignore[reportArgumentType]
SyncFunctionRule("x", positive_bool)  # pyright: ignore[reportArgumentType]

# Rejected: an asynchronous rule inside a synchronous composite.
SyncAndRule("x", [sync_leaf, async_leaf])  # pyright: ignore[reportArgumentType]
SyncOrRule("x", [async_leaf])  # pyright: ignore[reportArgumentType]
SyncNotRule("x", async_leaf)  # pyright: ignore[reportArgumentType]
SyncAndRule("x", [AndRule("y", [sync_leaf])])  # pyright: ignore[reportArgumentType]

# Rejected: an asynchronous rule given to an evaluator's synchronous member or the synchronous engine.
ShortCircuitEvaluator[int](False).evaluate_sync("x", [async_leaf], 0)  # pyright: ignore[reportArgumentType]
SequentialEvaluator[int](never, True).evaluate_sync("x", [async_leaf], 0)  # pyright: ignore[reportArgumentType]
SyncRulesEngine([async_leaf])  # pyright: ignore[reportArgumentType]

# Rejected: a value typed as an asynchronous rule narrowed into a synchronous position.
def narrow(rule: Rule[int]) -> SyncRule[int]:
    return rule  # pyright: ignore[reportReturnType]

# Accepted: synchronous trees return a RuleResult directly.
direct: RuleResult = SyncAndRule("x", [sync_leaf, SyncNotRule("n", sync_leaf)]).evaluate_sync(1)
leaves: list[SyncFunctionRule[int]] = [sync_leaf]
from_evaluator: RuleResult = ShortCircuitEvaluator[int](False).evaluate_sync("x", leaves, 1)
from_sequential: RuleResult = SequentialEvaluator[int](never, True).evaluate_sync("x", leaves, 1)
run: RunResult = SyncRulesEngine(leaves).run_all_sync(1)

# Accepted: a synchronous rule inside an asynchronous tree, from a literal list.
mixed: AndRule[int] = AndRule("x", [sync_leaf, async_leaf])
