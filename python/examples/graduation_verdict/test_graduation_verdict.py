"""Tests for the graduation-verdict example.

Also functions as an integration/e2e regression net for `verdict`
itself, exercising `FunctionRule`, `AndRule`, `OrRule`, a custom `Rule`
shape, and all three `RulesEngine` run modes together. See
docs/testing/README.md.
"""

from __future__ import annotations

import json
from pathlib import Path

import pytest
from verdict import AndRule, FunctionRule, OrRule, PredicateOutcome

from graduation_verdict import (
    AtLeastNRule,
    SubjectPolicy,
    build_graduation_check,
    build_graduation_check_sync,
    rule_for_subject_sync,
    load_curriculum,
    load_students,
    rule_for_subject,
)

_HERE = Path(__file__).parent
# Fixture data lives at the repo root; see
# fixtures/graduation_verdict/README.md for the contract.
_FIXTURES = _HERE.parents[2] / "fixtures" / "graduation_verdict"
_POLICIES, _ELECTIVE_MINIMUM = load_curriculum(_FIXTURES / "policies.json")
_STUDENTS = load_students(_FIXTURES / "students.json")
_EDGE_CASES = json.loads((_FIXTURES / "edge_cases.json").read_text())


def _policy(subject_id: str):
    return next(p for p in _POLICIES if p.subject_id == subject_id)


class TestRuleShapeDispatch:
    """Each subject_type must produce the Rule shape the sample spec claims.

    See fixtures/graduation_verdict/README.md.
    """

    def test_academic_subject_is_a_plain_function_rule(self) -> None:
        rule = rule_for_subject(_policy("MATH101"))
        assert isinstance(rule, FunctionRule)

    def test_vocational_subject_is_an_and_rule_of_two(self) -> None:
        rule = rule_for_subject(_policy("WORKSHOP201"))
        assert isinstance(rule, AndRule)

    def test_language_subject_with_exemption_is_an_or_rule(self) -> None:
        rule = rule_for_subject(_policy("FRENCH101"))
        assert isinstance(rule, OrRule)

    def test_core_vs_elective_group_tagging(self) -> None:
        assert rule_for_subject(_policy("MATH101")).group == "core"
        assert rule_for_subject(_policy("ELECTIVE_ART")).group == "elective"

    def test_unknown_subject_type_raises(self) -> None:
        from dataclasses import replace
        bad_policy = replace(_policy("MATH101"), subject_type="portfolio")
        with pytest.raises(ValueError):
            rule_for_subject(bad_policy)


class TestVocationalAndRule:
    """The AndRule built for a vocational subject needs both scores to pass."""

    async def test_fails_if_only_written_passes(self) -> None:
        rule = rule_for_subject(_policy("WORKSHOP201"))
        context = {"scores": {"WORKSHOP201": {"written_pct": 50, "practical_pct": 45}}}
        result = await rule.evaluate(context)
        assert result.passed is False

    async def test_passes_if_both_scores_clear_their_own_bar(self) -> None:
        rule = rule_for_subject(_policy("WORKSHOP201"))
        context = {"scores": {"WORKSHOP201": {"written_pct": 50, "practical_pct": 70}}}
        result = await rule.evaluate(context)
        assert result.passed is True


class TestLanguageOrRule:
    """The OrRule built for a language subject accepts either the paper or an exemption."""

    async def test_passes_via_exemption_when_the_paper_fails(self) -> None:
        rule = rule_for_subject(_policy("FRENCH101"))
        context = {"scores": {"FRENCH101": {"written_pct": 20, "has_exemption": True}}}
        result = await rule.evaluate(context)
        assert result.passed is True

    async def test_fails_when_neither_the_paper_nor_an_exemption_applies(self) -> None:
        rule = rule_for_subject(_policy("FRENCH101"))
        context = {"scores": {"FRENCH101": {"written_pct": 20, "has_exemption": False}}}
        result = await rule.evaluate(context)
        assert result.passed is False


def _tracked(name: str, *, passed: bool, calls: list[str]) -> FunctionRule[dict]:
    """A `FunctionRule` that records its own name to `calls` when run --
    the same call-counter shape test_rule.py/test_composition.py already
    use to prove a composite's short-circuit behaviour: an entry missing
    from `calls` means that sub-rule's predicate never ran."""

    async def predicate(context: dict) -> PredicateOutcome:
        calls.append(name)
        return PredicateOutcome(passed=passed)

    return FunctionRule(name, predicate)


class TestAtLeastNRuleShortCircuits:
    """AtLeastNRule stops calling sub-rules as soon as `minimum` is
    mathematically decided either way -- it does not wait for every
    sub-rule to run once the answer can no longer change."""

    async def test_stops_once_the_minimum_is_already_met(self) -> None:
        calls: list[str] = []
        rule = AtLeastNRule(
            "elective_requirement",
            [
                _tracked("a", passed=True, calls=calls),
                _tracked("b", passed=True, calls=calls),
                _tracked("c", passed=True, calls=calls),  # never reached
            ],
            minimum=2,
        )
        result = await rule.evaluate({})
        assert result.passed is True
        assert calls == ["a", "b"], "'c' must never run -- 2 passes already met minimum=2"

    async def test_stops_once_the_minimum_can_no_longer_be_reached(self) -> None:
        calls: list[str] = []
        rule = AtLeastNRule(
            "elective_requirement",
            [
                _tracked("a", passed=False, calls=calls),
                _tracked("b", passed=False, calls=calls),
                _tracked("c", passed=True, calls=calls),  # never reached
            ],
            minimum=2,
        )
        result = await rule.evaluate({})
        assert result.passed is False
        assert calls == ["a", "b"], (
            "'c' must never run -- two failures already make minimum=2 unreachable "
            "with only one sub-rule left"
        )

    async def test_runs_every_sub_rule_when_the_minimum_is_decided_only_at_the_end(self) -> None:
        calls: list[str] = []
        rule = AtLeastNRule(
            "elective_requirement",
            [
                _tracked("a", passed=True, calls=calls),
                _tracked("b", passed=False, calls=calls),
                _tracked("c", passed=True, calls=calls),
            ],
            minimum=2,
        )
        result = await rule.evaluate({})
        assert result.passed is True
        assert calls == ["a", "b", "c"], "exactly 2 of 3 passing is only decidable at the last sub-rule"


class TestEngineRunModes:
    """run_named/run_group/run_all each serve the specific job the sample spec claims.

    See fixtures/graduation_verdict/README.md.
    """

    async def test_run_named_looks_up_one_subject(self) -> None:
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        result = await engine.run_named("WORKSHOP201", _STUDENTS["alice"])
        assert result.rule_name == "WORKSHOP201"
        assert result.passed is True

    async def test_run_group_core_reports_every_core_subject(self) -> None:
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        result = await engine.run_group("core", _STUDENTS["alice"])
        assert {r.rule_name for r in result.results} == {"MATH101", "ENG101", "WORKSHOP201", "FRENCH101"}

    async def test_run_group_elective_reports_every_elective_subject(self) -> None:
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        result = await engine.run_group("elective", _STUDENTS["alice"])
        assert {r.rule_name for r in result.results} == {"ELECTIVE_ART", "ELECTIVE_MUSIC", "ELECTIVE_CS"}

    async def test_run_all_reports_every_subject(self) -> None:
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        result = await engine.run_all(_STUDENTS["alice"])
        assert len(result.results) == len(_POLICIES)

    async def test_run_group_never_short_circuits_unlike_the_graduates_composite(self) -> None:
        # bob fails ENG101 (core) — run_group must still report every other core subject.
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        result = await engine.run_group("core", _STUDENTS["bob"])
        assert len(result.results) == 4
        assert result.passed is False


def _failing_chain(result) -> list[str]:
    """Walk the first failing branch down, collecting rule names.

    A nested failure is reachable by following `sub_results` downward;
    `RuleResult.data` plays no role here — composites never write to it.
    """
    chain: list[str] = []
    node = result
    while node.sub_results:
        nxt = next((sub for sub in node.sub_results if not sub.passed), None)
        if nxt is None:
            break
        chain.append(nxt.rule_name)
        node = nxt
    return chain


class TestSharedFixtureContract:
    """Every expectation in the shared fixture, asserted.

    Each port of this example reproduces these exact numbers. See
    fixtures/graduation_verdict/README.md for what each field checks.
    """

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_verdict_matches(self, student_id: str) -> None:
        _, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]
        result = await graduates.evaluate(context)
        assert result.passed == expected["passed"], (
            f"{student_id} ({context.get('note', '')}): "
            f"expected passed={expected['passed']}, got {result.passed} ({result.detail})"
        )

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_short_circuit_count_matches(self, student_id: str) -> None:
        """bob and gita both fail; bob stops after one rule, gita runs all
        four."""
        _, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]
        result = await graduates.evaluate(context)
        assert len(result.sub_results) == expected["rules_evaluated"], (
            f"{student_id}: expected {expected['rules_evaluated']} sub-rules to run, "
            f"got {len(result.sub_results)} — short-circuiting is broken or over-eager"
        )

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_failing_chain_matches(self, student_id: str) -> None:
        """Proves nesting survives: deepak's failure is three levels deep."""
        _, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]
        result = await graduates.evaluate(context)
        chain = _failing_chain(result)
        assert chain == expected["failing_chain"], (
            f"{student_id}: expected failing chain {expected['failing_chain']}, got {chain}"
        )
        assert (chain[0] if chain else None) == expected["failing_rule"]

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_leaves_match(self, student_id: str) -> None:
        """Every actual leaf-level rule evaluated, in evaluation order."""
        _, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]
        result = await graduates.evaluate(context)
        leaves = [leaf.rule_name for leaf in result.leaves]
        assert leaves == expected["leaves"], (
            f"{student_id}: expected leaves {expected['leaves']}, got {leaves}"
        )

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_failing_leaves_match(self, student_id: str) -> None:
        """A passing result has none; a failing one is never empty."""
        _, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]
        result = await graduates.evaluate(context)
        failing_leaves = [leaf.rule_name for leaf in result.failing_leaves]
        assert failing_leaves == expected["failing_leaves"], (
            f"{student_id}: expected failing leaves {expected['failing_leaves']}, got {failing_leaves}"
        )

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_decided_by_matches(self, student_id: str) -> None:
        """One-level explanation for the top-level composite's own verdict --
        exactly the decisive member regardless of position (gita fails on
        the *last* of four), or every member on a full pass."""
        _, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]
        result = await graduates.evaluate(context)
        decided_by = [r.rule_name for r in result.decided_by]
        assert decided_by == expected["decided_by"], (
            f"{student_id}: expected decided_by {expected['decided_by']}, got {decided_by}"
        )

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_run_all_never_short_circuits(self, student_id: str) -> None:
        """run_all reports every registered rule for every student, always."""
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        expected = context["expected"]["run_all"]
        result = await engine.run_all(context)
        assert len(result.results) == expected["evaluated"]
        assert result.passed == expected["passed"]
        # The run's own view, not the composite's. elena is why this is
        # asserted separately: she passes every registered subject, so the
        # run has no failing leaves -- even though FRENCH101's written paper
        # failed before her exemption carried it. A filter over `leaves`
        # would surface that paper and report a failure on a passing run.
        assert [leaf.rule_name for leaf in result.failing_leaves] == expected["failing_leaves"]

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_group_results_match(self, student_id: str) -> None:
        """harish graduates while his elective group 'fails', because the
        group verdict is all-must-pass and the composite's requirement is
        at-least-two-of-three."""
        engine, _ = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        context = _STUDENTS[student_id]
        for group, expected in context["expected"]["groups"].items():
            result = await engine.run_group(group, context)
            assert len(result.results) == expected["evaluated"], f"{student_id}/{group}"
            assert result.passed == expected["passed"], f"{student_id}/{group}"


class TestVacuousTruthEdgeCases:
    """The degenerate curricula, from the shared fixture's edge_cases.json.

    `AndRule([])` passes while an at-least-N rule over an empty set fails
    for N > 0. Nothing in the main student set exercises an empty rule
    list.
    """

    @pytest.mark.parametrize("case_name", list(_EDGE_CASES.keys()))
    async def test_edge_case_matches_fixture(self, case_name: str) -> None:
        case = _EDGE_CASES[case_name]
        policies = [SubjectPolicy(**s) for s in case["curriculum"]["subjects"]]
        minimum = case["curriculum"]["elective_minimum"]
        expected = case["expected"]
        student = case["student"]

        engine, graduates = build_graduation_check(policies, minimum)
        result = await graduates.evaluate(student)

        assert result.passed == expected["passed"], f"{case_name}: {case['note']}"
        assert len(result.sub_results) == expected["rules_evaluated"], case_name
        chain = _failing_chain(result)
        assert chain == expected["failing_chain"], case_name

        run_all = await engine.run_all(student)
        assert len(run_all.results) == expected["run_all"]["evaluated"], case_name
        assert run_all.passed == expected["run_all"]["passed"], case_name
        assert [leaf.rule_name for leaf in run_all.failing_leaves] == expected["run_all"][
            "failing_leaves"
        ], case_name

        # The strict form raises; the try_ form returns None.
        lookups = expected["lookups"]

        group = lookups["unknown_group"]["name"]
        if lookups["unknown_group"]["run_group_raises"]:
            with pytest.raises(KeyError):
                await engine.run_group(group, student)
        if lookups["unknown_group"]["try_run_group_returns_null"]:
            assert await engine.try_run_group(group, student) is None, case_name

        rule = lookups["unknown_rule"]["name"]
        if lookups["unknown_rule"]["run_named_raises"]:
            with pytest.raises(KeyError):
                await engine.run_named(rule, student)
        if lookups["unknown_rule"]["try_run_named_returns_null"]:
            assert await engine.try_run_named(rule, student) is None, case_name


class TestSynchronousBuildMatchesTheFixture:
    """The shared fixture a second time, through the synchronous build: every
    verdict the fixture states holds, and every result -- the composite, every
    run mode, every lookup -- equals the asynchronous build's, field by field.
    The asynchronous build is pinned to every fixture field above, so equality
    pins the synchronous one to the same values."""

    @staticmethod
    async def _assert_same(policies: list[SubjectPolicy], minimum: int, student: dict, label: str) -> None:
        engine, graduates = build_graduation_check(policies, minimum)
        sync_engine, sync_graduates = build_graduation_check_sync(policies, minimum)

        assert sync_graduates.evaluate_sync(student) == await graduates.evaluate(student), label
        assert sync_graduates.evaluate_sync(student) == await sync_graduates.evaluate(student), label
        assert sync_engine.run_all_sync(student) == await engine.run_all(student), label
        assert sync_engine.rule_names == engine.rule_names, label
        assert sync_engine.group_names == engine.group_names, label
        for group in engine.group_names:
            assert sync_engine.run_group_sync(group, student) == await engine.run_group(group, student), label
        for name in engine.rule_names:
            assert sync_engine.run_named_sync(name, student) == await engine.run_named(name, student), label
        assert sync_engine.try_run_group_sync("no_such_group", student) is None
        assert sync_engine.try_run_named_sync("NO_SUCH_RULE", student) is None
        with pytest.raises(KeyError):
            sync_engine.run_group_sync("no_such_group", student)
        with pytest.raises(KeyError):
            sync_engine.run_named_sync("NO_SUCH_RULE", student)

    @pytest.mark.parametrize("student_id", list(_STUDENTS.keys()))
    async def test_every_student(self, student_id: str) -> None:
        context = _STUDENTS[student_id]
        _, graduates = build_graduation_check_sync(_POLICIES, _ELECTIVE_MINIMUM)

        result = graduates.evaluate_sync(context)

        assert result.passed == context["expected"]["passed"], student_id
        assert len(result.sub_results) == context["expected"]["rules_evaluated"], student_id
        assert [leaf.rule_name for leaf in result.leaves] == context["expected"]["leaves"], student_id
        await self._assert_same(_POLICIES, _ELECTIVE_MINIMUM, context, student_id)

    @pytest.mark.parametrize("case_name", list(_EDGE_CASES.keys()))
    async def test_every_edge_case(self, case_name: str) -> None:
        case = _EDGE_CASES[case_name]
        policies = [SubjectPolicy(**s) for s in case["curriculum"]["subjects"]]
        minimum = case["curriculum"]["elective_minimum"]
        _, graduates = build_graduation_check_sync(policies, minimum)

        assert graduates.evaluate_sync(case["student"]).passed == case["expected"]["passed"], case_name
        await self._assert_same(policies, minimum, case["student"], case_name)

    def test_an_unknown_subject_type_raises(self) -> None:
        from dataclasses import replace

        with pytest.raises(ValueError):
            rule_for_subject_sync(replace(_policy("MATH101"), subject_type="portfolio"))


class TestBuildOnceApplyManyTimes:
    """The 'scale' claim: one built engine/composite pair, reused across every
    student, never rebuilt per lookup."""

    async def test_same_built_objects_serve_every_student(self) -> None:
        engine, graduates = build_graduation_check(_POLICIES, _ELECTIVE_MINIMUM)
        results = {
            student_id: (await graduates.evaluate(context)).passed
            for student_id, context in _STUDENTS.items()
        }
        assert results == {sid: ctx["expected"]["passed"] for sid, ctx in _STUDENTS.items()}
