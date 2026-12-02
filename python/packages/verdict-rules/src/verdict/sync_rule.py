"""Synchronous rules — rules that evaluate without waiting.

A :class:`SyncRule` is a :class:`~verdict.rule.Rule` that also has
``evaluate_sync(context)``, returning a :class:`~verdict.result.RuleResult`
directly, with no event loop. :class:`SyncFunctionRule` wraps a plain
(non-``async``) predicate; :class:`SyncAndRule`/:class:`SyncOrRule`/
:class:`SyncNotRule` compose synchronous rules only, through the evaluators'
:meth:`~verdict.rule.ShortCircuitEvaluator.evaluate_sync`;
:class:`SyncRulesEngine` runs a set of them. Each has the same result, order,
short-circuit and vacuous result as its asynchronous sibling.

Every synchronous rule is also a rule, so it sits inside any asynchronous
composite or engine unchanged. The reverse is a type error: the synchronous
composites, evaluator members and engine accept only ``SyncRule``, which a
type checker such as pyright enforces. Without a checker they raise
``TypeError`` at construction or at the call, before any rule runs.
"""

from __future__ import annotations

import inspect
from typing import Callable, Generic, Protocol, Sequence, TypeAlias, runtime_checkable

from verdict.engine import _RuleIndex
from verdict.result import RuleResult, RunResult
from verdict.rule import PredicateOutcome, Rule, ShortCircuitEvaluator, TContext, _leaf_result, _require_sync_rules

SyncRulePredicate: TypeAlias = Callable[[TContext], PredicateOutcome]
"""A plain predicate a :class:`SyncFunctionRule` wraps: inspects ``context``
and reports a :class:`~verdict.rule.PredicateOutcome` at once. A coroutine
function does not match this type."""


@runtime_checkable
class SyncRule(Rule[TContext], Protocol[TContext]):
    """Structural interface every synchronous rule satisfies: a
    :class:`~verdict.rule.Rule` that also evaluates without waiting.

    The two forms agree: ``evaluate_sync`` and ``evaluate`` return equal
    results for the same context, and awaiting ``evaluate`` raises whatever
    ``evaluate_sync`` would raise — calling ``evaluate`` only creates the
    coroutine.
    """

    def evaluate_sync(self, context: TContext) -> RuleResult:
        """Evaluate this rule against ``context``, returning at once.

        Args:
            context: Data the rule's condition reads from.

        Returns:
            The outcome of evaluating this rule. An exception propagates
            from this call.
        """
        ...


class SyncFunctionRule(Generic[TContext]):
    """Wraps a plain synchronous predicate as a :class:`SyncRule`.

    The synchronous sibling of :class:`~verdict.rule.FunctionRule`.
    ``TContext`` is inferred from the wrapped predicate's own type
    annotation.

    Attributes:
        name: See :class:`~verdict.rule.Rule`.
        group: See :class:`~verdict.rule.Rule`.
    """

    def __init__(
        self,
        name: str,
        predicate: SyncRulePredicate[TContext],
        group: str | None = None,
    ) -> None:
        """Initialise with a name and the predicate to run.

        Args:
            name: Unique identifier for this rule.
            predicate: Plain callable that inspects ``context`` and reports
                a :class:`~verdict.rule.PredicateOutcome` at once.
            group: Optional group label, see :class:`~verdict.rule.Rule`.
        """
        self.name = name
        self.group = group
        self._predicate = predicate

    def evaluate_sync(self, context: TContext) -> RuleResult:
        """Run the wrapped predicate and build this rule's own result.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            A :class:`~verdict.result.RuleResult` carrying this rule's own
            ``name`` and whatever the predicate reported.

        Raises:
            TypeError: ``predicate`` returned something other than a
                :class:`~verdict.rule.PredicateOutcome`, with the same
                message :class:`~verdict.rule.FunctionRule` uses. A
                coroutine (an ``async`` predicate passed by mistake) is
                closed first, so it is never left un-awaited.
        """
        outcome: object = self._predicate(context)
        if inspect.iscoroutine(outcome):
            outcome.close()
        return _leaf_result(self.name, outcome)

    async def evaluate(self, context: TContext) -> RuleResult:
        """:meth:`evaluate_sync` as a coroutine.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The result :meth:`evaluate_sync` returns.
        """
        return self.evaluate_sync(context)

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'SyncFunctionRule "{self.name}"{suffix}'


class SyncAndRule(Generic[TContext]):
    """Composite rule that passes only if every sub-rule passes, evaluated
    synchronously.

    The synchronous sibling of :class:`~verdict.rule.AndRule`: the same
    result, order, short-circuit and vacuous result. Takes only
    :class:`SyncRule` sub-rules, as a covariant ``Sequence``.

    Attributes:
        name: See :class:`~verdict.rule.Rule`.
        group: See :class:`~verdict.rule.Rule`.
    """

    VACUOUS_RESULT = True
    """Pinned fact: an empty ``SyncAndRule`` always passes, as an empty
    :class:`~verdict.rule.AndRule` does."""

    _evaluator: ShortCircuitEvaluator[TContext] = ShortCircuitEvaluator(stop_on=False)

    def __init__(self, name: str, rules: Sequence[SyncRule[TContext]], group: str | None = None) -> None:
        """Initialise with the ordered synchronous sub-rules to combine.

        Args:
            name: Unique identifier for this composite rule.
            rules: Sub-rules evaluated in order until one fails (or all
                pass). An empty sequence vacuously passes.
            group: Optional group label, see :class:`~verdict.rule.Rule`.

        Raises:
            TypeError: A rule in ``rules`` has no ``evaluate_sync``.
        """
        _require_sync_rules(rules, f"SyncAndRule {name!r}")
        self.name = name
        self.group = group
        self._rules: tuple[SyncRule[TContext], ...] = tuple(rules)

    @property
    def sub_rules(self) -> Sequence[SyncRule[TContext]]:
        """The sub-rules this composite evaluates, in order — a copy taken
        at construction."""
        return self._rules

    def evaluate_sync(self, context: TContext) -> RuleResult:
        """Evaluate sub-rules in order, stopping at the first failure.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The same result :class:`~verdict.rule.AndRule` returns over the
            same sub-rules.
        """
        return self._evaluator.evaluate_sync(self.name, self._rules, context)

    async def evaluate(self, context: TContext) -> RuleResult:
        """:meth:`evaluate_sync` as a coroutine: the whole subtree evaluates
        synchronously when it is awaited.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The result :meth:`evaluate_sync` returns.
        """
        return self.evaluate_sync(context)

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'SyncAndRule "{self.name}"{suffix} — {len(self._rules)} sub-rule(s)'


class SyncOrRule(Generic[TContext]):
    """Composite rule that passes if any sub-rule passes, evaluated
    synchronously.

    The synchronous sibling of :class:`~verdict.rule.OrRule`: the same
    result, order, short-circuit and vacuous result.

    Attributes:
        name: See :class:`~verdict.rule.Rule`.
        group: See :class:`~verdict.rule.Rule`.
    """

    VACUOUS_RESULT = False
    """Pinned fact: an empty ``SyncOrRule`` always fails, as an empty
    :class:`~verdict.rule.OrRule` does."""

    _evaluator: ShortCircuitEvaluator[TContext] = ShortCircuitEvaluator(stop_on=True)

    def __init__(self, name: str, rules: Sequence[SyncRule[TContext]], group: str | None = None) -> None:
        """Initialise with the ordered synchronous sub-rules to combine.

        Args:
            name: Unique identifier for this composite rule.
            rules: Sub-rules evaluated in order until one passes (or all
                fail). An empty sequence vacuously fails.
            group: Optional group label, see :class:`~verdict.rule.Rule`.

        Raises:
            TypeError: A rule in ``rules`` has no ``evaluate_sync``.
        """
        _require_sync_rules(rules, f"SyncOrRule {name!r}")
        self.name = name
        self.group = group
        self._rules: tuple[SyncRule[TContext], ...] = tuple(rules)

    @property
    def sub_rules(self) -> Sequence[SyncRule[TContext]]:
        """The sub-rules this composite evaluates, in order — a copy taken
        at construction."""
        return self._rules

    def evaluate_sync(self, context: TContext) -> RuleResult:
        """Evaluate sub-rules in order, stopping at the first pass.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The same result :class:`~verdict.rule.OrRule` returns over the
            same sub-rules.
        """
        return self._evaluator.evaluate_sync(self.name, self._rules, context)

    async def evaluate(self, context: TContext) -> RuleResult:
        """:meth:`evaluate_sync` as a coroutine.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The result :meth:`evaluate_sync` returns.
        """
        return self.evaluate_sync(context)

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'SyncOrRule "{self.name}"{suffix} — {len(self._rules)} sub-rule(s)'


class SyncNotRule(Generic[TContext]):
    """Composite rule that passes exactly when its one wrapped synchronous
    rule fails, evaluated synchronously.

    The synchronous sibling of :class:`~verdict.rule.NotRule`, with the same
    result.

    Attributes:
        name: See :class:`~verdict.rule.Rule`.
        group: See :class:`~verdict.rule.Rule`.
    """

    def __init__(self, name: str, rule: SyncRule[TContext], group: str | None = None) -> None:
        """Initialise with the single synchronous rule to negate.

        Args:
            name: Unique identifier for this composite rule.
            rule: The rule whose outcome is inverted.
            group: Optional group label, see :class:`~verdict.rule.Rule`.

        Raises:
            TypeError: ``rule`` has no ``evaluate_sync``.
        """
        _require_sync_rules((rule,), f"SyncNotRule {name!r}")
        self.name = name
        self.group = group
        self._rule = rule
        self._sub_rules: tuple[SyncRule[TContext], ...] = (rule,)

    @property
    def sub_rules(self) -> Sequence[SyncRule[TContext]]:
        """The one negated rule, as a sequence."""
        return self._sub_rules

    def evaluate_sync(self, context: TContext) -> RuleResult:
        """Evaluate the wrapped rule and invert its verdict.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The same result :class:`~verdict.rule.NotRule` returns:
            ``sub_results`` is ``(inner,)`` and ``decided_by`` is the inner
            result, in both directions.
        """
        inner = self._rule.evaluate_sync(context)
        return RuleResult(
            rule_name=self.name,
            passed=not inner.passed,
            sub_results=(inner,),
            decided_by_indices=(0,),
        )

    async def evaluate(self, context: TContext) -> RuleResult:
        """:meth:`evaluate_sync` as a coroutine.

        Args:
            context: See :meth:`SyncRule.evaluate_sync`.

        Returns:
            The result :meth:`evaluate_sync` returns.
        """
        return self.evaluate_sync(context)

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'SyncNotRule "{self.name}"{suffix}'


class SyncRulesEngine(Generic[TContext]):
    """Holds a set of synchronous rules and runs them against a context at
    once.

    The synchronous sibling of :class:`~verdict.engine.RulesEngine`: the same
    three run modes, lookups and results, over :class:`SyncRule` only. The
    run modes never short-circuit, and a rule's exception propagates from
    the call. The same rules also fit a
    :class:`~verdict.engine.RulesEngine`, for an asynchronous run.
    """

    def __init__(self, rules: Sequence[SyncRule[TContext]]) -> None:
        """Initialise with the full synchronous rule set this engine serves.

        Args:
            rules: Every rule this engine can run. A duplicate name shadows
                the earlier one in :meth:`run_named_sync`'s lookup.

        Raises:
            TypeError: A rule in ``rules`` has no ``evaluate_sync``.
        """
        _require_sync_rules(rules, "SyncRulesEngine")
        self._index: _RuleIndex[SyncRule[TContext]] = _RuleIndex(rules)

    def run_all_sync(self, context: TContext) -> RunResult:
        """Evaluate every rule in this engine against ``context``.

        Args:
            context: Passed through unchanged to every rule.

        Returns:
            A :class:`~verdict.result.RunResult` with one entry per rule, in
            registration order.
        """
        return _run(self._index.rules, context)

    def try_run_named_sync(self, name: str, context: TContext) -> RuleResult | None:
        """Evaluate one rule by name, or return ``None`` if no such rule exists.

        Args:
            name: The rule's own ``name`` attribute.
            context: Passed through unchanged to the rule.

        Returns:
            That rule's own result, or ``None`` if no rule carries this name.
        """
        rule = self._index.named(name)
        return None if rule is None else rule.evaluate_sync(context)

    def run_named_sync(self, name: str, context: TContext) -> RuleResult:
        """Evaluate exactly one rule, looked up by name.

        Args:
            name: The rule's own ``name`` attribute.
            context: Passed through unchanged to the rule.

        Returns:
            That rule's own result.

        Raises:
            KeyError: No rule with this name exists in this engine.
        """
        result = self.try_run_named_sync(name, context)
        if result is None:
            raise KeyError(f"No rule named {name!r} in this engine")
        return result

    def try_run_group_sync(self, group: str, context: TContext) -> RunResult | None:
        """Evaluate a group, or return ``None`` if no such group exists.

        Args:
            group: The group label to match.
            context: Passed through unchanged to every matching rule.

        Returns:
            A :class:`~verdict.result.RunResult` scoped to this group, or
            ``None`` if no rule carries this label.
        """
        rules = self._index.group(group)
        return None if rules is None else _run(rules, context)

    def run_group_sync(self, group: str, context: TContext) -> RunResult:
        """Evaluate every rule sharing a given group label.

        Args:
            group: The group label to match.
            context: Passed through unchanged to every matching rule.

        Returns:
            A :class:`~verdict.result.RunResult` scoped to this group.

        Raises:
            KeyError: No rule in this engine carries this group label.
        """
        result = self.try_run_group_sync(group, context)
        if result is None:
            raise KeyError(f"No rules in group {group!r} in this engine")
        return result

    @property
    def rule_names(self) -> tuple[str, ...]:
        """Every rule name registered on this engine, in registration order."""
        return self._index.rule_names

    @property
    def group_names(self) -> tuple[str, ...]:
        """Every group label carried by at least one rule on this engine."""
        return self._index.group_names

    def __repr__(self) -> str:
        return f"SyncRulesEngine — {len(self._index.rules)} rule(s), {len(self._index.group_names)} group(s)"


def _run(rules: Sequence[SyncRule[TContext]], context: TContext) -> RunResult:
    """Evaluate every rule in ``rules``, in order, never stopping early."""
    results = [rule.evaluate_sync(context) for rule in rules]
    return RunResult(passed=all(r.passed for r in results), results=results)
