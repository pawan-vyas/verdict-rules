<!-- Title: Design 0001: Synchronous Rules -->
# 0001 — Synchronous rules

> **Status: Proposed (2026-12-02); the shape is decided, open questions
> below.** A public synchronous evaluation for rule trees whose every
> rule is synchronous, enforced by the type system, added beside the
> asynchronous contract without changing it, released as 0.4.2 in all
> four languages with the skill. Raised by a consuming state engine
> whose guards are verdict rules and whose pure decision step never
> waits; that consumer designs its synchronous path together with this
> record and adopts it after the release.

## Problem

Every predicate contract is asynchronous: C# `RulePredicate<TContext>`
returns `Task<PredicateOutcome>`, TypeScript `Promise<PredicateOutcome>`,
Dart `Future<PredicateOutcome>`, Python an `Awaitable[PredicateOutcome]`;
every `Rule.evaluate` returns a task, promise, future or coroutine. A
predicate that only reads its context (an age check, a total against a
limit) pays for that machinery on every call, and so does every
composite and evaluator above it. A caller with no event loop (a script,
a synchronous pipeline step) cannot get a `RuleResult` at all without
blocking on a task.

0.4.1 removed what could be removed without an API change: one shared
sequential loop, results built once, and in C# an internal
`IValueRule<TContext>` (`ValueTask`) path that allocates one task at the
outer public call when the predicates' tasks are already complete. A
consumer measured the gain (same filter, same session):

| Language | Row | 0.4.0 | 0.4.1 |
| :-- | :-- | --: | --: |
| C# | a guarded decision, bytes allocated | 4,328 B | 2,784 B |
| C# | a guarded decision, time | 1.52 µs | 1.52 µs |
| TypeScript | a guarded decision, bytes allocated | 11,272 B | 10,385 B |
| Python | a guarded decision | 17.77 µs | 16.27 µs |
| Dart | a guarded decision | within noise | |

What is left needs a public change: each predicate returns a task,
promise, future or coroutine made only to be awaited at once, and in
TypeScript, Dart and Python every `await` of a settled value still costs
a microtask or a coroutine frame.

## Decisions (maintainer, 2026-12-02)

1. **A public synchronous evaluation** for all-synchronous rule trees:
   a real entry point that returns `RuleResult` directly, not an
   asynchronous entry point that happens to complete at once.
2. **The type system prevents** a synchronous evaluation from meeting
   an asynchronous rule. Synchronous rules are their own types; a
   synchronous composite or evaluator accepts only synchronous rules, so
   a tree that could be pending does not compile (C#, Dart) or does not
   type-check (TypeScript, Python under pyright strict). A run-time
   "throws when a sub-rule is pending" design is rejected.
3. **Additive only, released as 0.4.2.** No existing signature changes
   in any language; no existing predicate type is widened. Every
   existing rule and evaluator behaves exactly as today. A synchronous
   rule is also an asynchronous rule, so it can sit inside any existing
   tree; an asynchronous rule can never sit inside a synchronous one.
4. **Designed together with the consumer's record, built here first:**
   a verdict pull request and the 0.4.2 release, then the consumer
   adopts.

## Proposal

### 1. The types per language

Each language adds one predicate type, one synchronous rule contract
that extends the existing rule contract, and a synchronous sibling of
each built-in rule. The synchronous member's name follows the
language's own convention: C# pairs `Evaluate` with the existing
`EvaluateAsync`; TypeScript and Dart use the `Sync` suffix their
platforms use (`readFileSync`, `readAsStringSync`); Python uses
`evaluate_sync`.

| Concept | C# | TypeScript | Dart | Python |
| :-- | :-- | :-- | :-- | :-- |
| Predicate | `delegate PredicateOutcome SyncRulePredicate<TContext>(TContext context)` | `type SyncRulePredicate<T> = (context: T) => PredicateOutcome` | `typedef SyncRulePredicate<T> = PredicateOutcome Function(T context)` | `SyncRulePredicate: TypeAlias = Callable[[TContext], PredicateOutcome]` |
| Contract | `interface ISyncRule<TContext> : IRule<TContext>` with `RuleResult Evaluate(TContext context)` | `interface SyncRule<T> extends Rule<T>` with `evaluateSync(context: T): RuleResult` | `abstract interface class SyncRule<T> implements Rule<T>` with `RuleResult evaluateSync(T context)` | `class SyncRule(Rule[TContext], Protocol[TContext])` with `def evaluate_sync(self, context: TContext) -> RuleResult` |
| Leaf | `SyncFunctionRule<TContext>(string name, SyncRulePredicate<TContext> predicate, string? group = null)` | `SyncFunctionRule<T>(name, predicate: SyncRulePredicate<T>, group?)` | `SyncFunctionRule<T>(String name, SyncRulePredicate<T> predicate, {String? group})` | `SyncFunctionRule(name, predicate: SyncRulePredicate[TContext], group=None)` |
| Composites | `SyncAndRule<TContext>`, `SyncOrRule<TContext>` over `IReadOnlyList<ISyncRule<TContext>>`; `SyncNotRule<TContext>` over one `ISyncRule<TContext>` | `SyncAndRule<T>`, `SyncOrRule<T>` over `readonly SyncRule<T>[]`; `SyncNotRule<T>` | `SyncAndRule<T>`, `SyncOrRule<T>` over `List<SyncRule<T>>`; `SyncNotRule<T>` | `SyncAndRule`, `SyncOrRule` over `Sequence[SyncRule[TContext]]`; `SyncNotRule` |
| Evaluators | `SequentialEvaluator<TContext>.Evaluate(string name, IReadOnlyList<ISyncRule<TContext>> rules, TContext context)`, the same on `ShortCircuitEvaluator<TContext>` | `evaluateSync<T>(name, rules: readonly SyncRule<T>[], context: T): RuleResult` on both | `RuleResult evaluateSync(String name, List<SyncRule<T>> rules, T context)` on both | `def evaluate_sync(self, name, rules: Sequence[SyncRule[TContext]], context) -> RuleResult` on both |

Every synchronous composite also satisfies the existing composite
contract (`ICompositeRule<TContext>`, `CompositeRule`), so a tree walker
reads its sub-rules as today. Each composite carries `VacuousResult` /
`VACUOUS_RESULT` / `vacuousResult` with the same value as its
asynchronous sibling.

What the checker rejects, per language:

| Mistake | C# | TypeScript | Dart | Python (pyright strict) |
| :-- | :-- | :-- | :-- | :-- |
| An `async` predicate given to `SyncFunctionRule` | `Task<PredicateOutcome>` does not convert to `PredicateOutcome` | `Promise<PredicateOutcome>` lacks `passed` | `Future<PredicateOutcome>` is not `PredicateOutcome` | a coroutine function is not `Callable[[T], PredicateOutcome]` |
| A `FunctionRule` (or a consumer's asynchronous rule) inside a synchronous composite or passed to a synchronous evaluator member | `IRule<T>` does not convert to `ISyncRule<T>` | no `evaluateSync` member | `Rule<T>` is not `SyncRule<T>` | protocol member `evaluate_sync` missing |

#### C\#

```csharp
public delegate PredicateOutcome SyncRulePredicate<TContext>(TContext context);

public interface ISyncRule<TContext> : IRule<TContext>
{
    RuleResult Evaluate(TContext context);
}

public sealed class SyncFunctionRule<TContext>(string name, SyncRulePredicate<TContext> predicate, string? group = null)
    : ISyncRule<TContext>
{
    public string Name { get; } = name;
    public string? Group { get; } = group;

    public RuleResult Evaluate(TContext context)
    {
        var outcome = predicate(context);
        return new RuleResult(Name, outcome.Passed, outcome.Detail, outcome.Data);
    }

    // The asynchronous form: the token is checked first, as FunctionRule does; a throw becomes a faulted task.
    public Task<RuleResult> EvaluateAsync(TContext context, CancellationToken cancellationToken = default) => ...;
}

public sealed class SyncAndRule<TContext>(string name, IReadOnlyList<ISyncRule<TContext>> rules, string? group = null)
    : ISyncRule<TContext>, ICompositeRule<TContext>
{
    public const bool VacuousResult = true;
    public IReadOnlyList<IRule<TContext>> SubRules => _rules;   // IReadOnlyList<out T> is covariant
    public RuleResult Evaluate(TContext context) => Evaluator.Evaluate(Name, _rules, context);
    ...
}
```

The dictionary-context twins follow the existing pattern (a
non-generic type wrapping the generic one): `ISyncRule :
ISyncRule<IReadOnlyDictionary<string, object?>>, IRule`,
`SyncRulePredicate`, `SyncFunctionRule`, `SyncAndRule`, `SyncOrRule`,
`SyncNotRule` (open question 1). Each new type is its own file
(`ISyncRuleT.cs`, `SyncFunctionRuleT.cs`, …), as every existing type is.

#### TypeScript

```ts
export type SyncRulePredicate<T> = (context: T) => PredicateOutcome;

export interface SyncRule<T> extends Rule<T> {
  evaluateSync(context: T): RuleResult;
}

export class SyncFunctionRule<T> implements SyncRule<T> {
  constructor(name: string, predicate: SyncRulePredicate<T>, group?: string) { ... }
  evaluateSync(context: T): RuleResult {
    const outcome = assertPredicateOutcome(this.#predicate(context), this.name);   // the same shape check and message
    return new RuleResult(this.name, outcome.passed, { detail: outcome.detail, data: outcome.data });
  }
  async evaluate(context: T): Promise<RuleResult> {
    return this.evaluateSync(context);                                          // a throw becomes a rejection
  }
}

export class SyncAndRule<T> implements SyncRule<T>, CompositeRule<T> {
  static readonly VACUOUS_RESULT = true;
  constructor(name: string, rules: readonly SyncRule<T>[], group?: string) { ... }
  evaluateSync(context: T): RuleResult { return AND_EVALUATOR.evaluateSync(this.name, this.#rules, context); }
  async evaluate(context: T): Promise<RuleResult> { return this.evaluateSync(context); }
}
```

A JavaScript caller has no checker, so each synchronous composite's
constructor and each evaluator's `evaluateSync` throw a `TypeError` when
a rule has no `evaluateSync` function, at construction or at the call,
before any rule runs: the same kind of guard as `assertPredicateOutcome`,
not a pending check. A predicate that returns a promise fails
`assertPredicateOutcome` with its existing message. The new code lives
in its own module (`sync-rule.ts`), exported from `index.ts`.

#### Dart

```dart
typedef SyncRulePredicate<TContext> = PredicateOutcome Function(TContext context);

abstract interface class SyncRule<TContext> implements Rule<TContext> {
  RuleResult evaluateSync(TContext context);
}

class SyncFunctionRule<TContext> implements SyncRule<TContext> {
  SyncFunctionRule(this.name, SyncRulePredicate<TContext> predicate, {this.group}) : _predicate = predicate;
  @override
  RuleResult evaluateSync(TContext context) {
    final outcome = _predicate(context);
    return RuleResult(ruleName: name, passed: outcome.passed, detail: outcome.detail, data: outcome.data);
  }
  @override
  Future<RuleResult> evaluate(TContext context) async => evaluateSync(context); // a throw fails the future
}

class SyncAndRule<TContext> implements SyncRule<TContext>, CompositeRule<TContext> {
  static const bool vacuousResult = true;
  SyncAndRule(this.name, List<SyncRule<TContext>> rules, {this.group}) : _rules = List.unmodifiable(rules);
  @override
  List<Rule<TContext>> get subRules => _rules;
  ...
}
```

`SyncRule` is an `abstract interface class` like `Rule`, so a consumer
implements it; it is not `sealed`. New code in `lib/src/sync_rule.dart`,
exported from `verdict_rules.dart`.

#### Python

```python
SyncRulePredicate: TypeAlias = Callable[[TContext], PredicateOutcome]

@runtime_checkable
class SyncRule(Rule[TContext], Protocol[TContext]):
    def evaluate_sync(self, context: TContext) -> RuleResult: ...

class SyncFunctionRule(Generic[TContext]):
    def __init__(self, name: str, predicate: SyncRulePredicate[TContext], group: str | None = None) -> None: ...

    def evaluate_sync(self, context: TContext) -> RuleResult:
        outcome = self._predicate(context)
        # not a PredicateOutcome (a coroutine included): the existing TypeError; a coroutine is closed first
        return RuleResult(rule_name=self.name, passed=outcome.passed, detail=outcome.detail, data=outcome.data)

    async def evaluate(self, context: TContext) -> RuleResult:
        return self.evaluate_sync(context)

class SyncAndRule(Generic[TContext]):
    VACUOUS_RESULT = True
    def __init__(self, name: str, rules: Sequence[SyncRule[TContext]], group: str | None = None) -> None: ...
```

The synchronous composites take `Sequence` (covariant), so a
`list[SyncFunctionRule[T]]` is accepted. The existing `AndRule` keeps
its `list[Rule[TContext]]` parameter (decision 3), so a variable already
annotated `list[SyncRule[T]]` passed to it needs a `list[Rule[T]]`
annotation under pyright; a literal list does not. New code in
`verdict/sync_rule.py`, exported from `verdict/__init__.py`.

### 2. Same results, order, short-circuit and errors

- **Results.** For the same rules and context, `Evaluate` /
  `evaluateSync` / `evaluate_sync` returns a `RuleResult` equal field by
  field (name, outcome, detail, data, sub-results, decided-by indices)
  to what the asynchronous form of the same tree returns, and to what
  the existing asynchronous composite returns over the same leaves.
- **One decider, one builder.** Each evaluator keeps one step decider
  and one result builder (the `ShortCircuitEvaluator` trigger rule, the
  `SequentialEvaluator` generic rule). The step loop exists twice, a
  synchronous loop and the existing asynchronous one, about ten lines
  each, both calling the same decider and builder. C#: the `Steps` value
  and the decided-by computation move into one shared internal method
  both loops return through.
- **Order and short-circuit.** Sub-rules run one at a time, in order;
  the loop stops where the decider stops it; an empty list returns the
  vacuous result without calling anything.
- **Errors.** A synchronous predicate that throws: the synchronous form
  throws that exception at the call, unwrapped (C#: no
  `AggregateException`); the asynchronous form of a synchronous rule
  never throws at the call and returns a faulted task, rejected promise,
  failed future or raising coroutine, as `FunctionRule` does today. A
  wrong outcome shape raises the existing `TypeError` (TypeScript,
  Python) with the existing message.
- **Cancellation (C#).** The synchronous forms take no token: a
  synchronous predicate cannot observe one. The asynchronous form of a
  synchronous rule checks the token once before it evaluates, as
  `FunctionRule.EvaluateAsync` does.

### 3. A synchronous rule inside an asynchronous tree

A synchronous rule is an `IRule` / `Rule`, so every existing composite,
evaluator and `RulesEngine` accepts it unchanged. Its `evaluate` returns
its synchronous result as a completed task, promise, future or
coroutine; a synchronous composite's `evaluate` evaluates its whole
subtree synchronously and completes once (one task for the subtree, not
one per rule). In C#, the built-in synchronous types also implement the
internal `IValueRule<TContext>`, so an existing `AndRule` holding them
awaits completed `ValueTask`s without a task per child.

The contract for a consumer's own synchronous rule: the synchronous and
asynchronous forms return equal results, and the asynchronous form never
throws at the call. The built-ins pin this with tests; the skill states
it.

The reverse cannot be written: a synchronous composite's constructor and
the evaluators' synchronous members accept only synchronous rules.

### Before and after

C#:

```csharp
// before: a synchronous check written as a task, evaluated asynchronously
var adult = new FunctionRule<Person>("adult", (person, ct) => Task.FromResult(new PredicateOutcome(person.Age >= 18)));
var verdict = await new AndRule<Person>("eligible", [adult, resident]).EvaluateAsync(person);

// after: synchronous rules, a synchronous result
var adult = new SyncFunctionRule<Person>("adult", person => new PredicateOutcome(person.Age >= 18));
RuleResult verdict = new SyncAndRule<Person>("eligible", [adult, resident]).Evaluate(person);

// a synchronous rule inside an asynchronous tree (the unchanged AndRule)
var mixed = await new AndRule<Person>("eligible", [adult, creditCheck]).EvaluateAsync(person);
```

TypeScript:

```ts
// before
const adult = new FunctionRule<Person>("adult", async (p) => ({ passed: p.age >= 18 }));
const verdict = await new AndRule("eligible", [adult, resident]).evaluate(person);

// after
const adult = new SyncFunctionRule<Person>("adult", (p) => ({ passed: p.age >= 18 }));
const verdict: RuleResult = new SyncAndRule("eligible", [adult, resident]).evaluateSync(person);
```

Dart:

```dart
// before
final adult = FunctionRule<Person>('adult', (p) async => PredicateOutcome(p.age >= 18));
// after
final adult = SyncFunctionRule<Person>('adult', (p) => PredicateOutcome(p.age >= 18));
final RuleResult verdict = SyncAndRule<Person>('eligible', [adult, resident]).evaluateSync(person);
```

Python:

```python
# before
async def adult(person: Person) -> PredicateOutcome:
    return PredicateOutcome(person.age >= 18)

# after: a plain function and a plain call, no event loop
def adult(person: Person) -> PredicateOutcome:
    return PredicateOutcome(person.age >= 18)

verdict = SyncAndRule("eligible", [SyncFunctionRule("adult", adult), resident]).evaluate_sync(person)
```

### 4. Compatibility

| Language | Source | Binary or runtime |
| :-- | :-- | :-- |
| C# | additive: new delegates, interfaces and classes, and an `Evaluate` method on each evaluator (a new name, so no existing call binds differently) | additive |
| TypeScript | additive: new types, classes and an `evaluateSync` method on each evaluator; `RulePredicate`, `Rule` and `evaluate` unchanged | unchanged |
| Dart | additive; `RulePredicate` stays `Future<PredicateOutcome> Function(T)`; a consumer's own `implements Rule` needs nothing new | unchanged |
| Python | additive; `RulePredicate` stays awaitable-returning; the `Rule` protocol is unchanged | unchanged |

No new dependency in any language and nothing domain-specific: both
constraints of [`../maintenance/constraints.md`](../maintenance/constraints.md)
hold. None of the four rows of
[the ripple table](../maintenance/before-merging-checklists.md#which-changes-ripple-outward)
changes (result types, the existing rule contract, what an existing
predicate returns, stored versus derived views); a new contract is
added beside them.

### 5. Ripple checklist

The change is additive, but it adds a contract, so it runs the steps of
[the checklist](../maintenance/before-merging-checklists.md#before-merging-one-of-those)
anyway:

1. **Every consumer's usage, read by hand** (`using VerdictRules`,
   `from "verdict-rules"`, `from verdict import`,
   `package:verdict_rules/`). The known consumer wraps each of its
   leaves in a `FunctionRule`, has one composite over
   `SequentialEvaluator` with its own decider and one row list over
   `ShortCircuitEvaluator`; it compiles unchanged on 0.4.2 and moves to
   `SyncFunctionRule`, the synchronous rule contract and the evaluators'
   synchronous members in its own follow-up.
2. **Every real adapter still constructs and consumes the types.** The
   [domain-adapter examples](../extending/domain-adapter-module/README.md)
   keep their asynchronous predicates and gain one synchronous rule
   each, used alone and inside an asynchronous composite.
3. **This package's suite, then the consumer's.** New tests per
   language: every synchronous composite's and evaluator's short-circuit
   proof (call counter), vacuous result, decided-by indices, and errors
   at the first, middle and last sub-rule, in both forms; a differential
   suite that builds each test tree twice, from synchronous rules and
   from `FunctionRule`s over the same predicates made asynchronous, and
   requires equal results; the asynchronous form never throwing at the
   call; C#: cancellation of the asynchronous form. Negative type checks
   for the rejected shapes above where the language's tools allow
   (TypeScript `@ts-expect-error` in a type test, a pyright negative
   sample, Dart analyzer expectations; C# a documented sample).
4. **The example projects**, per language ([`../testing/`](../testing/README.md)):
   unchanged, and each gains a synchronous variant of its decision.
5. **API snapshots and the concept map**
   ([`../maintenance/api-snapshots.md`](../maintenance/api-snapshots.md)):
   new rows in `api-concepts.yaml` for `SyncRule`, `SyncRule.evaluateSync`,
   `SyncRulePredicate`, `SyncFunctionRule`, `SyncAndRule`, `SyncOrRule`,
   `SyncNotRule` and the evaluators' synchronous members; the C#
   dictionary-context twins in `api-surface-allowlist.yaml` as the
   existing twins are; `PublicAPI.Unshipped.txt` in C#; every snapshot
   regenerated.
6. **The shared fixtures** (`graduation_verdict`,
   `marketplace_eligibility`): each language runs them a second time
   with synchronous rules, expecting the same results; the fixture files
   do not change.

Also, per [the documentation sweep](../../AGENTS.md#before-treating-a-behaviour-change-as-done):
mutation testing re-run in every language (the listed survivors stay
the only ones), the package READMEs, `docs/architecture/` and its
diagrams, a new `docs/extending/` page on synchronous rules, each
language's `AGENTS.md`, `docs/testing/`, each CHANGELOG, the root
`README.md`, and the skill: `SKILL.md` and each `references/<language>/`
(when to choose the synchronous family, the two-form contract for a
consumer's own synchronous rule), plus one eval for the subtle mistake
this enables: blocking on the asynchronous form (`.Result`,
`GetAwaiter().GetResult()`, `asyncio.run` per call) instead of using the
synchronous family.

### 6. Release

0.4.2 in C#, TypeScript, Python and Dart together, as every release so
far, with the skill's minor version (0.9.0, new guidance) and
`plugin.json` with it. 0.4.2 is additive by decision 3; the release
notes name the new types per language and state that nothing existing
changed.

## Alternatives

| Shape | For | Against |
| :-- | :-- | :-- |
| Widen the existing predicate type (TypeScript `PredicateOutcome \| Promise<PredicateOutcome>`, Dart `FutureOr<PredicateOutcome>`, Python `PredicateOutcome \| Awaitable[...]`) and add a value form returning "a result or pending" | one predicate type in three languages | rejected: changes an existing signature; every caller that invokes a `RulePredicate` value and chains `.then` on or awaits its result stops type-checking; C# cannot widen `Task<T>` at all; a "result or pending" return still makes every caller handle pending |
| A synchronous `Evaluate` on the existing types that throws when a sub-rule is pending | no new types | rejected: a call that fails at run time for a tree shape is a trap the type system can prevent (decision 2) |
| C# `RulePredicate` returns `ValueTask<PredicateOutcome>` | one delegate | breaks every predicate that returns a `Task`, in source and binary |
| `Rule.evaluate` itself returns a value or pending | one member | breaks every consumer that stores or chains the returned promise, and every C# `IRule` implementer |
| One class per composite, synchronous only when its type argument is (TypeScript `this`-typed `evaluateSync` on `AndRule<T, R extends Rule<T>>`, C# extension methods on `AndRule<TContext, TRule>`) | no sibling types | changes existing declarations; the member exists at run time on every instance, so a cast or a JavaScript caller reaches it with an asynchronous child; not expressible alike in Dart and Python |

## Decided (maintainer, 2026-12-02)

- A public synchronous evaluate for all-synchronous rule trees; separate synchronous rule types so each language's checker rejects
  an async rule in a synchronous tree; additive only, released as 0.4.2 in all four languages with the skill; designed together
  with the consuming state engine's fast path, built here first.
- C#'s dictionary-context rule family gains its synchronous twins in 0.4.2 too.
- `RulesEngine` gains a synchronous run in 0.4.2 (not later).
- No `bool` shorthand constructor for `SyncFunctionRule`: one way to write a predicate, and `PredicateOutcome` carries the detail.
- Names as proposed: a `Sync` prefix on the new types; `Evaluate` in C# (its async form is `EvaluateAsync`), `evaluateSync` in
  TypeScript and Dart, `evaluate_sync` in Python.

## Open questions for the maintainer

1. **C#: ship the dictionary-context twins (`ISyncRule`,
   `SyncFunctionRule`, `SyncAndRule`, … over
   `IReadOnlyDictionary<string, object?>`) in 0.4.2?** Without them a
   synchronous rule over a dictionary context cannot go into the
   non-generic `AndRule` or `RulesEngine`, which take `IRule`.
   Recommendation: yes, following the existing generic and non-generic
   pairs; each twin is a thin wrapper.
2. **`RulesEngine`: a synchronous run (all, named, group over
   synchronous rules) now or later?** Recommendation: later,
   additively; the known consumer composes rules and evaluators
   directly, and synchronous rules already run inside the existing
   engine's asynchronous runs.
3. **A `bool` shorthand for `SyncFunctionRule` (`Func<TContext, bool>`,
   `(context) => boolean`)?** It saves one `PredicateOutcome` per leaf
   but gives the synchronous leaf a shape the asynchronous one lacks.
   Recommendation: no; one predicate shape for both families.
4. **The names: a `Sync` prefix on types (`SyncAndRule`) and
   `Evaluate` / `evaluateSync` / `evaluate_sync` on members?**
   Recommendation: yes; each follows its platform's convention for a
   synchronous twin, and the prefix groups the family in completion
   lists.
