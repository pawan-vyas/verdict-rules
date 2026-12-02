"""Rule definitions — the unit of evaluation this package is built around.

A :class:`Rule` has a ``name``, an optional ``group``, and an
``evaluate(context)`` coroutine returning a :class:`~verdict.result.RuleResult`.
:class:`FunctionRule` wraps a plain predicate (returning a
:class:`PredicateOutcome`, not a :class:`~verdict.result.RuleResult` directly
— see its own docstring for why). :class:`AndRule`/:class:`OrRule`/
:class:`NotRule` compose other rules; ``AndRule``/``OrRule`` short-circuit the
same way a boolean ``and``/``or`` expression does, by composing a shared
:class:`ShortCircuitEvaluator`, itself built on the more general
:class:`SequentialEvaluator` a custom composite can compose directly.

``Rule`` is generic over the context it reads from (``TContext``), erased at
runtime. ``Rule[dict[str, Any]]`` is the dict-context spelling; the bare
``Rule`` erases to ``Rule[Any]``.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import TYPE_CHECKING, Awaitable, Callable, Generic, Protocol, Sequence, TypeAlias, TypeVar, runtime_checkable

from verdict.result import RuleResult

if TYPE_CHECKING:
    from verdict.sync_rule import SyncRule

TContext = TypeVar("TContext")


@runtime_checkable
class Rule(Protocol[TContext]):
    """Structural interface every rule (plain or composite) satisfies.

    Attributes:
        name: Unique identifier for this rule within a
            :class:`~verdict.engine.RulesEngine` — used for
            :meth:`~verdict.engine.RulesEngine.run_named` lookups and to
            label this rule's own entry in a
            :class:`~verdict.result.RunResult`.
        group: Optional group label — rules sharing a group can be run
            together via :meth:`~verdict.engine.RulesEngine.run_group`.
            ``None`` if this rule doesn't belong to any group.
    """

    name: str
    group: str | None

    async def evaluate(self, context: TContext) -> RuleResult:
        """Evaluate this rule against ``context``.

        Args:
            context: Data the rule's condition reads from.

        Returns:
            The outcome of evaluating this rule.
        """
        ...


@runtime_checkable
class CompositeRule(Protocol[TContext]):
    """A rule built from other rules, whose parts are readable un-evaluated.

    Satisfied by :class:`AndRule`, :class:`OrRule` and :class:`NotRule` — and,
    deliberately, by a consumer's own composite. That is the point of putting
    this on a protocol rather than on the three built-in types: one walk
    reaches a combinator this package never saw, where ``isinstance`` checks
    against concrete types silently walk past it and report the rules inside
    it as absent.

    A leaf rule does not satisfy this, so "is this structure, or a terminal
    check" is answerable without naming concrete types::

        def leaf_names(rule: Rule[TContext]) -> list[str]:
            if isinstance(rule, CompositeRule):
                return [n for part in rule.sub_rules for n in leaf_names(part)]
            return [rule.name]

    This describes a rule tree, before anything is evaluated. It makes no
    claim about what ran — that is
    :attr:`~verdict.result.RuleResult.sub_results`' job, and the two differ
    precisely because a composite short-circuits.

    Attributes:
        sub_rules: The rules this composite is built from, in evaluation
            order: exactly one for a negation, and empty for a vacuous
            ``AndRule``/``OrRule``, which is a valid composite with no parts.
    """

    @property
    def sub_rules(self) -> Sequence[Rule[TContext]]:
        """See :class:`CompositeRule`."""
        ...


@dataclass(frozen=True)
class PredicateOutcome:
    """What a predicate reports back to the :class:`FunctionRule` wrapping it.

    A predicate reports an outcome and never builds a
    :class:`~verdict.result.RuleResult` itself. That separation is structural
    rather than a runtime convention: only :meth:`FunctionRule.evaluate` builds
    the final result, from the one name fixed at construction, so a predicate
    has no way to report a ``rule_name`` that disagrees with the rule it
    belongs to.

    Deliberately has **no** ``name`` field — restating a name that's already
    fixed on the wrapping ``FunctionRule`` is never legitimate, not just
    inconvenient, so the capability doesn't exist. **No ``group`` field
    either, permanently** — ``RuleResult`` doesn't carry a ``group`` today;
    if that ever changes, ``group`` stays exclusively sourced from
    ``FunctionRule.group``, the same way ``name`` already is, never from the
    predicate. This generalizes beyond the one bug it was fixed for: any
    future rule-owned field on ``RuleResult`` gets the same guarantee for
    free, because a predicate has no path to set it at all.

    Attributes:
        passed: Whether the predicate's condition was satisfied.
        detail: Optional human-readable explanation of the outcome. Empty
            string when there's nothing to say beyond the boolean.
        data: Optional payload a caller can attach; opaque to this package.
    """

    passed: bool
    detail: str = ""
    data: object | None = None


RulePredicate: TypeAlias = Callable[[TContext], Awaitable[PredicateOutcome]]
"""An async predicate a :class:`FunctionRule` wraps: inspects ``context``
and reports a :class:`PredicateOutcome`, never a
:class:`~verdict.result.RuleResult` directly."""


class FunctionRule(Generic[TContext]):
    """Wraps a plain async predicate as a :class:`Rule`.

    ``TContext`` is inferred from the wrapped predicate's own type
    annotation. An untyped predicate infers ``Any``.

    Attributes:
        name: See :class:`Rule`.
        group: See :class:`Rule`.
    """

    def __init__(
        self,
        name: str,
        predicate: RulePredicate[TContext],
        group: str | None = None,
    ) -> None:
        """Initialise with a name and the predicate to run.

        Args:
            name: Unique identifier for this rule.
            predicate: Async callable that inspects ``context`` and
                reports a :class:`PredicateOutcome` — never constructs a
                :class:`~verdict.result.RuleResult` itself.
            group: Optional group label, see :class:`Rule`.
        """
        self.name = name
        self.group = group
        self._predicate = predicate

    async def evaluate(self, context: TContext) -> RuleResult:
        """Run the wrapped predicate and build this rule's own result.

        Not a pass-through: the predicate reports only a
        :class:`PredicateOutcome`, so this is the one place that owns
        ``rule_name``, built fresh from ``self.name`` on every call.

        Args:
            context: See :meth:`Rule.evaluate`.

        Returns:
            A :class:`~verdict.result.RuleResult` carrying this rule's own
            ``name`` and whatever the predicate reported.

        Raises:
            TypeError: ``predicate`` returned something other than a
                :class:`PredicateOutcome` — including a
                :class:`~verdict.result.RuleResult` built directly, the
                pre-``PredicateOutcome`` calling convention this package
                used to have. ``RulePredicate``'s own type annotation is
                only ever checked by a type checker, never enforced at
                runtime; an externally-authored predicate (not written
                against this package's own tests) can still return the
                wrong shape, and ``RuleResult`` happens to duck-type close
                enough to silently "work" by accident if this weren't
                checked explicitly.
        """
        return _leaf_result(self.name, await self._predicate(context))

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'FunctionRule "{self.name}"{suffix}'


def _leaf_result(rule_name: str, outcome: object) -> RuleResult:
    """Build a leaf rule's result from what its predicate reported.

    The one place :class:`FunctionRule` and
    :class:`~verdict.sync_rule.SyncFunctionRule` check a predicate's return
    value and own ``rule_name``.

    Raises:
        TypeError: ``outcome`` is not a :class:`PredicateOutcome`.
    """
    if not isinstance(outcome, PredicateOutcome):
        raise TypeError(
            f"FunctionRule {rule_name!r}: predicate must return a PredicateOutcome, "
            f"got {type(outcome).__name__!r} ({outcome!r}) instead"
        )
    return RuleResult(
        rule_name=rule_name,
        passed=outcome.passed,
        detail=outcome.detail,
        data=outcome.data,
    )


def _require_sync_rules(rules: Sequence[Rule[TContext]], owner: str) -> None:
    """Guard the synchronous members against a caller with no type checker.

    Every rule in ``rules`` must have a callable ``evaluate_sync``. Raises
    before any rule runs, so an asynchronous rule placed in a synchronous
    composite, evaluator member or engine is reported at construction or at
    the call, never midway through a tree.

    Raises:
        TypeError: A rule has no callable ``evaluate_sync``.
    """
    for rule in rules:
        if not callable(getattr(rule, "evaluate_sync", None)):
            raise TypeError(
                f"{owner}: accepts only synchronous rules (a SyncRule with an evaluate_sync method); "
                f"{rule.name!r} has no evaluate_sync"
            )


StepDecider: TypeAlias = Callable[[RuleResult, Sequence[RuleResult], int], bool | None]
"""Signature for the decision a :class:`SequentialEvaluator` delegates to:
given the latest sub-result, every sub-result gathered so far (including the
latest), and the total number of sub-rules, return ``True``/``False`` to
stop evaluating right now with that verdict, or ``None`` to keep going.
Invoked once per step (per sub-rule evaluated), not a one-shot classifier of
the whole run. Not parameterized by ``TContext`` — it only ever touches
``RuleResult``/counts, never the evaluation context itself."""


class SequentialEvaluator(Generic[TContext]):
    """Evaluates a list of sub-rules sequentially against one context,
    letting a :data:`StepDecider` choose when to stop.

    Composable — hold one as a field and delegate to it, the same way
    :class:`FunctionRule` holds a predicate. Plain class, no inheritance
    anywhere: every composite's dependency is a visible constructor
    argument, and each piece is unit-testable in isolation.
    """

    def __init__(self, decider: StepDecider, vacuous_result: bool) -> None:
        """Initialise with the stopping decision and the empty-list verdict.

        Args:
            decider: Called once per sub-rule evaluated — see
                :data:`StepDecider`.
            vacuous_result: What to report when ``rules`` is empty, or when
                ``decider`` never resolves to anything but ``None`` even
                after every sub-rule has been evaluated.
        """
        self._decider = decider
        self._vacuous_result = vacuous_result

    async def evaluate(
        self, name: str, rules: Sequence[Rule[TContext]], context: TContext
    ) -> RuleResult:
        """Evaluate ``rules`` in order against ``context``, stopping when
        ``decider`` says to.

        Args:
            name: The name the resulting :class:`~verdict.result.RuleResult`
                carries — the composite's own name, not any sub-rule's.
            rules: Sub-rules evaluated in order until ``decider`` decides,
                or the list is exhausted.
            context: See :meth:`Rule.evaluate`.

        Returns:
            A :class:`~verdict.result.RuleResult` for the composite itself,
            with ``sub_results`` holding every sub-result gathered before
            stopping.
        """
        return await _evaluate_steps(
            self._decider, self._vacuous_result, _generic_result, name, rules, context
        )

    def evaluate_sync(
        self, name: str, rules: Sequence[SyncRule[TContext]], context: TContext
    ) -> RuleResult:
        """The synchronous form of :meth:`evaluate`, returning at once.

        The same result, order, short-circuit and vacuous result, from the
        same decider and the same result builder. An exception from a
        sub-rule propagates from this call.

        Args:
            name: See :meth:`evaluate`.
            rules: Synchronous sub-rules evaluated in order until
                ``decider`` decides, or the list is exhausted.
            context: See :meth:`Rule.evaluate`.

        Returns:
            The result :meth:`evaluate` returns for the same rules and
            context.

        Raises:
            TypeError: A rule in ``rules`` has no ``evaluate_sync``; raised
                before any rule runs.
        """
        _require_sync_rules(rules, "SequentialEvaluator.evaluate_sync")
        return _evaluate_steps_sync(
            self._decider, self._vacuous_result, _generic_result, name, rules, context
        )


_ResultBuilder: TypeAlias = Callable[[str, Sequence[RuleResult], bool, int], RuleResult]
"""Builds a composite's result from what its sequential loop produced: its
name, the sub-results in order, the verdict, and how many sub-rules there
were."""


async def _evaluate_steps(
    decider: StepDecider,
    vacuous_result: bool,
    build: _ResultBuilder,
    name: str,
    rules: Sequence[Rule[TContext]],
    context: TContext,
) -> RuleResult:
    """The one sequential loop behind :class:`SequentialEvaluator` and
    :class:`ShortCircuitEvaluator`.

    Evaluates ``rules`` in order until ``decider`` decides or the list is
    exhausted, then hands what ran to ``build``, so each evaluator builds its
    result once.
    """
    # Checked before the loop, not derived from a post-loop fallback
    # indexing the last evaluated result -- an empty list has no last
    # element, so this must be an independent branch, not a special
    # case of the one below.
    if not rules:
        return build(name, (), vacuous_result, 0)

    so_far: list[RuleResult] = []
    for rule in rules:
        latest = await rule.evaluate(context)
        so_far.append(latest)
        early = decider(latest, so_far, len(rules))
        if early is not None:
            return build(name, so_far, early, len(rules))
    final = decider(so_far[-1], so_far, len(rules))
    return build(name, so_far, final if final is not None else vacuous_result, len(rules))


def _evaluate_steps_sync(
    decider: StepDecider,
    vacuous_result: bool,
    build: _ResultBuilder,
    name: str,
    rules: Sequence[SyncRule[TContext]],
    context: TContext,
) -> RuleResult:
    """The synchronous twin of :func:`_evaluate_steps`: the same loop, the
    same decider and the same builder, over synchronous rules, without a
    coroutine."""
    if not rules:
        return build(name, (), vacuous_result, 0)

    so_far: list[RuleResult] = []
    for rule in rules:
        latest = rule.evaluate_sync(context)
        so_far.append(latest)
        early = decider(latest, so_far, len(rules))
        if early is not None:
            return build(name, so_far, early, len(rules))
    final = decider(so_far[-1], so_far, len(rules))
    return build(name, so_far, final if final is not None else vacuous_result, len(rules))


def _generic_result(name: str, so_far: Sequence[RuleResult], passed: bool, total: int) -> RuleResult:
    """:class:`SequentialEvaluator`'s result.

    Generic default, correct for a custom decider with no simpler shortcut:
    decided with items still unevaluated -> just the one that flipped it;
    decided only once everything was seen (or there was nothing to see) ->
    all of them. Provably wrong for :class:`ShortCircuitEvaluator`
    specifically, which builds its own result using the one extra fact
    (``stop_on``) that a fully generic decider doesn't have access to.
    """
    decided = (len(so_far) - 1,) if len(so_far) < total else tuple(range(len(so_far)))
    return RuleResult(
        rule_name=name,
        passed=passed,
        sub_results=tuple(so_far),
        decided_by_indices=decided,
    )


class ShortCircuitEvaluator(Generic[TContext]):
    """Stops at the first sub-rule whose own ``passed`` equals ``stop_on`` —
    the shape :class:`AndRule` and :class:`OrRule` both are.

    Wraps :class:`SequentialEvaluator` internally; callers never need to
    know that type exists unless they need more than this covers.
    """

    def __init__(self, stop_on: bool) -> None:
        """Initialise with the ``passed`` value that ends evaluation early.

        Only takes ``stop_on`` — unlike :class:`SequentialEvaluator`, where
        ``vacuous_result`` is a genuinely independent fact, here the
        exhaustion case already resolves to ``not stop_on``, and an empty
        list is just that same exhaustion with zero iterations. A second,
        independently-set argument could only ever restate that fact
        correctly or contradict it — never add real information — so it's
        derived, not accepted. Named ``stop_on`` rather than ``passed``:
        ``passed`` would read as a verdict already decided before
        evaluation ever runs; ``stop_on`` reads as what it is, a stopping
        condition.

        Args:
            stop_on: The sub-result ``passed`` value that ends evaluation
                immediately with that same verdict — ``False`` for
                :class:`AndRule` (stop on the first failure), ``True`` for
                :class:`OrRule` (stop on the first pass).
        """
        def decider(latest: RuleResult, so_far: Sequence[RuleResult], total: int) -> bool | None:
            if latest.passed == stop_on:
                return stop_on
            if len(so_far) == total:
                return not stop_on
            return None

        self._stop_on = stop_on
        self._decider: StepDecider = decider

    async def evaluate(
        self, name: str, rules: Sequence[Rule[TContext]], context: TContext
    ) -> RuleResult:
        """See :meth:`SequentialEvaluator.evaluate` — same result, except
        ``decided_by`` is recomputed here rather than trusting
        :class:`SequentialEvaluator`'s own generic rule.

        That generic rule can't distinguish "found the trigger, which
        happened to be the last item evaluated" from "genuinely exhausted
        every item without ever finding it" using count alone — an
        ``AndRule`` failing on its *last* sub-rule has
        ``len(sub_results) == total`` exactly like a genuine full pass
        does. ``stop_on`` is the one extra fact that tells them apart.
        """
        return await _evaluate_steps(
            self._decider, not self._stop_on, self._result, name, rules, context
        )

    def evaluate_sync(
        self, name: str, rules: Sequence[SyncRule[TContext]], context: TContext
    ) -> RuleResult:
        """The synchronous form of :meth:`evaluate`, returning at once.

        The same result, with ``decided_by`` recomputed from ``stop_on`` by
        the same builder. An exception from a sub-rule propagates from this
        call.

        Args:
            name: See :meth:`SequentialEvaluator.evaluate`.
            rules: Synchronous sub-rules, evaluated in order.
            context: See :meth:`Rule.evaluate`.

        Returns:
            The result :meth:`evaluate` returns for the same rules and
            context.

        Raises:
            TypeError: A rule in ``rules`` has no ``evaluate_sync``; raised
                before any rule runs.
        """
        _require_sync_rules(rules, "ShortCircuitEvaluator.evaluate_sync")
        return _evaluate_steps_sync(
            self._decider, not self._stop_on, self._result, name, rules, context
        )

    def _result(self, name: str, so_far: Sequence[RuleResult], passed: bool, total: int) -> RuleResult:
        """This evaluator's result, built once from what the loop produced.

        The trigger was found if and only if the last evaluated sub-result's
        own ``passed`` equals ``stop_on``, regardless of where it landed;
        otherwise every evaluated child (none, when vacuous) explains the
        verdict.
        """
        triggered = bool(so_far) and so_far[-1].passed == self._stop_on
        return RuleResult(
            rule_name=name,
            passed=passed,
            sub_results=tuple(so_far),
            decided_by_indices=(len(so_far) - 1,) if triggered else tuple(range(len(so_far))),
        )


class AndRule(Generic[TContext]):
    """Composite rule that passes only if every sub-rule passes.

    Short-circuits on the first failing sub-rule. Composes a single, shared
    :class:`ShortCircuitEvaluator` rather than hand-rolling its own loop, so
    the sequencing lives in one place a custom composite can reuse — the
    evaluator is an implementation detail, not part of this type's own
    construction syntax or identity.

    Every sub-rule must share the same ``TContext``.

    Attributes:
        name: See :class:`Rule`.
        group: See :class:`Rule`.
    """

    VACUOUS_RESULT = True
    """Pinned fact: ``AndRule([]).evaluate(...)`` always passes — not wired
    into construction (:class:`ShortCircuitEvaluator` derives this
    internally from ``stop_on``), kept here as a directly-readable
    guarantee."""

    _evaluator: ShortCircuitEvaluator[TContext] = ShortCircuitEvaluator(stop_on=False)

    def __init__(self, name: str, rules: list[Rule[TContext]], group: str | None = None) -> None:
        """Initialise with the ordered sub-rules to combine.

        Args:
            name: Unique identifier for this composite rule.
            rules: Sub-rules evaluated in order until one fails (or all
                pass). An empty list vacuously passes.
            group: Optional group label, see :class:`Rule`.
        """
        self.name = name
        self.group = group
        # Copied, not aliased: a caller retaining the list it passed could
        # otherwise change this composite's sub-rules, and its verdict,
        # after construction.
        self._rules = tuple(rules)

    @property
    def sub_rules(self) -> Sequence[Rule[TContext]]:
        """The sub-rules this composite evaluates, in order.

        The stored tuple, already a copy taken at construction, so handing it
        out cannot let a caller reach the list they passed.
        """
        return self._rules

    async def evaluate(self, context: TContext) -> RuleResult:
        """Evaluate sub-rules in order, stopping at the first failure.

        Args:
            context: See :meth:`Rule.evaluate`.

        Returns:
            A :class:`~verdict.result.RuleResult` for this composite rule
            itself — ``passed`` is ``True`` only if every sub-rule
            evaluated passed; ``sub_results`` carries every per-sub-rule
            result gathered before stopping.
        """
        return await self._evaluator.evaluate(self.name, self._rules, context)

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'AndRule "{self.name}"{suffix} — {len(self._rules)} sub-rule(s)'


class OrRule(Generic[TContext]):
    """Composite rule that passes if any sub-rule passes.

    Short-circuits on the first passing sub-rule. The same
    same-``TContext`` requirement across sub-rules applies here too.

    Attributes:
        name: See :class:`Rule`.
        group: See :class:`Rule`.
    """

    VACUOUS_RESULT = False
    """Pinned fact: ``OrRule([]).evaluate(...)`` always fails — not wired
    into construction, kept here as a directly-readable guarantee. See
    :attr:`AndRule.VACUOUS_RESULT`."""

    _evaluator: ShortCircuitEvaluator[TContext] = ShortCircuitEvaluator(stop_on=True)

    def __init__(self, name: str, rules: list[Rule[TContext]], group: str | None = None) -> None:
        """Initialise with the ordered sub-rules to combine.

        Args:
            name: Unique identifier for this composite rule.
            rules: Sub-rules evaluated in order until one passes (or all
                fail). An empty list vacuously fails.
            group: Optional group label, see :class:`Rule`.
        """
        self.name = name
        self.group = group
        # Copied, not aliased: a caller retaining the list it passed could
        # otherwise change this composite's sub-rules, and its verdict,
        # after construction.
        self._rules = tuple(rules)

    @property
    def sub_rules(self) -> Sequence[Rule[TContext]]:
        """The sub-rules this composite evaluates, in order.

        The stored tuple, already a copy taken at construction, so handing it
        out cannot let a caller reach the list they passed.
        """
        return self._rules

    async def evaluate(self, context: TContext) -> RuleResult:
        """Evaluate sub-rules in order, stopping at the first pass.

        Args:
            context: See :meth:`Rule.evaluate`.

        Returns:
            A :class:`~verdict.result.RuleResult` for this composite rule
            itself — ``passed`` is ``True`` as soon as any sub-rule passes;
            ``sub_results`` carries every per-sub-rule result gathered
            before stopping.
        """
        return await self._evaluator.evaluate(self.name, self._rules, context)

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'OrRule "{self.name}"{suffix} — {len(self._rules)} sub-rule(s)'


class NotRule(Generic[TContext]):
    """Composite rule that passes exactly when its one wrapped rule fails.

    No :class:`SequentialEvaluator`/:class:`ShortCircuitEvaluator` composed
    in — one child, no sequence to iterate, so that machinery would be
    indirection for nothing it uses.

    Attributes:
        name: See :class:`Rule`.
        group: See :class:`Rule`.
    """

    def __init__(self, name: str, rule: Rule[TContext], group: str | None = None) -> None:
        """Initialise with the single rule to negate.

        Args:
            name: Unique identifier for this composite rule.
            rule: The rule whose outcome is inverted.
            group: Optional group label, see :class:`Rule`.
        """
        self.name = name
        self.group = group
        self._rule = rule
        self._sub_rules: tuple[Rule[TContext], ...] = (rule,)

    @property
    def sub_rules(self) -> Sequence[Rule[TContext]]:
        """The one negated rule, as a sequence.

        Exactly one part, always, and named the same as every other
        composite's so a walk over a rule tree needs no knowledge of which
        composite it is holding.
        """
        return self._sub_rules

    async def evaluate(self, context: TContext) -> RuleResult:
        """Evaluate the wrapped rule and invert its verdict.

        Args:
            context: See :meth:`Rule.evaluate`.

        Returns:
            A :class:`~verdict.result.RuleResult` for this composite rule
            itself — ``passed`` is the logical negation of the wrapped
            rule's own ``passed``. ``sub_results`` is the one-element
            ``(inner,)``, truthfully — never flattened away. An empty
            ``sub_results`` has to mean *only* "this is a leaf," never also
            "this is a composite hiding its own structure" — that
            guarantee is what makes ``leaves``/``failing_leaves`` safe to
            call on any ``RuleResult`` at all, so ``NotRule`` doesn't get
            to special-case it away just because a failed ``NotRule``'s own
            ``failing_leaves`` can otherwise read as misleadingly empty
            (the cause is a pass, not a failure). ``decided_by`` is the
            one inner result unconditionally, in both directions — correct
            either way, since "inner passed" is genuinely why a failing
            ``NotRule`` failed, not an inconsistency.
        """
        inner = await self._rule.evaluate(context)
        return RuleResult(
            rule_name=self.name,
            passed=not inner.passed,
            sub_results=(inner,),
            decided_by_indices=(0,),
        )

    def __repr__(self) -> str:
        suffix = f" ({self.group})" if self.group else ""
        return f'NotRule "{self.name}"{suffix}'
