"""Verdict — a small, zero-dependency, async-native rule-evaluation engine.

Rules are named, composable units (:class:`FunctionRule` for a plain
predicate, :class:`AndRule`/:class:`OrRule`/:class:`NotRule` for
short-circuiting composition, built on the more general
:class:`SequentialEvaluator`/:class:`ShortCircuitEvaluator` a custom
composite can compose directly); a :class:`RulesEngine` runs a set of them
against a context, by any of three modes (all, one named rule, one group).

Each has a synchronous sibling for rules that never wait —
:class:`SyncFunctionRule`, :class:`SyncAndRule`/:class:`SyncOrRule`/
:class:`SyncNotRule` and :class:`SyncRulesEngine`, with ``evaluate_sync`` and
the ``*_sync`` run modes returning results directly, without an event loop.

See ``README.md`` for a quickstart and a worked example, and
``docs/architecture/`` for the full architecture write-up.
"""

from verdict.engine import RulesEngine
from verdict.result import RuleResult, RunResult
from verdict.sync_rule import (
    SyncAndRule,
    SyncFunctionRule,
    SyncNotRule,
    SyncOrRule,
    SyncRule,
    SyncRulePredicate,
    SyncRulesEngine,
)
from verdict.rule import (
    AndRule,
    CompositeRule,
    FunctionRule,
    NotRule,
    OrRule,
    PredicateOutcome,
    Rule,
    RulePredicate,
    SequentialEvaluator,
    ShortCircuitEvaluator,
    StepDecider,
    TContext,
)

__all__ = [
    "AndRule",
    "CompositeRule",
    "FunctionRule",
    "NotRule",
    "OrRule",
    "PredicateOutcome",
    "Rule",
    "RulePredicate",
    "RuleResult",
    "RulesEngine",
    "RunResult",
    "SequentialEvaluator",
    "ShortCircuitEvaluator",
    "StepDecider",
    "SyncAndRule",
    "SyncFunctionRule",
    "SyncNotRule",
    "SyncOrRule",
    "SyncRule",
    "SyncRulePredicate",
    "SyncRulesEngine",
    "TContext",
]
