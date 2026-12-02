<!-- Title: Extending — Synchronous Rules (JS/TS) -->
# Synchronous rules: JS/TS

> The concept, the diagram, and the contract are in
> [`README.md`](README.md) — read that first. This page is the concrete
> JS/TS code.

## A decision with no promise

```ts
import { AndRule, FunctionRule, type RuleResult, SequentialEvaluator, SyncAndRule, SyncFunctionRule, type SyncRule } from "verdict-rules";

interface Person {
  age: number;
  country: string;
}

const adult = new SyncFunctionRule<Person>("adult", (p) => ({ passed: p.age >= 18, detail: `age ${p.age}` }));
const resident = new SyncFunctionRule<Person>("resident", (p) => ({ passed: p.country === "nz" }));
const eligible = new SyncAndRule<Person>("eligible", [adult, resident]);

const verdict: RuleResult = eligible.evaluateSync({ age: 21, country: "nz" });
console.log(verdict.passed); // true
console.log(eligible.evaluateSync({ age: 15, country: "nz" }).failingLeaves.map((l) => l.ruleName)); // [ 'adult' ]
```

## A synchronous rule inside an asynchronous tree

```ts
const creditCheck = new FunctionRule<Person>("credit", async () => ({ passed: true }));
const mixed = new AndRule<Person>("eligible", [adult, creditCheck]);
console.log((await mixed.evaluate({ age: 21, country: "nz" })).passed); // true
```

The reverse — a `FunctionRule` inside a `SyncAndRule`, or passed to
`ShortCircuitEvaluator.evaluateSync` — does not type-check
(`FunctionRule` has no `evaluateSync`). From plain JavaScript it throws a
`TypeError` at construction or at the call, before any rule runs.

## Your own synchronous rule

Implement `evaluateSync`, and an `async evaluate` that returns it: an
`async` function turns a throw into a rejected promise, so the
asynchronous form never throws at the call.

```ts
const atLeastTwo = new SequentialEvaluator((_latest, soFar, total) => {
  const passed = soFar.filter((r) => r.passed).length;
  if (passed >= 2) return true;
  return passed + (total - soFar.length) < 2 ? false : undefined;
}, false);

class AtLeastTwo implements SyncRule<Person> {
  readonly name: string;
  readonly group: string | undefined = undefined;
  readonly #rules: readonly SyncRule<Person>[];

  constructor(name: string, rules: readonly SyncRule<Person>[]) {
    this.name = name;
    this.#rules = [...rules];
  }

  evaluateSync(context: Person): RuleResult {
    return atLeastTwo.evaluateSync(this.name, this.#rules, context);
  }

  async evaluate(context: Person): Promise<RuleResult> {
    return this.evaluateSync(context);
  }
}

const two = new AtLeastTwo("two_of_two", [adult, resident]);
console.log(new SyncAndRule<Person>("outer", [two]).evaluateSync({ age: 30, country: "nz" }).passed); // true
console.log((await two.evaluate({ age: 30, country: "au" })).passed); // false
```

## Related

- [`README.md`](README.md) — the spec this implements.
- [`../../../js/examples/graduation_verdict/graduation-verdict.js`](../../../js/examples/graduation_verdict/graduation-verdict.js)
  — `buildGraduationCheckSync` and `SyncAtLeastNRule`, the full worked
  version, run against the shared fixture.
