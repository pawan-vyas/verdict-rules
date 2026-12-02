# JavaScript/TypeScript — agent notes

What is specific to the JS/TS SDK, and to writing JS/TS that uses it.
The engine's own general guarantees are in `SKILL.md`, not repeated here.

## Install and import

```bash
npm install verdict-rules
```

```ts
import {
  AndRule,
  FunctionRule,
  isCompositeRule,
  NotRule,
  OrRule,
  RuleResult,
  RulesEngine,
  RunResult,
  SyncAndRule,
  SyncFunctionRule,
  SyncNotRule,
  SyncOrRule,
  SyncRulesEngine,
  UnknownLookupError,
} from "verdict-rules";
import type { CompositeRule, Context, PredicateOutcome, Rule, RulePredicate, SyncRule, SyncRulePredicate } from "verdict-rules";
```

> `RuleResult` and `RunResult` are classes, so they are value imports --
> `new RuleResult(...)` needs the binding itself, not `import type`.

## The API, in one screen

```ts
interface Rule<TContext> {                // structural — any object of this shape is a Rule
  readonly name: string;
  readonly group?: string;
  evaluate(context: TContext): Promise<RuleResult>;
}
type RulePredicate<TContext> = (context: TContext) => Promise<PredicateOutcome>;
interface PredicateOutcome {              // what a predicate returns; it has no ruleName
  readonly passed: boolean;
  readonly detail?: string;
  readonly data?: unknown;
}
type Context = Record<string, unknown>;   // never `any`; no default type param — dict is Rule<Context>

class UnknownLookupError extends Error {  // the only custom error this SDK defines
  readonly kind: "rule" | "group";        // which lookup missed
  readonly key: string;                   // the name/label that matched nothing
}

new FunctionRule(name, predicate, group?) // TContext inferred from the predicate's own parameter type
new AndRule(name, rules, group?)          // passes only if every sub-rule passes
new OrRule(name, rules, group?)           // passes as soon as one does
new NotRule(name, rule, group?)           // passes exactly when the one wrapped rule fails

rule.subRules                             // a composite's parts, un-evaluated; one element for NotRule
isCompositeRule(rule)                     // type guard narrowing to CompositeRule<T>; a leaf is not one

const engine = new RulesEngine(rules);
await engine.runAll(context);             // every rule, never short-circuits
await engine.runNamed(name, context);     // one rule; throws UnknownLookupError if absent
await engine.runGroup(group, context);    // one group;  throws UnknownLookupError if absent
await engine.tryRunNamed(name, context);  // -> RuleResult | undefined
await engine.tryRunGroup(group, context); // -> RunResult  | undefined
engine.ruleNames, engine.groupNames       // readonly string[] of what exists

new RuleResult(ruleName, passed, { detail?, data?, subResults?, decidedByIndices? })
new RunResult(results)                    // `passed` is derived from the results
```

A predicate reports a `PredicateOutcome`; the `FunctionRule` wrapping it
owns the name and builds the `RuleResult`:

```ts
const overEighteen = new FunctionRule<Context>("over_18", async (ctx) => ({
  passed: (ctx.age as number) >= 18,
  detail: `age ${ctx.age}`,
}));
```

## Reading a result

```ts
result.subResults     // this result's own children, exactly what it evaluated
result.decidedBy      // which of those explain this result's own verdict
result.leaves         // every leaf reachable from here, flattened
result.failingLeaves  // the leaves explaining a failure
```

`RunResult` exposes `leaves`/`failingLeaves` too, flattened across every
rule the run evaluated. Both forward to each result's own view -- in
particular `failingLeaves` is **not** a filter over `leaves`, because a
result's verdict is not a function of its leaves' verdicts (a failed
`NotRule` is its own failing leaf; a passed `OrRule` may hold a failed
branch it recovered from).

**Only `subResults` and `decidedByIndices` are stored.** The other three are
prototype getters, so they are non-enumerable and `JSON.stringify(result)`
emits a finite tree. Build one by passing positions, not children:

```ts
new RuleResult("pair", false, { subResults: [a, b], decidedByIndices: [1] });
```

An index naming a child the result does not have throws `RangeError` at
construction. Instances are `Object.freeze`d -- `readonly` alone is erased
at runtime.

A page with no bundler loads the package's global bundle from a CDN: pin the
version in the URL (`.../verdict-rules@X.Y.Z/dist/verdict-rules.global.js`),
add an `integrity` hash for that exact version, and use the `VerdictRules`
global. The package README's CDN section has the current form.

Key an audit trail on a leaf's own `ruleName`, never a composite's:

```ts
const verdict = await graduates.evaluate(student);
if (!verdict.passed) {
  const refusals = verdict.failingLeaves.map((leaf) => leaf.ruleName);
  logger.warn(`refused by ${refusals.join(", ")}`);
}
```

Composites short-circuit, so these hold only what was evaluated: a passing
`OrRule` has no failing leaves even when an earlier branch failed on the
way to that pass. **A failed `AndRule` reports the failing leaves of the
one sub-rule that stopped it** -- a single leaf only when that sub-rule is
itself a leaf, and several when it is a composite that failed on more than
one of its own. Read the whole list; indexing `[0]!` names one of several
causes without saying so, and the non-null assertion hides that the list
could have been empty.

A custom composite builds its result with the constructor, never by
spreading an existing one -- a spread yields a plain object without the
`leaves`/`failingLeaves` accessors, which is not a `RuleResult`.

## Walking a rule tree

A composite exposes the rules it was built from, before anything is
evaluated. Narrow with `isCompositeRule`, never with `instanceof` — a chain
over `AndRule`/`OrRule`/`NotRule` silently walks past any other composite,
your own included, and reports the rules inside it as absent rather than
failing:

```ts
function leafNames<T>(rule: Rule<T>): string[] {
  return isCompositeRule(rule) ? rule.subRules.flatMap(leafNames) : [rule.name];
}
```

The guard is structural, so your own composite narrows exactly as a built-in
one does — implement `CompositeRule<T>` and you are done. Note the built-ins
store their parts in a `#private` field, so `subRules` is the only way to read
them at all. `subRules` is what was *built*; the result views are what *ran*.

## Synchronous rules

```ts
SyncRule<T>                                  // a Rule<T> with evaluateSync(context: T): RuleResult
new SyncFunctionRule<T>(name, predicate, group?) // predicate: (context: T) => PredicateOutcome
new SyncAndRule<T>(name, rules, group?)      // rules: readonly SyncRule<T>[]
new SyncOrRule<T>(name, rules, group?)
new SyncNotRule<T>(name, rule, group?)
evaluator.evaluateSync(name, rules, context) // on SequentialEvaluator and ShortCircuitEvaluator

const engine = new SyncRulesEngine<T>(rules); // runAllSync, runNamedSync, tryRunNamedSync,
                                              // runGroupSync, tryRunGroupSync
```

```ts
const adult = new SyncFunctionRule<Context>("adult", (ctx) => ({ passed: (ctx.age as number) >= 18 }));
const verdict: RuleResult = new SyncAndRule<Context>("eligible", [adult]).evaluateSync({ age: 21 });
```

Every `Sync*` rule is also a `Rule`: it fits an `AndRule` beside
`FunctionRule`s, and `await rule.evaluate(ctx)` returns what `evaluateSync`
returns. A `FunctionRule` in a `SyncAndRule` does not type-check (no
`evaluateSync`); from plain JavaScript the constructor throws a
`TypeError`. A predicate returning a promise fails the
`PredicateOutcome` shape check.

Your own synchronous rule: `name`, `group`, `evaluateSync(context)`, and
`async evaluate(context) { return this.evaluateSync(context); }` — the
`async` turns a throw into a rejected promise, so the asynchronous form
never throws at the call.

## Which run mode

| Need | Reach for |
| --- | --- |
| One fast pass/fail verdict | A composite's own `evaluate()` |
| Every rule's own outcome (a status page, an audit trail) | `engine.runAll()` |
| One named rule/group; absence would be a bug | The strict lookup — throws |
| One named rule/group; absence is expected, your domain decides what it means | The non-raising lookup |
