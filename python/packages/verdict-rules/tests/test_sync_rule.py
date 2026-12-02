"""Synchronous rules: the leaf, the composites, the evaluators' synchronous
members, the engine, a synchronous rule inside an asynchronous tree, and a
differential suite against the asynchronous family over the same predicates."""

from __future__ import annotations

import inspect
from typing import Any, Sequence

import pytest

from verdict import (
    AndRule,
    FunctionRule,
    NotRule,
    OrRule,
    PredicateOutcome,
    Rule,
    RuleResult,
    RulesEngine,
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


def _counting(name: str, passes: bool, log: list[str], group: str | None = None) -> SyncFunctionRule[Any]:
    def predicate(_: Any) -> PredicateOutcome:
        log.append(name)
        return PredicateOutcome(passed=passes, detail=f"{name} detail")

    return SyncFunctionRule(name, predicate, group=group)


def _throwing(name: str, error: Exception, log: list[str]) -> SyncFunctionRule[Any]:
    def predicate(_: Any) -> PredicateOutcome:
        log.append(name)
        raise error

    return SyncFunctionRule(name, predicate)


def _shape(result: RuleResult) -> str:
    """Everything a result carries, recursively, as one comparable string."""
    subs = ";".join(_shape(r) for r in result.sub_results)
    return f"{result.rule_name}:{result.passed}:{result.detail}:{result.data}:{list(result.decided_by_indices)}({subs})"


class TestSyncFunctionRule:
    def test_builds_the_result_from_the_predicates_outcome(self) -> None:
        payload = object()
        rule = SyncFunctionRule(
            "adult", lambda age: PredicateOutcome(age >= 18, "age check", payload), group="eligibility"
        )

        result = rule.evaluate_sync(21)

        assert result.rule_name == "adult"
        assert result.passed is True
        assert result.detail == "age check"
        assert result.data is payload
        assert result.sub_results == ()
        assert rule.group == "eligibility"
        assert rule.evaluate_sync(17).passed is False

    async def test_evaluate_returns_the_same_result(self) -> None:
        rule = SyncFunctionRule("adult", lambda age: PredicateOutcome(age >= 18))

        assert _shape(await rule.evaluate(21)) == _shape(rule.evaluate_sync(21))

    def test_evaluate_sync_raises_the_predicates_exception(self) -> None:
        error = ValueError("boom")

        with pytest.raises(ValueError) as caught:
            _throwing("broken", error, []).evaluate_sync(0)
        assert caught.value is error

    async def test_calling_evaluate_never_raises_and_awaiting_it_does(self) -> None:
        error = ValueError("boom")
        log: list[str] = []

        coroutine = _throwing("broken", error, log).evaluate(0)

        assert log == []
        with pytest.raises(ValueError) as caught:
            await coroutine
        assert caught.value is error

    def test_a_coroutine_from_an_async_predicate_is_closed_and_rejected(self) -> None:
        async def by_mistake(_: Any) -> PredicateOutcome:
            return PredicateOutcome(True)

        returned: list[Any] = []

        def predicate(context: Any) -> Any:
            coroutine = by_mistake(context)
            returned.append(coroutine)
            return coroutine

        rule = SyncFunctionRule("async-by-mistake", predicate)

        with pytest.raises(TypeError, match="FunctionRule 'async-by-mistake': predicate must return a PredicateOutcome"):
            rule.evaluate_sync(0)
        assert inspect.getcoroutinestate(returned[0]) == inspect.CORO_CLOSED

    def test_a_rule_result_from_the_predicate_is_rejected(self) -> None:
        rule = SyncFunctionRule("stale", lambda _: RuleResult("stale", True))  # type: ignore[arg-type,return-value]

        with pytest.raises(TypeError, match="got 'RuleResult'"):
            rule.evaluate_sync(0)

    def test_is_a_sync_rule_and_a_rule(self) -> None:
        rule = SyncFunctionRule("leaf", lambda _: PredicateOutcome(True))

        assert isinstance(rule, SyncRule)
        assert isinstance(rule, Rule)
        assert not isinstance(FunctionRule("async", _async_true), SyncRule)

    def test_repr_names_the_rule_and_its_group(self) -> None:
        assert repr(SyncFunctionRule("leaf", lambda _: PredicateOutcome(True))) == 'SyncFunctionRule "leaf"'
        assert repr(SyncFunctionRule("leaf", lambda _: PredicateOutcome(True), "core")) == 'SyncFunctionRule "leaf" (core)'


async def _async_true(_: Any) -> PredicateOutcome:
    return PredicateOutcome(True)


class TestSyncAndRule:
    def test_stops_at_the_first_failure(self) -> None:
        log: list[str] = []
        rule = SyncAndRule("all", [_counting("a", True, log), _counting("b", False, log), _counting("c", True, log)])

        result = rule.evaluate_sync(0)

        assert result.passed is False
        assert log == ["a", "b"]
        assert result.decided_by_indices == (1,)

    def test_runs_everything_when_all_pass_and_every_one_decides(self) -> None:
        log: list[str] = []
        result = SyncAndRule("all", [_counting("a", True, log), _counting("b", True, log)]).evaluate_sync(0)

        assert result.passed is True
        assert log == ["a", "b"]
        assert result.decided_by_indices == (0, 1)

    def test_a_failure_on_the_last_sub_rule_is_the_one_that_decides(self) -> None:
        result = SyncAndRule("all", [_counting("a", True, []), _counting("b", False, [])]).evaluate_sync(0)

        assert result.decided_by_indices == (1,)

    def test_empty_vacuously_passes(self) -> None:
        result = SyncAndRule[Any]("all", []).evaluate_sync(0)

        assert result.passed is True
        assert result.sub_results == ()
        assert SyncAndRule.VACUOUS_RESULT is AndRule.VACUOUS_RESULT is True

    @pytest.mark.parametrize("position", [0, 1, 2])
    async def test_a_raise_stops_evaluation_in_both_forms(self, position: int) -> None:
        error = ValueError("boom")

        def build(log: list[str]) -> SyncAndRule[Any]:
            return SyncAndRule(
                "all",
                [_throwing(f"r{i}", error, log) if i == position else _counting(f"r{i}", True, log) for i in range(3)],
            )

        sync_log: list[str] = []
        async_log: list[str] = []
        with pytest.raises(ValueError) as sync_caught:
            build(sync_log).evaluate_sync(0)
        with pytest.raises(ValueError) as async_caught:
            await build(async_log).evaluate(0)

        assert sync_caught.value is error and async_caught.value is error
        expected = [f"r{i}" for i in range(position + 1)]
        assert sync_log == expected
        assert async_log == expected

    def test_copies_its_sub_rules_and_reads_as_a_composite(self) -> None:
        a = _counting("a", True, [])
        passed: list[SyncRule[Any]] = [a]
        rule = SyncAndRule("all", passed)

        passed.append(_counting("b", False, []))

        assert list(rule.sub_rules) == [a]
        assert rule.evaluate_sync(0).passed is True

    def test_repr(self) -> None:
        assert repr(SyncAndRule("all", [_counting("a", True, [])], "core")) == 'SyncAndRule "all" (core) — 1 sub-rule(s)'
        assert repr(SyncAndRule[Any]("all", [])) == 'SyncAndRule "all" — 0 sub-rule(s)'


class TestSyncOrRule:
    def test_stops_at_the_first_pass(self) -> None:
        log: list[str] = []
        result = SyncOrRule(
            "any", [_counting("a", False, log), _counting("b", True, log), _counting("c", False, log)]
        ).evaluate_sync(0)

        assert result.passed is True
        assert log == ["a", "b"]
        assert result.decided_by_indices == (1,)

    def test_runs_everything_when_all_fail(self) -> None:
        log: list[str] = []
        result = SyncOrRule("any", [_counting("a", False, log), _counting("b", False, log)]).evaluate_sync(0)

        assert result.passed is False
        assert log == ["a", "b"]
        assert result.decided_by_indices == (0, 1)

    def test_empty_vacuously_fails(self) -> None:
        assert SyncOrRule[Any]("any", []).evaluate_sync(0).passed is False
        assert SyncOrRule.VACUOUS_RESULT is OrRule.VACUOUS_RESULT is False

    async def test_both_forms_agree_and_parts_are_readable(self) -> None:
        rule = SyncOrRule("any", [_counting("a", False, []), _counting("b", True, [])], "core")

        assert _shape(await rule.evaluate(0)) == _shape(rule.evaluate_sync(0))
        assert len(rule.sub_rules) == 2
        assert repr(rule) == 'SyncOrRule "any" (core) — 2 sub-rule(s)'
        assert repr(SyncOrRule[Any]("any", [])) == 'SyncOrRule "any" — 0 sub-rule(s)'


class TestSyncNotRule:
    @pytest.mark.parametrize("inner_passes", [True, False])
    async def test_inverts_and_keeps_the_inner_result_as_the_decider(self, inner_passes: bool) -> None:
        log: list[str] = []
        rule = SyncNotRule("not", _counting("inner", inner_passes, log))

        result = rule.evaluate_sync(0)

        assert result.passed is (not inner_passes)
        assert log == ["inner"]
        assert [r.rule_name for r in result.sub_results] == ["inner"]
        assert result.decided_by_indices == (0,)
        assert _shape(await rule.evaluate(0)) == _shape(result)

    async def test_a_raising_inner_rule(self) -> None:
        error = ValueError("boom")
        rule = SyncNotRule("not", _throwing("inner", error, []))

        with pytest.raises(ValueError):
            rule.evaluate_sync(0)
        with pytest.raises(ValueError):
            await rule.evaluate(0)

    def test_parts_and_repr(self) -> None:
        inner = _counting("inner", True, [])

        assert list(SyncNotRule("not", inner).sub_rules) == [inner]
        assert repr(SyncNotRule("not", inner, "core")) == 'SyncNotRule "not" (core)'
        assert repr(SyncNotRule("not", inner)) == 'SyncNotRule "not"'


def _two_passes(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
    return True if sum(r.passed for r in so_far) >= 2 else None


class TestEvaluateSync:
    def test_sequential_stops_where_the_decider_stops(self) -> None:
        log: list[str] = []
        result = SequentialEvaluator[Any](_two_passes, vacuous_result=False).evaluate_sync(
            "two",
            [_counting("a", True, log), _counting("b", False, log), _counting("c", True, log), _counting("d", True, log)],
            0,
        )

        assert result.passed is True
        assert result.rule_name == "two"
        assert log == ["a", "b", "c"]
        assert result.decided_by_indices == (2,)

    def test_sequential_falls_back_to_the_vacuous_result(self) -> None:
        result = SequentialEvaluator[Any](_two_passes, vacuous_result=False).evaluate_sync(
            "two", [_counting("a", True, []), _counting("b", False, [])], 0
        )

        assert result.passed is False
        assert result.decided_by_indices == (0, 1)

    def test_sequential_takes_the_deciders_verdict_once_everything_ran(self) -> None:
        def all_seen(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
            return True if len(so_far) == total else None

        result = SequentialEvaluator[Any](all_seen, vacuous_result=False).evaluate_sync(
            "x", [_counting("a", False, []), _counting("b", False, [])], 0
        )

        assert result.passed is True

    @pytest.mark.parametrize("vacuous", [True, False])
    def test_sequential_returns_the_vacuous_result_for_no_rules(self, vacuous: bool) -> None:
        calls: list[int] = []

        def decider(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
            calls.append(1)
            return None

        result = SequentialEvaluator[Any](decider, vacuous_result=vacuous).evaluate_sync("none", [], 0)

        assert result.passed is vacuous
        assert calls == []

    def test_sequential_calls_the_decider_once_more_after_exhaustion_with_the_real_arguments(self) -> None:
        calls: list[tuple[str, tuple[str, ...], int]] = []

        def decider(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
            calls.append((latest.rule_name, tuple(r.rule_name for r in so_far), total))
            return None

        result = SequentialEvaluator[Any](decider, vacuous_result=False).evaluate_sync(
            "e", [_counting("a", True, []), _counting("b", True, []), _counting("c", True, [])], 0
        )

        assert calls[-1] == ("c", ("a", "b", "c"), 3)
        assert len(calls) == 4
        assert result.rule_name == "e"
        assert result.passed is False
        assert result.decided_by_indices == (0, 1, 2)

    def test_sequential_honours_a_verdict_reached_only_on_the_final_decider_call(self) -> None:
        seen: list[int] = []

        def decider(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
            seen.append(1)
            return None if len(seen) <= total else True

        result = SequentialEvaluator[Any](decider, vacuous_result=False).evaluate_sync(
            "e", [_counting("a", True, []), _counting("b", True, [])], 0
        )

        assert result.passed is True

    @pytest.mark.parametrize(
        ("stop_on", "outcomes", "passed", "ran", "decided_by"),
        [
            (False, [True, False, True], False, 2, (1,)),
            (False, [True, True], True, 2, (0, 1)),
            (True, [False, True, False], True, 2, (1,)),
            (True, [False, False], False, 2, (0, 1)),
            (True, [], False, 0, ()),
            (False, [], True, 0, ()),
        ],
    )
    async def test_short_circuit_matches_its_async_form(
        self, stop_on: bool, outcomes: list[bool], passed: bool, ran: int, decided_by: tuple[int, ...]
    ) -> None:
        sync_log: list[str] = []
        async_log: list[str] = []
        evaluator = ShortCircuitEvaluator[Any](stop_on)

        result = evaluator.evaluate_sync("x", [_counting(f"r{i}", o, sync_log) for i, o in enumerate(outcomes)], 0)
        async_result = await evaluator.evaluate("x", [_counting(f"r{i}", o, async_log) for i, o in enumerate(outcomes)], 0)

        assert result.passed is passed
        assert len(sync_log) == ran
        assert result.decided_by_indices == decided_by
        assert _shape(result) == _shape(async_result)
        assert sync_log == async_log


class TestRunTimeGuard:
    """Without a type checker, an asynchronous rule in a synchronous position
    raises TypeError before any rule runs."""

    @staticmethod
    def _async_rule() -> Any:
        return FunctionRule("async", _async_true)

    def test_every_composite_and_the_engine_refuse_it_at_construction(self) -> None:
        cases = [
            (lambda: SyncAndRule("all", [_counting("a", True, []), self._async_rule()]), "SyncAndRule 'all'"),
            (lambda: SyncOrRule("any", [self._async_rule()]), "SyncOrRule 'any'"),
            (lambda: SyncNotRule("not", self._async_rule()), "SyncNotRule 'not'"),
            (lambda: SyncRulesEngine([self._async_rule()]), "SyncRulesEngine"),
        ]
        for build, owner in cases:
            with pytest.raises(TypeError) as caught:
                build()
            assert str(caught.value) == (
                f"{owner}: accepts only synchronous rules (a SyncRule with an evaluate_sync method); "
                "'async' has no evaluate_sync"
            )

    def test_both_evaluators_refuse_it_before_any_rule_runs(self) -> None:
        log: list[str] = []
        rules = [_counting("a", True, log), self._async_rule()]
        cases = [
            (lambda: ShortCircuitEvaluator[Any](False).evaluate_sync("x", rules, 0), "ShortCircuitEvaluator.evaluate_sync"),
            (lambda: SequentialEvaluator[Any](_two_passes, vacuous_result=False).evaluate_sync("x", rules, 0), "SequentialEvaluator.evaluate_sync"),
        ]
        for call, owner in cases:
            with pytest.raises(TypeError) as caught:
                call()
            assert str(caught.value) == (
                f"{owner}: accepts only synchronous rules (a SyncRule with an evaluate_sync method); "
                "'async' has no evaluate_sync"
            )
        assert log == []

    def test_the_engine_refuses_it_before_any_run_mode_can_reach_it(self) -> None:
        log: list[str] = []

        with pytest.raises(TypeError, match="^SyncRulesEngine: accepts only synchronous rules"):
            SyncRulesEngine([_counting("a", True, log, "g"), self._async_rule()])
        assert log == []

    def test_a_valid_synchronous_tree_passes_every_guarded_entry(self) -> None:
        log: list[str] = []
        leaf = _counting("a", True, log, "g")

        assert SyncAndRule("all", [leaf]).evaluate_sync(0).passed is True
        assert SyncOrRule("any", [leaf]).evaluate_sync(0).passed is True
        assert SyncNotRule("not", leaf).evaluate_sync(0).passed is False
        assert ShortCircuitEvaluator[Any](False).evaluate_sync("x", [leaf], 0).passed is True
        assert SequentialEvaluator[Any](_two_passes, vacuous_result=True).evaluate_sync("x", [leaf], 0).passed is True
        engine = SyncRulesEngine([leaf])
        assert engine.run_all_sync(0).passed is True
        assert engine.run_named_sync("a", 0).passed is True
        assert engine.try_run_named_sync("a", 0) is not None
        assert engine.run_group_sync("g", 0).passed is True
        assert engine.try_run_group_sync("g", 0) is not None
        assert log == ["a"] * 10

    def test_an_attribute_that_is_not_callable_is_refused_too(self) -> None:
        class NotCallable:
            name = "odd"
            group = None
            evaluate_sync = "not a method"

        with pytest.raises(TypeError, match="'odd' has no evaluate_sync"):
            SyncAndRule("all", [NotCallable()])  # type: ignore[list-item]

    def test_a_plain_object_with_evaluate_sync_is_accepted(self) -> None:
        assert SyncAndRule("all", [_SyncAtLeastTwo([_counting("a", True, []), _counting("b", True, [])])]).evaluate_sync(0).passed


class TestAsyncFormReadsTheContext:
    @pytest.mark.parametrize("age", [10, 30])
    async def test_every_composites_async_form_evaluates_the_given_context(self, age: int) -> None:
        def adult(context: int) -> PredicateOutcome:
            return PredicateOutcome(context >= 18)

        leaf = SyncFunctionRule("adult", adult)
        for rule in (SyncAndRule("and", [leaf]), SyncOrRule("or", [leaf]), SyncNotRule("not", leaf), leaf):
            assert _shape(await rule.evaluate(age)) == _shape(rule.evaluate_sync(age))
        assert (await SyncOrRule("or", [leaf]).evaluate(age)).passed is (age >= 18)
        assert (await SyncNotRule("not", leaf).evaluate(age)).passed is (age < 18)


class TestInsideAnAsyncTree:
    async def test_an_and_rule_evaluates_it_and_short_circuits_past_it(self) -> None:
        log: list[str] = []

        async def async_fail(_: Any) -> PredicateOutcome:
            log.append("async-fail")
            return PredicateOutcome(False)

        tree = AndRule(
            "mixed",
            [_counting("sync-pass", True, log), FunctionRule("async-fail", async_fail), _counting("never", True, log)],
        )

        assert (await tree.evaluate(0)).passed is False
        assert log == ["sync-pass", "async-fail"]

    async def test_a_sync_composite_nests_in_async_ones_and_the_engine(self) -> None:
        log: list[str] = []
        inner = SyncOrRule("inner", [_counting("a", False, log), _counting("b", True, log)], "g")
        outer = AndRule[Any]("outer", [inner, NotRule("not", _counting("c", False, log))])

        result = await outer.evaluate(0)

        assert result.passed is True
        assert log == ["a", "b", "c"]
        assert _shape(result.sub_results[0]) == _shape(inner.evaluate_sync(0))
        assert (await RulesEngine[Any]([inner]).run_group("g", 0)).passed is True

    async def test_a_raise_inside_it_propagates_through_the_async_composite(self) -> None:
        with pytest.raises(ValueError):
            await OrRule[Any]("mixed", [_throwing("broken", ValueError("boom"), [])]).evaluate(0)


class TestSyncRulesEngine:
    @staticmethod
    def _engine(log: list[str]) -> SyncRulesEngine[Any]:
        return SyncRulesEngine(
            [
                _counting("a", True, log, "core"),
                _counting("b", False, log, "core"),
                _counting("c", True, log, "elective"),
                _counting("d", True, log),
            ]
        )

    def test_run_all_sync_never_short_circuits(self) -> None:
        log: list[str] = []
        run = self._engine(log).run_all_sync(0)

        assert run.passed is False
        assert log == ["a", "b", "c", "d"]
        assert [r.rule_name for r in run.results] == ["a", "b", "c", "d"]

    def test_run_all_sync_over_no_rules_passes_vacuously(self) -> None:
        run = SyncRulesEngine[Any]([]).run_all_sync(0)

        assert run.passed is True
        assert list(run.results) == []

    def test_try_run_named_sync_present_but_failing_and_absent(self) -> None:
        log: list[str] = []
        engine = self._engine(log)

        result = engine.try_run_named_sync("b", 0)

        assert result is not None and result.passed is False
        assert engine.try_run_named_sync("missing", 0) is None
        assert log == ["b"]

    def test_run_named_sync_raises_for_an_unknown_name(self) -> None:
        engine = self._engine([])

        assert engine.run_named_sync("a", 0).passed is True
        with pytest.raises(KeyError, match="No rule named 'missing' in this engine"):
            engine.run_named_sync("missing", 0)

    def test_try_run_group_sync_and_absence(self) -> None:
        log: list[str] = []
        engine = self._engine(log)

        result = engine.try_run_group_sync("core", 0)

        assert result is not None and result.passed is False
        assert log == ["a", "b"]
        assert engine.try_run_group_sync("missing", 0) is None
        assert engine.try_run_group_sync("", 0) is None

    def test_run_group_sync_raises_for_an_unknown_group(self) -> None:
        engine = self._engine([])

        assert engine.run_group_sync("elective", 0).passed is True
        with pytest.raises(KeyError, match="No rules in group 'missing' in this engine"):
            engine.run_group_sync("missing", 0)

    def test_an_empty_composite_in_a_group_still_passes(self) -> None:
        engine = SyncRulesEngine[Any]([SyncAndRule("empty", [], "g")])

        assert engine.run_group_sync("g", 0).passed is True

    def test_a_raise_propagates_from_every_run_mode(self) -> None:
        engine = SyncRulesEngine([SyncAndRule("all", [_throwing("broken", ValueError("boom"), [])], "g")])

        for run in (lambda: engine.run_all_sync(0), lambda: engine.run_named_sync("all", 0), lambda: engine.run_group_sync("g", 0)):
            with pytest.raises(ValueError):
                run()

    def test_names_and_groups_are_snapshots(self) -> None:
        rules: list[SyncRule[Any]] = [_counting("a", True, [], "g")]
        engine = SyncRulesEngine(rules)

        rules.append(_counting("b", False, [], "h"))

        assert engine.rule_names == ("a",)
        assert engine.group_names == ("g",)
        assert engine.run_all_sync(0).passed is True

    def test_duplicate_names_last_one_wins(self) -> None:
        engine = SyncRulesEngine([_counting("a", True, []), _counting("a", False, [])])

        assert engine.run_named_sync("a", 0).passed is False

    def test_repr(self) -> None:
        assert repr(self._engine([])) == "SyncRulesEngine — 4 rule(s), 2 group(s)"


_LEAVES = 7


def _bit(index: int, log: list[str]) -> Any:
    def predicate(mask: int) -> PredicateOutcome:
        log.append(f"leaf{index}")
        return PredicateOutcome(passed=bool(mask & (1 << index)), detail=f"bit {index}", data=index)

    return predicate


def _at_least_two(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
    passed = sum(r.passed for r in so_far)
    if passed >= 2:
        return True
    return False if passed + (total - len(so_far)) < 2 else None


_SEQUENTIAL: SequentialEvaluator[int] = SequentialEvaluator(_at_least_two, vacuous_result=False)


class _SyncAtLeastTwo:
    """A consumer's own synchronous composite over ``evaluate_sync``."""

    def __init__(self, rules: Sequence[SyncRule[int]]) -> None:
        self.name = "two"
        self.group: str | None = None
        self._rules = rules

    def evaluate_sync(self, context: int) -> RuleResult:
        return _SEQUENTIAL.evaluate_sync(self.name, self._rules, context)

    async def evaluate(self, context: int) -> RuleResult:
        return self.evaluate_sync(context)


class _AsyncAtLeastTwo:
    """The same composite over the asynchronous ``evaluate``."""

    def __init__(self, rules: Sequence[Rule[int]]) -> None:
        self.name = "two"
        self.group: str | None = None
        self._rules = rules

    async def evaluate(self, context: int) -> RuleResult:
        return await _SEQUENTIAL.evaluate(self.name, self._rules, context)


def _sync_tree(log: list[str]) -> SyncRule[int]:
    def leaf(i: int) -> SyncRule[int]:
        return SyncFunctionRule(f"leaf{i}", _bit(i, log))

    return SyncAndRule(
        "all",
        [
            SyncOrRule("any", [leaf(0), leaf(1)]),
            SyncNotRule("not", leaf(2)),
            _SyncAtLeastTwo([leaf(3), leaf(4), leaf(5)]),
            SyncOrRule[int]("empty-or", []),
            leaf(6),
        ],
    )


def _async_tree(log: list[str]) -> Rule[int]:
    def leaf(i: int) -> Rule[int]:
        predicate = _bit(i, log)

        async def wrapped(mask: int) -> PredicateOutcome:
            return predicate(mask)

        return FunctionRule(f"leaf{i}", wrapped)

    return AndRule(
        "all",
        [
            OrRule("any", [leaf(0), leaf(1)]),
            NotRule("not", leaf(2)),
            _AsyncAtLeastTwo([leaf(3), leaf(4), leaf(5)]),
            OrRule[int]("empty-or", []),
            leaf(6),
        ],
    )


class TestDifferential:
    @pytest.mark.parametrize("mask", range(1 << _LEAVES))
    async def test_every_form_returns_the_same_result_in_the_same_order(self, mask: int) -> None:
        sync_log: list[str] = []
        sync_async_log: list[str] = []
        async_log: list[str] = []

        sync = _sync_tree(sync_log).evaluate_sync(mask)
        sync_async = await _sync_tree(sync_async_log).evaluate(mask)
        async_result = await _async_tree(async_log).evaluate(mask)

        assert _shape(sync) == _shape(async_result)
        assert _shape(sync_async) == _shape(async_result)
        assert sync_log == async_log
        assert sync_async_log == async_log

    @pytest.mark.parametrize("mask", range(8))
    async def test_the_engines_return_the_same_run_results(self, mask: int) -> None:
        def run_shape(run: RunResult) -> str:
            return f"{run.passed}|" + "|".join(_shape(r) for r in run.results)

        def asynchronous(index: int) -> Any:
            predicate = _bit(index, [])

            async def wrapped(m: int) -> PredicateOutcome:
                return predicate(m)

            return wrapped

        sync_engine = SyncRulesEngine[int](
            [
                SyncFunctionRule("a", _bit(0, []), "g"),
                SyncNotRule("b", SyncFunctionRule("b-inner", _bit(1, [])), "g"),
                SyncFunctionRule("c", _bit(2, [])),
            ]
        )
        async_engine = RulesEngine[int](
            [
                FunctionRule("a", asynchronous(0), "g"),
                NotRule("b", FunctionRule("b-inner", asynchronous(1)), "g"),
                FunctionRule("c", asynchronous(2)),
            ]
        )

        assert run_shape(sync_engine.run_all_sync(mask)) == run_shape(await async_engine.run_all(mask))
        assert run_shape(sync_engine.run_group_sync("g", mask)) == run_shape(await async_engine.run_group("g", mask))
        assert _shape(sync_engine.run_named_sync("b", mask)) == _shape(await async_engine.run_named("b", mask))
