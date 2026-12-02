# Changelog

Release history for the `verdict_rules` Dart package, scoped to this
package — it releases independently of the other language SDKs and of
the AI-agent skill, each of which keeps its own changelog beside its
own manifest. pub.dev parses this file directly and documents whatever
heading matches `## X.Y.Z`, unlike PyPI and npm which follow
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) but parse
nothing — so the headings below stay in pub.dev's own bare form rather
than that convention's bracketed, dated one.

Tagged `dart-vX.Y.Z`.

## Unreleased

## 0.4.2

- **A synchronous rule family, for checks that never wait.**
  `SyncRulePredicate<T>` (`PredicateOutcome Function(T)`),
  `SyncRule<T>` (an `abstract interface class` implementing `Rule<T>` with
  `RuleResult evaluateSync(T context)`), and `SyncFunctionRule`,
  `SyncAndRule`, `SyncOrRule`, `SyncNotRule` and `SyncRulesEngine`
  (`runAllSync`, `runNamedSync`, `tryRunNamedSync`, `runGroupSync`,
  `tryRunGroupSync`). `SequentialEvaluator` and `ShortCircuitEvaluator` gain
  `evaluateSync(name, rules, context)`. The synchronous forms return the
  same results, order, short-circuit, vacuous results and errors as the
  asynchronous ones. A synchronous rule is also a `Rule`, so it fits every
  existing composite and engine, and its `evaluate` never throws at the
  call; a `Rule` or an `async` predicate in a synchronous position is a
  compile error. Nothing existing changed: no signature, no result, no
  behaviour.

## 0.4.1

- **Less work per evaluation, with the public API and every result
  unchanged.** `SequentialEvaluator` and `ShortCircuitEvaluator` share one
  sequential loop that builds each result once, inside one async function:
  `ShortCircuitEvaluator` no longer awaits a second evaluator and rebuilds its
  result. `RuleResult` checks its deciding indices without building a list
  unless one is out of range. A throwing predicate still fails the returned
  future, never throws synchronously.

## 0.4.0

- **The `marketplace_eligibility` example reads its policy thresholds from
  `fixtures/marketplace_eligibility/thresholds.json`** rather than declaring
  its own literals, so the four ports cannot drift from each other or from
  the data their suites assert against.
- **Doc comments in this package's own source state current behaviour only.**
  `FunctionRule.evaluate` explained itself by contrast with an earlier design,
  which ships into rendered API docs where a reader has no context for it. It
  keeps its rationale in present tense.
- **Added `CompositeRule<TContext>`** — an `abstract interface class` a rule
  built from other rules implements, exposing `subRules`: the parts it was
  built from, readable before anything is evaluated. `AndRule`/`OrRule`/
  `NotRule` implement it; a `FunctionRule` does not, so "structure or
  terminal check" is answerable without naming concrete classes. A negation
  reports a one-element unmodifiable list rather than a differently-named
  single rule, so a walk needs no knowledge of which composite it holds, and
  a vacuous composite reports an empty one. Test
  `rule is CompositeRule<TContext>`, never an `is`-chain over the three
  built-ins: a chain silently walks past any other composite, a consumer's
  own included, reporting the rules inside it as absent rather than failing.
  Implemented, never extended, the same way `Rule` is. `Rule` itself is
  unchanged.
- **Added `RuleResult.subResults`** — a composite's own children, in
  evaluation order, holding exactly what it evaluated: never padded to
  the full sub-rule list, never flattened into the parent.
- **Added `RuleResult.leaves`/`failingLeaves`**, and the same pair on
  `RunResult`, flattened across every rule a run evaluated. A consumer
  keying an audit trail on the refusing rules can read every `ruleName` in
  `result.failingLeaves` without knowing the tree's shape -- the whole list,
  since a failed `AndRule` reports the failing leaves of the one sub-rule
  that stopped it, which is a single leaf only when that sub-rule is itself
  a leaf. `failingLeaves` is an independent recursion, not a filter over
  `leaves`: a passed result contributes none even past an earlier
  short-circuited branch that failed, and a failed result with no
  failing children is itself the leaf.
- **Added `RuleResult.decidedBy`** — which of `subResults` explain
  *this* result's own verdict. One level, non-recursive; not the same
  question `failingLeaves` answers. A getter, derived from
  `decidedByIndices`, which is the stored field a constructor call
  passes: the positions of the deciding children within `subResults`,
  not the children themselves. Holding the same results under two fields
  makes the stored graph a DAG, which every tree-shaped encoder expands
  once per path — serialized size would double per nesting level,
  measured at 13 MB for sixteen levels in the sibling SDKs. An index
  naming a child the result does not have throws `ArgumentError` at
  construction.
- **Added `RuleResult.toJson()` and `RunResult.toJson()`**, so
  `jsonEncode(result)` works. `dart:convert` cannot encode an arbitrary
  object and looks for a `toJson()` by convention, which is why this SDK
  needs an explicit method where the other three reach an object's
  fields through their own standard mechanism. Both emit the stored
  fields only; the derived getters are recomputable, and one of them
  cannot be stored at all. `data` remains opaque, so encoding whatever a
  caller put in it is the caller's own responsibility.
- **Added `NotRule`** — passes exactly when its one wrapped rule fails.
- **Added `SequentialEvaluator`/`ShortCircuitEvaluator`** — the
  sequencing `AndRule`/`OrRule` compose, now public so a custom
  composite composes the same primitive rather than hand-rolling a loop.
- **Added**: `FunctionRule`, `AndRule`, `OrRule`, `NotRule` and
  `RulesEngine` override `toString()`, matching `RuleResult`/`RunResult`:
  `FunctionRule "name"` (or `"name" (group)`), `AndRule "name" (group) —
  N sub-rule(s)`, `NotRule "name"`, `RulesEngine — N rule(s), M
  group(s)`. `PredicateOutcome`, `SequentialEvaluator` and
  `ShortCircuitEvaluator` override it too, so nothing public prints as a
  bare instance.
- **Changed**: a predicate returns a `PredicateOutcome`, not a
  `RuleResult`. `RulePredicate` is a
  `Future<PredicateOutcome> Function(TContext)` now. Migration:
  `RuleResult(ruleName: n, passed: x, detail: d)` becomes
  `PredicateOutcome(x, detail: d)` — note `passed` is positional. The
  `FunctionRule` wrapping it owns the name, so a predicate can no longer
  set a `ruleName` that silently disagrees with the rule it belongs to.
- **Changed**: a composite's children live in `subResults`, not `data`.
  Migration: the `result.data as List<RuleResult>` cast every caller
  wrote becomes `result.subResults`, or `result.failingLeaves` if the
  goal was the refusing leaf. `data` stays opaque and now carries only
  what a predicate attached.
- **Changed**: `AndRule`/`OrRule` leave their own `detail` empty. The
  failing sub-rule and its own detail are in
  `subResults`/`decidedBy`/`failingLeaves`. Migration, reproducing 0.3's
  own `AndRule` text for a flat composite:

  ```dart
  result.failingLeaves.map((l) => "'${l.ruleName}' failed: ${l.detail}").join(' | ')
  ```

- **Changed**: `RuleResult`/`RunResult`'s general constructors are no
  longer `const`. Copying the collections they are handed requires a
  call, which a const initializer cannot make, and a const result would
  have to alias the caller's list. Migration: `const RuleResult(...)`
  becomes `RuleResult(...)`; a `const` *variable* holding one becomes
  `final`. For a result with no children, `const RuleResult.leaf(...)`
  below keeps `const` available.
- **Added `const RuleResult.leaf({ruleName, passed, detail, data})`** —
  a leaf result as a compile-time constant. A leaf has no children to
  copy, so both collections are fixed empty, which also means no index
  can be out of range and the constructor needs no body — the two things
  that made the general constructor non-`const`. For a fixed result or a
  test fixture, and for the places Dart requires a constant expression
  rather than merely allowing one.
- **Fixed**: `RunResult.failingLeaves` disagreed with
  `RuleResult.failingLeaves` in both directions. It filtered `leaves` by
  `!passed` instead of forwarding to each result's own getter, and a
  result's verdict is not a function of its leaves' verdicts: a failed
  `NotRule` wraps a child that *passed*, so filtering found a passing
  leaf and reported no failure on a failed run, while a passed `OrRule`
  holding a recovered-from failed branch reported that branch as a
  failure on a passing run. Now
  `[for (final r in results) ...r.failingLeaves]`. `RunResult.leaves` was
  always correct and is unchanged. Reported from downstream use; the
  same defect was present in all four SDKs.
- **Changed**: a custom rule that put its children in `data` now reads
  as a *leaf*. The silent one: a hand-rolled composite — a negation
  written as `RuleResult(ruleName: n, passed: !inner.passed, data:
  [inner])`, say — still compiles and still evaluates, but its child
  disappears from `leaves` and `decidedBy`, which report it as a single
  terminal check. Migration: pass children as `subResults`, with
  `decidedByIndices` naming the ones that explain the verdict — or wrap
  `NotRule`, if the custom rule was only ever a negation.
- **Changed**: `leaves`/`failingLeaves`/`decidedBy` are instance getters
  now, and an instance member always wins over an extension member in
  Dart. An extension on `RuleResult` declaring any of those three names
  is silently shadowed from this version on, with no analyzer warning at
  the call site.
- **Fixed**: a composite's sub-rules and a result's children are copied
  on construction, not aliased. A caller that kept the list it passed
  could change a composite's sub-rules — and its verdict — after
  construction, and adding a result to the very list it was built from
  produced a result containing itself, which every traversal recursed
  through. The lists a result hands back use `List.unmodifiable`, so
  `subResults.add(...)` throws rather than silently changing a result a
  caller already holds.

## 0.3.1

- **Changed**: every doc comment and inline comment in the package's
  own source trimmed to state current behavior only -- design
  rationale, alternatives-considered framing, and cross-references to
  the deeper docs for "the full reasoning" cut, not relocated.

## 0.3.0

**Breaking**: `Rule` is now generic over the context it reads from
(`Rule<TContext>`), along with `FunctionRule`, `AndRule`, `OrRule`, and
`RulesEngine`. An explicit `implements Rule` declaration no longer
compiles on its own -- it becomes `implements Rule<Context>` (using the
new `Context` typedef, now exported) or `implements
Rule<SomeTypedContext>`. Constructor call sites (`FunctionRule(...)`,
`AndRule(...)`, `RulesEngine(...)`) are unaffected.

- **Added**: `Context`, a `typedef` for `Map<String, Object?>`, exported
  from the package root.
- **Added**: every sub-rule inside one `AndRule<TContext>`/
  `OrRule<TContext>` must now be a `Rule` of the exact same `TContext`.

## 0.0.3

- **`## Install`'s dependency constraint now reads `^0.0.2`**, matching
  the version this package was actually at since `0.0.2` shipped -- it
  had been left at the original `^0.0.1` and never bumped alongside.
- **`## Install` now also shows the bare import statement**
  (`import 'package:verdict_rules/verdict_rules.dart';`), matching the
  Python package page's own Install section.
- **The first-example heading is now "A first rule"**, not the generic
  "Use" -- the shared package-README template explicitly names a
  generic "Usage"-style heading as the thing to avoid.
- **"Shape-based rules, within what Dart allows" now comes before
  "What it guarantees"**, not after -- it had been placed last,
  contradicting both the template's own section order and where
  Python's and JS's equivalent highlight sections sit on their own
  pages.
- **The `tryRunNamed`/`tryRunGroup` code example moved out of the
  "Emptiness is not absence" guarantee bullet into its own section**
  ("Absence returns null, not a thrown error"), placed alongside the
  other highlight sections before "What it guarantees" -- it had been a
  multi-paragraph, code-containing digression inside what is meant to
  be a short, skimmable bullet list. The guarantee bullet itself is now
  a short pointer to both `ruleNames`/`groupNames` and
  `tryRunNamed`/`tryRunGroup`, matching the length and shape of
  Python's and JS's own equivalent bullets.

## 0.0.2

- Fixed `pubspec.yaml`'s `repository` field: pointed at this package's
  own subdirectory
  (`https://github.com/pawan-vyas/verdict-rules/tree/main/dart/packages/verdict_rules`)
  rather than the repository root. There is no root `pubspec.yaml` --
  the package lives in a subdirectory of a polyglot monorepo -- so
  pana's "provide a valid pubspec.yaml" check could never find one at
  the bare repository URL and always failed.
- `topics` is now `rules-engine`, `rule-evaluation`, `eligibility`,
  `decision-engine`, `async` -- pub.dev caps this field at 5 entries,
  so it carries a curated subset of the full keyword set this project
  uses everywhere else (see
  [`docs/maintenance/discoverability-metadata.md`](https://github.com/pawan-vyas/verdict-rules/blob/dart-v0.0.2/docs/maintenance/discoverability-metadata.md)). Dropped `policy`:
  it names a rule together with what happens when it's enforced, and
  this package only ever evaluates, never acts on the result.
- **The structural-typing example swaps `hasQuorum`/`quorum` for
  `isBusinessHours`/`hour`** -- kept distinct from
  [`extending/new-rule-shape/`](https://github.com/pawan-vyas/verdict-rules/blob/dart-v0.0.2/docs/extending/new-rule-shape/README.md)'s
  own `quorum`/`ThresholdRule` vocabulary now that both ship in the
  same repository.
- **[`doc/quickstart.md`](https://github.com/pawan-vyas/verdict-rules/blob/dart-v0.0.2/dart/packages/verdict_rules/doc/quickstart.md)'s complete example now nests a composite**
  (`AndRule` containing an `OrRule`, one branch of which is itself a
  further `AndRule`) and demonstrates `runGroup` alongside a passing
  and a failing call, rather than repeating the same flat two-rule
  `AndRule` + `runNamed` shape the package README's own first example
  already covers.
- This git tag also carries this package's own doc set for the
  AI-agent skill, for the first time: [`docs/testing/dart.md`](https://github.com/pawan-vyas/verdict-rules/blob/dart-v0.0.2/docs/testing/dart.md),
  [`docs/architecture/dart.md`](https://github.com/pawan-vyas/verdict-rules/blob/dart-v0.0.2/docs/architecture/dart.md), one file per extending scenario, one
  per sample -- repo-level content the skill fetches on demand, not
  part of the published `.tar.gz` itself.

No library code changed; the package's own runtime behavior is
identical to `0.0.1` throughout.

## 0.0.1

First publish, claiming the name. Correct but minimal: the full type set
and its guarantees, with the tests that prove them, and nothing else yet.

- `Rule` (an `abstract interface class`), `FunctionRule`, `AndRule`,
  `OrRule`, `RulesEngine`, `RuleResult`, `RunResult`.
- Sequential, never concurrent evaluation, so short-circuiting is a real
  contract rather than a best-effort optimisation.
- Vacuous-truth polarity decided per composite: `AndRule([])` passes,
  `OrRule([])` fails.
- Unknown rule names and unknown groups throw rather than returning a
  vacuous pass — emptiness folds to an identity, absence is an error.
- `RulesEngine.tryRunNamed` / `tryRunGroup`, returning null rather than
  throwing when nothing matches — the primitives the throwing forms are built
  on. Null means absent, never failed.
- `RulesEngine.ruleNames` / `groupNames` for enumerating an engine.
- Zero runtime dependencies.

Not yet included: the shared graduation fixture that every language must
pass, and the documentation set. Those arrive before `0.1.0`.
