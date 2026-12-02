<!-- Title: Verdict Architecture — Python -->
# Verdict architecture — Python

> The concrete Python realization of the shared design in
> [`README.md`](README.md) — read that first. Real type names, real
> method names, the class diagram, and the specific mistakes Python's
> own standard library makes tempting.

## Design philosophy, in Python

Three small modules, each with exactly one job:

- **`rule.py`** — what a rule *is*: the `Rule` structural interface, and
  four concrete shapes (`FunctionRule`, `AndRule`, `OrRule`).
- **`engine.py`** — how a set of rules gets *run*: `RulesEngine` and its
  three execution modes.
- **`result.py`** — what evaluation *produces*: `RuleResult`/`RunResult`,
  deliberately plain and immutable.

`Rule` is a `Protocol`, not an `ABC` — a custom rule implementation
never needs to import from this package or inherit from anything; it
just needs a `name`, a `group`, and an `evaluate(context)` coroutine.
Structural typing over nominal typing is the whole reason `FunctionRule`
can exist at all: it's not a special case the engine recognizes, it's an
ordinary `Rule` that happens to delegate to a plain function.

## Type structure, concretely

```mermaid
classDiagram
    class Rule~TContext~ {
        <<Protocol>>
        +name: str
        +group: str|None
        +evaluate(context: TContext)* RuleResult
    }
    class PredicateOutcome {
        +passed: bool
        +detail: str
        +data: object|None
    }
    class FunctionRule~TContext~ {
        -predicate: Callable~TContext, Awaitable~PredicateOutcome~~
        +evaluate(context: TContext) RuleResult
    }
    class AndRule~TContext~ {
        -rules: list~Rule~TContext~~
        +evaluate(context: TContext) RuleResult
    }
    class OrRule~TContext~ {
        -rules: list~Rule~TContext~~
        +evaluate(context: TContext) RuleResult
    }
    class NotRule~TContext~ {
        -rule: Rule~TContext~
        +evaluate(context: TContext) RuleResult
    }
    class RulesEngine~TContext~ {
        -_by_name: dict~str, Rule~TContext~~
        -_by_group: dict~str, list~Rule~TContext~~~
        +run_all(context: TContext) RunResult
        +run_named(name: str, context: TContext) RuleResult
        +run_group(group: str, context: TContext) RunResult
        +try_run_named(name: str, context: TContext) RuleResult|None
        +try_run_group(group: str, context: TContext) RunResult|None
        +rule_names tuple~str~
        +group_names tuple~str~
    }
    class RuleResult {
        +rule_name: str
        +passed: bool
        +detail: str
        +data: object|None
        +sub_results: Sequence~RuleResult~
        +decided_by_indices: Sequence~int~
        +decided_by: list~RuleResult~
        +leaves: list~RuleResult~
        +failing_leaves: list~RuleResult~
    }
    class RunResult {
        +passed: bool
        +results: list~RuleResult~
        +leaves: list~RuleResult~
        +failing_leaves: list~RuleResult~
    }

    Rule <|.. FunctionRule
    Rule <|.. AndRule
    Rule <|.. OrRule
    Rule <|.. NotRule
    FunctionRule ..> PredicateOutcome : its predicate reports
    AndRule o-- Rule : sub-rules
    OrRule o-- Rule : sub-rules
    NotRule o-- Rule : the one negated rule
    RulesEngine o-- Rule : holds
    RulesEngine ..> RuleResult : produces
    RulesEngine ..> RunResult : produces
    RunResult --> RuleResult : contains
    RuleResult --> RuleResult : sub_results
```

See [`README.md`](README.md)'s "Type structure" section for why each of
these relationships is shaped the way it is — the reasoning applies
here unchanged; this diagram is just Python's own type syntax for it.
`RuleResult`/`RunResult` are deliberately not generic — see "Generic
context, concretely" below for why `data` stays opaque rather than
following `TContext`.

`leaves`/`failing_leaves`/`decided_by` are all `@property` methods
computed on access, not stored fields — which is why
`dataclasses.asdict()` returns the stored fields only, and why a result's
own object graph stays a finite tree. The stored half is `sub_results`
plus `decided_by_indices`, a tuple of positions; `__post_init__` rejects
a position naming a child the result does not have, which the
objects-valued form admitted no check for at all. `README.md`'s
"Inspecting a composite's own decision" section covers what each of the
three answers, and why only `sub_results` can be the stored one.

`AndRule`/`OrRule` hold a class-level `ShortCircuitEvaluator` rather
than a loop of their own, and `NotRule` holds none — one child has no
sequence to iterate. `SequentialEvaluator` is the general form a custom
composite composes directly, taking a `StepDecider` that returns
`True`/`False` to stop or `None` to continue; `ShortCircuitEvaluator`
is the narrower case where a single sub-result value ends evaluation.

## Generic context, concretely

`Rule` is generic over the context it reads from (`TContext`), declared
as `Protocol[TContext]`. This is purely a typing-level addition —
Python erases generics at runtime, so nothing about how a rule executes
changes, and every existing structural rule keeps satisfying `Rule`
unconditionally whether or not it names a type argument:

```python
from dataclasses import dataclass
from verdict import AndRule, FunctionRule, PredicateOutcome, Rule, RulesEngine

@dataclass(frozen=True)
class OrderContext:
    total: float
    is_member: bool

async def order_total_met(context: OrderContext) -> PredicateOutcome:
    return PredicateOutcome(passed=context.total >= 50.0)

# TContext is inferred from order_total_met's own annotation -- no
# explicit type argument needed at the call site.
rule: FunctionRule[OrderContext] = FunctionRule("order_total_met", order_total_met)

# A cohesive family of rules sharing one context can now say so:
engine: RulesEngine[OrderContext] = RulesEngine([rule])
```

**Dict-context stays first-class, permanently — not an "escape hatch."**
`Rule[dict[str, Any]]` is exactly as valid a type argument as any
dataclass, and an untyped `Rule`/`FunctionRule`/`RulesEngine` (erasing to
`Rule[Any]`) works exactly as it always has. A rule meant to be reused
across genuinely different aggregate shapes — an `is_verified_user`
check wanted inside both a checkout flow and an onboarding flow, where
the fact lives at a different nesting path in each — is naturally
served by dict-context; a strictly-typed rule would need an explicit
projecting adapter at every reuse site (see
[`../extending/reusing-a-rule-across-contexts/`](../extending/reusing-a-rule-across-contexts/README.md)).

**`AndRule[TContext]`/`OrRule[TContext]` require every sub-rule to share
the exact same `TContext`** — enforced by a type checker (mypy, pyright)
once a caller names a type argument, though Python itself doesn't
enforce it at runtime. This is the same boundary every Python generic
has: naming `Rule[OrderContext]` and then handing `evaluate` an
unrelated object still runs, and fails wherever the predicate's own body
first touches a missing attribute, not with a type-system error. A type
checker is what actually catches the mismatch before that point.

**Why `RuleResult`/`RunResult` stay non-generic.** Context is input,
read at every predicate call site; `Data`/`data` is output, written once
and already documented as opaque — a caller already expects to
runtime-check its shape. Genericizing `Data` would force every rule that
might ever compose under one `AndRule` to share one `TData`, which a
composite's own `data` (a `list[RuleResult]` of sub-results, each
possibly carrying an unrelated domain object in its own `data`) already
contradicts — see
[`domain-adapter-module/python.md`](../extending/domain-adapter-module/python.md)
for the real shipped example this is proven against.

**Recommended for consumers who want the same strictness this gave
before generics existed**: pyright's `reportMissingTypeArgument` or
mypy's `disallow_any_generics`, since `verdict` itself can't force a
caller's own lint configuration to require an explicit type argument.

## Synchronous rules, concretely

The synchronous family (see [`README.md`](README.md)'s "Synchronous
rules") lives in `verdict/sync_rule.py`, with `evaluate_sync` and the
`*_sync` run modes:

```mermaid
classDiagram
    class Rule~TContext~ {
        <<Protocol>>
        +evaluate(context) Awaitable~RuleResult~
    }
    class SyncRule~TContext~ {
        <<Protocol>>
        +evaluate_sync(context) RuleResult
    }
    class SyncFunctionRule~TContext~ {
        -predicate: SyncRulePredicate
        +evaluate_sync(context) RuleResult
    }
    class SyncAndRule~TContext~ {
        +VACUOUS_RESULT = True
        +evaluate_sync(context) RuleResult
    }
    class SyncOrRule~TContext~ {
        +VACUOUS_RESULT = False
        +evaluate_sync(context) RuleResult
    }
    class SyncNotRule~TContext~ {
        +evaluate_sync(context) RuleResult
    }
    class ShortCircuitEvaluator~TContext~ {
        +evaluate(name, rules, context) Awaitable~RuleResult~
        +evaluate_sync(name, rules: Sequence~SyncRule~, context) RuleResult
    }
    class SyncRulesEngine~TContext~ {
        +run_all_sync(context) RunResult
        +run_named_sync(name, context) RuleResult
        +try_run_named_sync(name, context) RuleResult|None
        +run_group_sync(group, context) RunResult
        +try_run_group_sync(group, context) RunResult|None
    }

    Rule <|-- SyncRule
    SyncRule <|.. SyncFunctionRule
    SyncRule <|.. SyncAndRule
    SyncRule <|.. SyncOrRule
    SyncRule <|.. SyncNotRule
    SyncAndRule o-- SyncRule : sub-rules
    SyncOrRule o-- SyncRule : sub-rules
    SyncNotRule o-- SyncRule : the one negated rule
    SyncAndRule ..> ShortCircuitEvaluator : evaluate_sync
    SyncOrRule ..> ShortCircuitEvaluator : evaluate_sync
    SyncRulesEngine o-- SyncRule : holds
```

- **`SyncRule` is a `@runtime_checkable` `Protocol` extending `Rule`.**
  Under pyright strict, a `FunctionRule` is not a `SyncRule` (protocol
  member `evaluate_sync` missing) and a coroutine function is not a
  `SyncRulePredicate`; `tests/typecheck/sync_rule_samples.py` pins each
  rejected shape with a rule-specific `# pyright: ignore`, and the suite
  runs pyright with unnecessary ignores as errors.
- **The synchronous composites and engine take `Sequence`**, which is
  covariant, so a `list[SyncFunctionRule[T]]` is accepted. The existing
  `AndRule` keeps its `list[Rule[T]]` parameter, so a variable already
  annotated `list[SyncRule[T]]` passed to it needs a `list[Rule[T]]`
  annotation under pyright; a literal list does not.
- **A run-time guard for a caller without a checker.** Each synchronous
  composite's constructor, each evaluator's `evaluate_sync` and
  `SyncRulesEngine`'s constructor raise `TypeError` when a rule has no
  callable `evaluate_sync`, before any rule runs — the same guard, and the
  same message, as JavaScript's.
- **A coroutine returned by a predicate** (an `async def` passed by
  mistake) is closed, then rejected with the existing `TypeError` and
  message, so no "coroutine was never awaited" warning follows.
- **`evaluate` is a coroutine function returning `evaluate_sync()`'s
  result**: calling it never raises; awaiting it raises what
  `evaluate_sync` would.
- **One decider, one builder.** `_evaluate_steps` and
  `_evaluate_steps_sync` drive the same decider and builder, and
  `FunctionRule` and `SyncFunctionRule` share one outcome check.
  `RulesEngine` and `SyncRulesEngine` share one internal `_RuleIndex`.

## Execution model, concretely

`AndRule`/`OrRule` evaluate their sub-rules with a plain `for` loop and
`await`, one at a time — never `asyncio.gather` or any other concurrent
scheduling. Reaching for `asyncio.gather` here is the single most
tempting mistake in a Python composite: it still returns the same
boolean, but destroys the short-circuit guarantee described in
[`README.md`](README.md), because every sub-rule's coroutine has
already been scheduled before the first result comes back.

## Three ways to run rules, concretely

The decision tree for which of these to reach for, and why, is in
[`README.md`](README.md#three-ways-to-run-rules-and-when-each-is-the-right-one)
— the same shape for every language. Python's own method names:

| Mode | Python method | Synchronous sibling |
| --- | --- | --- |
| A composite's own evaluate | `AndRule`/`OrRule`.`evaluate()` | `SyncAndRule`/`SyncOrRule`.`evaluate_sync()` |
| Run everything the engine holds | `RulesEngine.run_all()` | `SyncRulesEngine.run_all_sync()` |
| Look up one rule — strict / non-raising | `run_named()` / `try_run_named()` | `run_named_sync()` / `try_run_named_sync()` |
| Look up one named group — strict / non-raising | `run_group()` / `try_run_group()` | `run_group_sync()` / `try_run_group_sync()` |

## Extensibility, concretely

Any object with `name`, `group`, and an `evaluate(context) -> RuleResult`
coroutine already satisfies `Rule` structurally (`@runtime_checkable`, so
`isinstance(x, Rule)` genuinely works, not just static type-checking).

## Testing, concretely

`AndRule([])` passes and `OrRule([])` fails, being the identities of the
folds they perform — the same answers Python's own `all([])` and
`any([])` give. `run_named("typo")` and `run_group("typo")` both raise
`KeyError`. `try_run_named`/`try_run_group` return `None` instead of
raising, and `None` always means *absent*, never *vacuously passed*.

## Related docs

- [`README.md`](README.md) — the shared, language-agnostic design this
  page is Python's own realization of.
- [`../../python/packages/verdict-rules/docs/quickstart.md`](../../python/packages/verdict-rules/docs/quickstart.md) —
  core concepts and the one worked example.
- [`../maintenance/`](../maintenance/README.md) — changing this package
  itself.
- [`../extending/`](../extending/README.md) — building on top of this
  package from a consumer's own code, with no changes here.
- [`../testing/python.md`](../testing/python.md) — how this package's
  own test suite is organized, and current coverage.
