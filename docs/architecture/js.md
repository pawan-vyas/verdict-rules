<!-- Title: Verdict Architecture — JS/TS -->
# Verdict architecture — JS/TS

> The concrete JavaScript/TypeScript realization of the shared design
> in [`README.md`](README.md) — read that first. Real type names, real
> method names, the class diagram, and the specific mistakes JS/TS's
> own idiom makes tempting.

## Design philosophy, in JS/TS

Four small modules, each with exactly one job:

- **`rule.ts`** — what a rule *is*: the `Rule` structural interface,
  and three concrete shapes (`FunctionRule`, `AndRule`, `OrRule`).
- **`engine.ts`** — how a set of rules gets *run*: `RulesEngine` and
  its three execution modes.
- **`result.ts`** — what evaluation *produces*: `RuleResult`/`RunResult`,
  deliberately plain, readonly interfaces.
- **`errors.ts`** — `UnknownLookupError`, the one concrete type this
  SDK needs that the others get from their own standard library. See
  "Extensibility, concretely" below for why.

`Rule` is a plain TypeScript `interface`, not an abstract class — a
custom rule implementation never needs to import from this package or
extend anything; it just needs a `name`, an optional `group`, and an
`evaluate(context)` method returning `Promise<RuleResult>`. Structural
typing over nominal typing is the whole reason `FunctionRule` can exist
at all: it's not a special case the engine recognizes, it's an ordinary
`Rule` that happens to delegate to a plain async function.

## Type structure, concretely

```mermaid
classDiagram
    class Rule~TContext~ {
        <<Interface>>
        +name: string
        +group?: string
        +evaluate(context: TContext)* Promise~RuleResult~
    }
    class PredicateOutcome {
        <<Interface>>
        +passed: boolean
        +detail?: string
        +data?: unknown
    }
    class FunctionRule~TContext~ {
        -predicate: RulePredicate~TContext~
        +evaluate(context: TContext) Promise~RuleResult~
    }
    class AndRule~TContext~ {
        -rules: readonly Rule~TContext~[]
        +evaluate(context: TContext) Promise~RuleResult~
    }
    class OrRule~TContext~ {
        -rules: readonly Rule~TContext~[]
        +evaluate(context: TContext) Promise~RuleResult~
    }
    class NotRule~TContext~ {
        -rule: Rule~TContext~
        +evaluate(context: TContext) Promise~RuleResult~
    }
    class RulesEngine~TContext~ {
        -byName: Map~string, Rule~TContext~~
        -byGroup: Map~string, Rule~TContext~[]~
        +runAll(context: TContext) Promise~RunResult~
        +runNamed(name: string, context: TContext) Promise~RuleResult~
        +runGroup(group: string, context: TContext) Promise~RunResult~
        +tryRunNamed(name: string, context: TContext) Promise~RuleResult|undefined~
        +tryRunGroup(group: string, context: TContext) Promise~RunResult|undefined~
        +ruleNames readonly string[]
        +groupNames readonly string[]
    }
    class RuleResult {
        +ruleName: string
        +passed: boolean
        +detail: string
        +data: unknown
        +subResults: readonly RuleResult[]
        +decidedByIndices: readonly number[]
        +decidedBy: readonly RuleResult[]
        +leaves: readonly RuleResult[]
        +failingLeaves: readonly RuleResult[]
    }
    class RunResult {
        +passed: boolean
        +results: readonly RuleResult[]
        +leaves: readonly RuleResult[]
        +failingLeaves: readonly RuleResult[]
    }
    class UnknownLookupError {
        +kind: "rule"|"group"
        +key: string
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
    RulesEngine ..> UnknownLookupError : throws
    RunResult --> RuleResult : contains
    RuleResult --> RuleResult : subResults
```

See [`README.md`](README.md)'s "Type structure" section for why each of
these relationships is shaped the way it is — the reasoning applies
here unchanged; this diagram is just TypeScript's own type syntax for
it. One real difference from every other SDK: `Rule` here is an
`interface`, not a class or a `Protocol`-style runtime-checkable type —
TypeScript's structural typing is purely a compile-time property, so
there is no `isinstance(x, Rule)` equivalent to reach for at runtime.
If code genuinely needs to confirm an unknown value is rule-shaped at
runtime, that's a plain duck-typed check
(`typeof x.evaluate === "function"`), not a language feature this
package can hand over.

`RuleResult` and `RunResult` are the exception: those two are classes
with public constructors, not interfaces. A structural result shape
would let a caller hand-build one whose `leaves`/`failingLeaves`
disagreed with its own `subResults`, and the type checker would accept
it; deriving them on a real class leaves nothing to disagree with. A
custom composite therefore constructs its result — `{ ...result }`
yields a plain object without the accessors, which is not a
`RuleResult`.

`leaves`/`failingLeaves`/`decidedBy` are prototype getters computed on
access. Being accessors they are non-enumerable, so `JSON.stringify`
emits the stored fields only — `subResults` plus `decidedByIndices`, an
array of positions — and that stored half is a finite tree. The
constructor throws `RangeError` on a position naming a child the result
does not have. `README.md`'s "Inspecting a composite's own decision"
section covers what each of the three answers, and why only `subResults`
can be the stored one.

One JS-specific encoding quirk worth knowing before reading a payload:
`JSON.stringify` omits an `undefined`-valued property entirely rather
than emitting `null`, so an unset `data` produces no `data` key at all —
where Python's `asdict` emits `"data": null`.

`AndRule`/`OrRule` share two module-level `ShortCircuitEvaluator`
instances rather than holding one each: `TContext` is erased at runtime
and `evaluate` is generic per call, so nothing about evaluation depends
on the type argument. `NotRule` composes neither — one child has no
sequence to iterate. `SequentialEvaluator` is the general form a custom
composite composes directly, taking a `StepDecider` that returns
`true`/`false` to stop or `undefined` to continue.

## Generic context, concretely

`Rule<TContext>` — and `FunctionRule`, `AndRule`, `OrRule`,
`RulesEngine` alongside it — is generic over the context it reads from,
with **no default type parameter**. This was considered and rejected:
a `Rule<TContext = Context>` default would make "deliberately chose
dict-context" and "forgot to type this" look identical in source, a
real inconsistency in a codebase this strict elsewhere (`strict: true`,
`noUncheckedIndexedAccess: true`). Dict-context is `Rule<Context>`,
written out every time:

```ts
import { AndRule, FunctionRule, RulesEngine, type Context } from "verdict-rules";

interface OrderContext {
  total: number;
  isMember: boolean;
}

const orderTotalMet = async (ctx: OrderContext) => ({
  ruleName: "order_total_met",
  passed: ctx.total >= 50,
});

// TContext is inferred from orderTotalMet's own parameter type -- no
// explicit type argument needed at the constructor call site.
const rule = new FunctionRule("order_total_met", orderTotalMet);

// A cohesive family of rules sharing one context can now say so:
const engine = new RulesEngine<OrderContext>([rule]);
```

**Dict-context stays first-class, permanently — not an "escape hatch."**
`FunctionRule<Context>`/`RulesEngine<Context>` are exactly as valid as
any interface-typed rule. A rule meant to be reused across genuinely
different aggregate shapes — an `isVerifiedUser` check wanted inside
both a checkout flow and an onboarding flow, where the fact lives at a
different nesting path in each — is naturally served by dict-context; a
strictly-typed rule would need an explicit projecting adapter at every
reuse site (see
[`../extending/reusing-a-rule-across-contexts/`](../extending/reusing-a-rule-across-contexts/README.md)).

**`AndRule<TContext>`/`OrRule<TContext>` require every sub-rule to
share the exact same `TContext`** — `tsc` rejects mixing
`Rule<OrderContext>` and `Rule<SignupContext>` inside one
`AndRule<OrderContext>` at compile time. This is the real guarantee a
typed composite buys over dict-context: today, two rules secretly
expecting different shapes of a plain object can be combined and only
fail at runtime on a missing property; once typed, that mismatch never
compiles.

**Why `RuleResult`/`RunResult` stay non-generic.** Context is input,
read at every predicate call site; `data` is output, written once and
already documented as opaque — a caller already expects to
runtime-check its shape. Genericizing `data` would force every rule
that might ever compose under one `AndRule` to share one `TData`, which
a composite's own `data` (a `readonly RuleResult[]` of sub-results, each
possibly carrying an unrelated domain object in its own `data`) already
contradicts.

## Synchronous rules, concretely

The synchronous family (see [`README.md`](README.md)'s "Synchronous
rules") lives in its own module, `sync-rule.ts`, and uses the `Sync`
suffix Node's own APIs use (`readFileSync`):

```mermaid
classDiagram
    class Rule~TContext~ {
        <<Interface>>
        +evaluate(context: TContext)* Promise~RuleResult~
    }
    class SyncRule~TContext~ {
        <<Interface>>
        +evaluateSync(context: TContext)* RuleResult
    }
    class SyncFunctionRule~TContext~ {
        -predicate: SyncRulePredicate~TContext~
        +evaluateSync(context: TContext) RuleResult
    }
    class SyncAndRule~TContext~ {
        +VACUOUS_RESULT = true
        +evaluateSync(context: TContext) RuleResult
    }
    class SyncOrRule~TContext~ {
        +VACUOUS_RESULT = false
        +evaluateSync(context: TContext) RuleResult
    }
    class SyncNotRule~TContext~ {
        +evaluateSync(context: TContext) RuleResult
    }
    class ShortCircuitEvaluator {
        +evaluate(name, rules, context) Promise~RuleResult~
        +evaluateSync(name, rules: readonly SyncRule[], context) RuleResult
    }
    class SyncRulesEngine~TContext~ {
        +runAllSync(context: TContext) RunResult
        +runNamedSync(name, context) RuleResult
        +tryRunNamedSync(name, context) RuleResult|undefined
        +runGroupSync(group, context) RunResult
        +tryRunGroupSync(group, context) RunResult|undefined
    }

    Rule <|-- SyncRule
    SyncRule <|.. SyncFunctionRule
    SyncRule <|.. SyncAndRule
    SyncRule <|.. SyncOrRule
    SyncRule <|.. SyncNotRule
    SyncAndRule o-- SyncRule : sub-rules
    SyncOrRule o-- SyncRule : sub-rules
    SyncNotRule o-- SyncRule : the one negated rule
    SyncAndRule ..> ShortCircuitEvaluator : evaluateSync
    SyncOrRule ..> ShortCircuitEvaluator : evaluateSync
    SyncRulesEngine o-- SyncRule : holds
```

- **`SyncRule<T>` is a structural interface extending `Rule<T>`**, so a
  plain object with `name`, `evaluate` and `evaluateSync` is one. A
  `FunctionRule` has no `evaluateSync`, so it does not type-check as a
  `SyncRule`; `test-types/sync-rule.ts` pins every rejected shape with
  `@ts-expect-error`, checked by `npm run typecheck`.
- **A JavaScript caller has no checker**, so each synchronous composite's
  constructor, each evaluator's `evaluateSync` and `SyncRulesEngine`'s
  constructor throw a `TypeError` when a rule has no `evaluateSync`
  function — before any rule runs, a guard of the same kind as the
  predicate-shape check, not a pending check.
- **A predicate that returns a promise** fails the existing
  `assertPredicateOutcome` check with its existing message, because a
  promise has no boolean `passed`.
- **`evaluate` is `async` and returns `evaluateSync`'s result**, so a
  throw becomes a rejected promise, never a throw at the call.
- **One decider, one builder.** `rule.ts` keeps one decider and one
  result builder per evaluator; `evaluateSteps` and `evaluateStepsSync`
  are the two loops that drive them. `RulesEngine` and `SyncRulesEngine`
  share one internal `RuleIndex`.

## Execution model, concretely

`AndRule`/`OrRule` evaluate their sub-rules with a plain `for…of` loop
and `await`, one at a time — never `Promise.all` or any other
concurrent scheduling. Reaching for `Promise.all` here is the single
most tempting mistake in a JS/TS composite: it still returns the same
boolean, but destroys the short-circuit guarantee described in
[`README.md`](README.md), because every sub-rule's promise has already
been created — and its executor already running — before the first
result comes back.

## Three ways to run rules, concretely

The decision tree for which of these to reach for, and why, is in
[`README.md`](README.md#three-ways-to-run-rules-and-when-each-is-the-right-one)
— the same shape for every language. This SDK's own method names:

| Mode | JS/TS method | Synchronous sibling |
| --- | --- | --- |
| A composite's own evaluate | `AndRule`/`OrRule`.`evaluate()` | `SyncAndRule`/`SyncOrRule`.`evaluateSync()` |
| Run everything the engine holds | `RulesEngine.runAll()` | `SyncRulesEngine.runAllSync()` |
| Look up one rule — strict / non-throwing | `runNamed()` / `tryRunNamed()` | `runNamedSync()` / `tryRunNamedSync()` |
| Look up one named group — strict / non-throwing | `runGroup()` / `tryRunGroup()` | `runGroupSync()` / `tryRunGroupSync()` |

## Extensibility, concretely

Any object with a `name`, an optional `group`, and an
`evaluate(context): Promise<RuleResult>` method already satisfies
`Rule` structurally — TypeScript's structural typing is the closest
available analogue to Python's `Protocol`. Languages with nominal type
systems instead require an explicit `implements` clause, which is a
real difference in the extension story rather than only its syntax.

`UnknownLookupError` exists because JavaScript has no built-in
lookup-error type the way Python has `KeyError`, C# has
`KeyNotFoundException`, and Dart has `ArgumentError`. A bare `Error`
would leave a caller matching on message text, which breaks the moment
a message is reworded — so this package exports a real type instead:
`instanceof UnknownLookupError` is stable, and its `kind` and `key`
fields say what was missing without parsing prose.

## Testing, concretely

`new AndRule("x", []).evaluate()` passes and `new OrRule("x", []).evaluate()`
fails, being the identities of the folds they perform — the same
answers `Array.prototype.every`/`.some` give on an empty array.
`runNamed("typo")` and `runGroup("typo")` both throw
`UnknownLookupError`. `tryRunNamed`/`tryRunGroup` return `undefined`
instead of throwing, and `undefined` always means *absent*, never
*vacuously passed*.

## Related docs

- [`README.md`](README.md) — the shared, language-agnostic design this
  page is JS/TS's own realization of.
- [`../maintenance/`](../maintenance/README.md) — changing this package
  itself.
- [`../extending/`](../extending/README.md) — building on top of this
  package from a consumer's own code, with no changes here.
- [`../testing/js.md`](../testing/js.md) — how this package's own test
  suite is organized, and current coverage.
