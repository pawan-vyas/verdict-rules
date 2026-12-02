<!-- Title: Verdict Quickstart (JS/TS) -->
# Verdict — Quickstart

> The six names you need, and one complete example wiring the composites
> and the engine together.
> See [`../README.md`](../README.md) for this package's own
> `npm install`/first-rule quickstart, the top-level
> [`../../../../README.md`](../../../../README.md) for what Verdict is in
> narrative form, and
> [`../../../../docs/architecture/`](../../../../docs/architecture/README.md)
> for the full design reasoning — this doc is just "how do I start."

## Core concepts

- **`Rule`** — anything with a `name`, an optional `group`, and an
  `evaluate(context: Context): Promise<RuleResult>` method. A plain
  TypeScript `interface`: any object of the right shape already *is* a
  `Rule`, with no `implements`, no base class, no registration — the
  same property Python's `Protocol` gives.
- **`FunctionRule`** — wraps a plain async predicate as a `Rule`. The
  common case: most rules are "run this function against the context."
  The predicate reports a **`PredicateOutcome`** (`{ passed, detail?,
  data? }`) — never a `RuleResult` directly, and never a `ruleName`:
  `FunctionRule` already owns the name it was constructed with, so the
  predicate has no legitimate reason to restate it.
- **`AndRule`** / **`OrRule`** — composite rules that combine other
  rules, short-circuiting the same way a boolean `&&`/`||` expression
  would (`AndRule` stops at the first failure, `OrRule` stops at the
  first pass).
- **`NotRule`** — wraps exactly one rule and inverts it: it passes when
  that rule fails. One child, so it has no vacuous case.
- **`SyncFunctionRule`**, **`SyncAndRule`** / **`SyncOrRule`** /
  **`SyncNotRule`**, **`SyncRulesEngine`** — the synchronous siblings, for
  checks that never wait: a predicate returning a `PredicateOutcome`
  directly, and `evaluateSync()` / the `run*Sync` modes return results
  with no promise. Each is also a `Rule`, so it fits any asynchronous
  composite too.
- **`RulesEngine`** — holds a set of rules and runs them three ways:
  `runAll` (every rule, full diagnostic picture — deliberately does
  **not** short-circuit), `runNamed` (one specific rule by name),
  `runGroup` (every rule sharing a group label). An unknown name or
  label throws `UnknownLookupError`; `tryRunNamed`/`tryRunGroup` return
  `undefined` instead, for callers whose own domain has an answer for
  absence — see
  [`../../../../docs/extending/absence-vs-failure/`](../../../../docs/extending/absence-vs-failure/README.md).
- **`RuleResult`** / **`RunResult`** — frozen classes with public
  constructors, so a custom rule builds one rather than returning an
  object literal. Each answers three different questions about a
  composite's decision: `subResults` (what actually ran, one level),
  `decidedBy` (which of those children explain *this* verdict, one
  level), and `leaves`/`failingLeaves` (the terminal checks, fully
  recursive). A result stores only `subResults` plus `decidedByIndices`,
  the *positions* within it of the deciding children — so building a
  result by hand means passing positions, and an out-of-range one throws
  a `RangeError` at construction. Every other view is a getter, derived
  and computed on access, which is what keeps a result a tree and
  `JSON.stringify`-able. `RuleResult.data` is a fully opaque slot for a
  caller's own domain object to ride through evaluation — Verdict never
  reads or depends on its shape.

## One complete example

Composites nest arbitrarily deep — an `AndRule` can hold an `OrRule`,
which can hold another `AndRule`, and so on. The same leaf checks below
also get registered on a `RulesEngine` under one shared group label, so
`runGroup` can report on all four regardless of whether the nested
decision above ever looked at each one:

```ts
import { AndRule, OrRule, FunctionRule, RulesEngine, type Context, type PredicateOutcome } from "verdict-rules";

async function inputsValid(context: Context): Promise<PredicateOutcome> {
  return { passed: context.has_required_fields as boolean };
}

async function autoApproved(context: Context): Promise<PredicateOutcome> {
  return { passed: context.auto_approved as boolean };
}

async function reviewerAssigned(context: Context): Promise<PredicateOutcome> {
  return { passed: context.reviewer_assigned as boolean };
}

async function reviewCompleted(context: Context): Promise<PredicateOutcome> {
  return { passed: context.review_completed as boolean };
}

const taskApproved = new AndRule("task_approved", [
  new FunctionRule("inputs_valid", inputsValid),
  new OrRule("approval_path", [
    new FunctionRule("auto_approved", autoApproved),
    new AndRule("manual_review", [
      new FunctionRule("reviewer_assigned", reviewerAssigned),
      new FunctionRule("review_completed", reviewCompleted),
    ]),
  ]),
]);

const passing = {
  has_required_fields: true,
  auto_approved: false,
  reviewer_assigned: true,
  review_completed: true,
};
let result = await taskApproved.evaluate(passing);
console.log(result.passed); // true -- auto_approved failed, but manual review covered it

const failing = { ...passing, review_completed: false };
result = await taskApproved.evaluate(failing);
console.log(result.passed); // false -- neither approval path succeeded

// The same four leaf checks, registered flat under one group for a full
// diagnostic view -- runGroup never short-circuits, so every check reports
// regardless of whether the nested decision above stopped early.
const engine = new RulesEngine([
  new FunctionRule("inputs_valid", inputsValid, "approval_checks"),
  new FunctionRule("auto_approved", autoApproved, "approval_checks"),
  new FunctionRule("reviewer_assigned", reviewerAssigned, "approval_checks"),
  new FunctionRule("review_completed", reviewCompleted, "approval_checks"),
]);
const diagnostic = await engine.runGroup("approval_checks", passing);
console.log(diagnostic.results.map((r) => r.passed));
// [true, false, true, true] -- auto_approved's own failure is visible here,
// even though the nested decision above never had to look at it once the
// manual-review branch already succeeded
```

```mermaid
sequenceDiagram
    participant Caller as 📞 (top-level await)
    participant Top as 🔀 AndRule<br/>task_approved
    participant R1 as ✅ inputs_valid
    participant Path as 🔀 OrRule<br/>approval_path
    participant R2 as ❌ auto_approved
    participant Manual as 🔀 AndRule<br/>manual_review
    participant R3 as ✅ reviewer_assigned
    participant R4 as ✅ review_completed

    Caller->>Top: evaluate(context)
    Top->>R1: evaluate(context)
    R1-->>Top: { passed: true }
    Top->>Path: evaluate(context)
    Path->>R2: evaluate(context)
    R2-->>Path: { passed: false }
    Note over Path: First branch failed —<br/>OrRule must try the next one
    Path->>Manual: evaluate(context)
    Manual->>R3: evaluate(context)
    R3-->>Manual: { passed: true }
    Manual->>R4: evaluate(context)
    R4-->>Manual: { passed: true }
    Note over Manual: Both sub-rules passed —<br/>AndRule itself passes
    Manual-->>Path: { passed: true }
    Note over Path: A later branch passed —<br/>OrRule itself passes
    Path-->>Top: { passed: true }
    Note over Top: Both sub-rules passed —<br/>AndRule itself passes
    Top-->>Caller: { passed: true }
```

> **Reading the Sequence**:
>
> 1. **`inputs_valid` passes first** — a plain leaf check, no nesting
>    involved yet.
> 2. **`approval_path`'s first branch fails** — `auto_approved` is
>    `false`, so the `OrRule` has no choice but to try its next branch;
>    an `OrRule` only stops early once *something* passes, never on a
>    failure.
> 3. **`manual_review`, itself an `AndRule`, runs both its own checks**
>    and passes — this is the nesting: `approval_path`'s second branch
>    is a whole composite, not a leaf.
> 4. **Every result folds upward** — `manual_review`'s pass makes
>    `approval_path` pass, which makes `task_approved` pass. The caller
>    only ever sees the one top-level `RuleResult`.
> 5. **`runGroup` tells a different story from the same rules** — it
>    reports `auto_approved`'s real failure, something the nested
>    decision above never had to surface once a later branch succeeded.

## A typed context

The example above uses `Context` (a plain `Record<string, unknown>`),
which stays first-class permanently. But a cohesive family of rules
sharing one shape can say so, and then a sub-rule expecting a different
shape stops compiling rather than failing at runtime on a missing
property:

```ts
import { AndRule, FunctionRule, RulesEngine } from "verdict-rules";

interface OrderContext {
  total: number;
  isMember: boolean;
}

const orderTotalMet = async (ctx: OrderContext) => ({ passed: ctx.total >= 50 });
const isMember = async (ctx: OrderContext) => ({ passed: ctx.isMember });

// TContext is inferred from each predicate's own parameter type -- no
// explicit type argument at any constructor call site.
const freeShipping = new AndRule("free_shipping", [
  new FunctionRule("order_total_met", orderTotalMet),
  new FunctionRule("is_member", isMember),
]);

const engine = new RulesEngine([freeShipping]);
const result = await engine.runNamed("free_shipping", { total: 75, isMember: false });
console.log(result.passed);                       // false
console.log(result.failingLeaves[0]?.ruleName);   // is_member
```

`Rule<TContext>` has **no default type parameter**, so dict-context is
written out as `Rule<Context>` rather than being what you get by
forgetting. `AndRule`/`OrRule` require every sub-rule to share the exact
same `TContext`, which `tsc` enforces at compile time — the real
guarantee a typed composite buys.
[`../../../../docs/architecture/js.md`](../../../../docs/architecture/js.md)
covers the mechanics;
[`extending/reusing-a-rule-across-contexts/`](../../../../docs/extending/reusing-a-rule-across-contexts/README.md)
covers when dict-context is the better answer.

## Synchronous rules

When no check waits on anything, write plain predicates and evaluate with
no promise:

```ts
import { SyncAndRule, SyncFunctionRule, type Context } from "verdict-rules";

const freeShipping = new SyncAndRule<Context>("free_shipping", [
  new SyncFunctionRule<Context>("total_met", (ctx) => ({ passed: (ctx.total as number) >= 50 })),
  new SyncFunctionRule<Context>("is_member", (ctx) => ({ passed: ctx.isMember === true })),
]);

const result = freeShipping.evaluateSync({ total: 75, isMember: false });
console.log(result.passed); // false
console.log(result.failingLeaves[0]?.ruleName); // is_member
```

The result is the same, field by field, as the asynchronous rules
return. A synchronous rule also sits inside an `AndRule` beside
asynchronous ones; a `FunctionRule` inside a `SyncAndRule` does not
type-check, and throws a `TypeError` from plain JavaScript. See
[`extending/synchronous-rules/`](../../../../docs/extending/synchronous-rules/README.md).

## Next: build rules from your own configuration, not just hard-coded ones

Because rules are just objects, they're straightforward to build up at
runtime from whatever configuration a caller already has, rather than
hand-writing one `FunctionRule` per case — see
[`../../../../docs/extending/data-driven-rule-construction/`](../../../../docs/extending/data-driven-rule-construction/README.md)
for the scenario.

## Related docs

- [`../../../../README.md`](../../../../README.md) — the narrative front door.
- [`../../../../docs/architecture/`](../../../../docs/architecture/README.md) — the full
  design reasoning.
- [`../../../../docs/extending/`](../../../../docs/extending/README.md) — building on top
  of this package from your own code.
- [`../../../../docs/testing/`](../../../../docs/testing/README.md) — `npm run build
  && npm test`, and what a test here actually needs to prove.
- [`../../../../fixtures/README.md`](../../../../fixtures/README.md) — more worked examples.
