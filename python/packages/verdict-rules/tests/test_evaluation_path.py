"""Pins that each evaluator builds its result once, from one sequential loop,
with nothing observable changed: the same results whether a predicate
suspends or returns at once, ``evaluate`` still a coroutine function, and a
predicate's exception raised where the evaluation is awaited."""

from __future__ import annotations

import asyncio
import inspect
from typing import Callable, Sequence

import pytest

from verdict.result import RuleResult
from verdict.rule import (
    AndRule,
    FunctionRule,
    NotRule,
    OrRule,
    PredicateOutcome,
    Rule,
    SequentialEvaluator,
    ShortCircuitEvaluator,
)


def _immediate(name: str, passed: bool) -> FunctionRule[object]:
    """A rule whose predicate returns without suspending."""
    async def predicate(context: object) -> PredicateOutcome:
        return PredicateOutcome(passed=passed, detail=f"{name} detail")
    return FunctionRule(name, predicate)


def _suspending(name: str, passed: bool) -> FunctionRule[object]:
    """A rule whose predicate suspends once before reporting."""
    async def predicate(context: object) -> PredicateOutcome:
        await asyncio.sleep(0)
        return PredicateOutcome(passed=passed, detail=f"{name} detail")
    return FunctionRule(name, predicate)


def _tree(leaf: Callable[[str, bool], FunctionRule[object]]) -> Rule[object]:
    """The same tree of every shipped composite over leaves built by ``leaf``."""
    return AndRule("all", [
        OrRule("any", [leaf("a", False), leaf("b", True)]),
        NotRule("not", leaf("c", False)),
        AndRule("inner", [leaf("d", True), leaf("e", False), leaf("f", True)]),
    ])


def _shape(result: RuleResult) -> str:
    """Everything a result carries, recursively, as one comparable string."""
    children = ";".join(_shape(sub) for sub in result.sub_results)
    indices = ",".join(str(i) for i in result.decided_by_indices)
    return f"{result.rule_name}:{result.passed}:{result.detail}:[{indices}]({children})"


async def test_suspending_and_immediate_predicates_produce_the_same_result() -> None:
    now = await _tree(_immediate).evaluate(None)
    later = await _tree(_suspending).evaluate(None)

    assert _shape(later) == _shape(now)
    assert now.passed is False
    assert [leaf.rule_name for leaf in now.failing_leaves] == ["e"]


def test_every_evaluate_is_still_a_coroutine_function() -> None:
    for method in (
        SequentialEvaluator.evaluate,
        ShortCircuitEvaluator.evaluate,
        FunctionRule.evaluate,
        AndRule.evaluate,
        OrRule.evaluate,
        NotRule.evaluate,
    ):
        assert inspect.iscoroutinefunction(method), method.__qualname__


async def test_a_predicate_raising_surfaces_where_each_evaluation_is_awaited() -> None:
    async def raising(context: object) -> PredicateOutcome:
        raise RuntimeError("boom")

    thrower = FunctionRule("raises", raising)
    evaluations = [
        lambda: SequentialEvaluator(lambda *_: None, vacuous_result=True).evaluate("seq", [thrower], None),
        lambda: ShortCircuitEvaluator(stop_on=False).evaluate("short", [_immediate("first", True), thrower], None),
        lambda: AndRule("all", [thrower]).evaluate(None),
        lambda: OrRule("any", [NotRule("not", thrower)]).evaluate(None),
    ]

    for evaluate in evaluations:
        pending = evaluate()
        assert inspect.iscoroutine(pending)
        with pytest.raises(RuntimeError, match="boom"):
            await pending


async def test_the_sequential_and_short_circuit_evaluators_differ_only_in_the_deciding_indices() -> None:
    rules = [_immediate("a", True), _immediate("b", False)]

    def stop_on_failure(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
        if not latest.passed:
            return False
        return True if len(so_far) == total else None

    generic = await SequentialEvaluator(stop_on_failure, vacuous_result=True).evaluate("x", rules, None)
    short_circuit = await ShortCircuitEvaluator(stop_on=False).evaluate("x", rules, None)

    # Failing on the last sub-rule: the generic rule cannot tell it from a
    # full pass, so it names every child; the short-circuit evaluator names
    # the trigger.
    assert generic.decided_by_indices == (0, 1)
    assert short_circuit.decided_by_indices == (1,)
    assert short_circuit.passed is generic.passed
    assert [_shape(s) for s in short_circuit.sub_results] == [_shape(s) for s in generic.sub_results]


async def test_the_sequential_evaluator_forwards_the_context_to_every_sub_rule() -> None:
    seen: list[object] = []

    async def recording(context: object) -> PredicateOutcome:
        seen.append(context)
        return PredicateOutcome(passed=True)

    context = object()
    await SequentialEvaluator(lambda *_: None, vacuous_result=True).evaluate(
        "seq", [FunctionRule("a", recording), FunctionRule("b", recording)], context
    )

    assert seen == [context, context]


@pytest.mark.parametrize(
    ("composite", "trigger"),
    [(AndRule, False), (OrRule, True)],
)
async def test_a_composite_stopping_on_its_third_sub_rule_names_only_that_one(
    composite: type[AndRule[object]] | type[OrRule[object]], trigger: bool
) -> None:
    rules: list[Rule[object]] = [
        _immediate("first", not trigger),
        _immediate("second", not trigger),
        _immediate("third", trigger),
        _immediate("unreached", trigger),
    ]

    result = await composite("composite", rules).evaluate(None)

    assert result.rule_name == "composite"
    assert result.passed is trigger
    assert [sub.rule_name for sub in result.sub_results] == ["first", "second", "third"]
    assert result.decided_by_indices == (2,)
