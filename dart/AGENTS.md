# AGENTS.md — Dart SDK

Dart-specific rules, on top of the repo-root [`../AGENTS.md`](../AGENTS.md).
Read that first; this file only adds what is particular to this language.

## The guarantees, in Dart terms

- **Sequential evaluation.** `AndRule`/`OrRule` delegate to a
  `ShortCircuitEvaluator`, itself wrapping `SequentialEvaluator`'s plain
  `for` loop with `await`. **Never `Future.wait`.** A custom composite
  composes the same evaluator rather than hand-rolling the loop.
  Short-circuiting only means something if later work never *starts*, and the
  returned boolean is identical either way — so this is the one mistake here
  that passes its own tests.
- **Vacuous truth.** `AndRule([])` passes, `OrRule([])` fails.
- **Emptiness is not absence.** Empty composites fold to their identity;
  unknown rule names and unknown groups throw `ArgumentError` from
  `runNamed`/`runGroup`, and return null from `tryRunNamed`/`tryRunGroup`.
  The `try` forms are the **primitives** — the throwing ones are assertions on
  top, so there is one lookup path rather than two that can drift.

  A lookup that **matches** always reports its real verdict, so a caller's
  fallback can never mask a failure. When testing code that uses one, cover the
  *present but failing* case — testing only the absent one looks complete and
  misses the direction where a bug is silent.
- **A predicate returns a `PredicateOutcome`.** `PredicateOutcome(true)` —
  `passed` is positional — plus an optional `detail`/`data`, never a
  `RuleResult`. The `FunctionRule` wrapping it owns the name and builds the
  result, so a predicate cannot name itself something the rule disagrees
  with.
- **`RuleResult.data` is opaque.** Never read or written by verdict — it
  carries whatever a predicate attached, unchanged. A composite's children
  live in `subResults`, which holds only what actually ran: never padded to
  the full sub-rule list, never flattened into the parent's level.
  `decidedByIndices` stores the *positions* of the children explaining the
  verdict — positions, not the children themselves, so the stored graph stays
  a tree and a result stays serializable. Everything else is a getter computed
  on access: `decidedBy` indexes those positions into `subResults` and stops
  after one level; `leaves` and `failingLeaves` recurse. `failingLeaves` is an
  **independent recursion, never a filter over `leaves`** — a passing result
  has none, even when a short-circuited branch failed on the way to that pass.
  An out-of-range index is rejected by the constructor with an
  `ArgumentError`. `toJson()` emits the stored fields only — Dart alone needs
  it spelled out, since `jsonEncode` looks for a `toJson()` by convention.
- **Synchronous rules are their own types.** `SyncRule<T>` is an
  `abstract interface class` implementing `Rule<T>` with
  `RuleResult evaluateSync(T context)`; `SyncFunctionRule`, `SyncAndRule`,
  `SyncOrRule`, `SyncNotRule` and `SyncRulesEngine` accept only it, and
  each evaluator has `evaluateSync` beside `evaluate`. A `Rule<T>` or an
  `async` predicate there is a compile error
  (`sync_rule_type_check_test.dart`). A synchronous rule's `evaluate` is
  `async`, so a throw fails the future, never throws at the call.

## Be precise about structural typing

Do not write that "Dart has no structural typing." It does, for **function
types** — any function matching the predicate signature is a rule through
`FunctionRule`, with nothing declared. A tear-off works directly.

What Dart lacks is structural typing for a **multi-member interface**: an
object carrying `name`, `group` and `evaluate` is not thereby a `Rule`, where
Python's `Protocol` and TypeScript's structural interfaces would accept it.
That narrow difference is the honest statement.

## Layout

`dart/` holds *distributions* rather than being one: the published package is
`packages/verdict_rules/`, with its pubspec, README, changelog, `lib/`, `test/`
and `example/` together. A second package is a new sibling directory under
`packages/` and nothing existing moves.

**There is deliberately no root `pubspec.yaml` yet.** Pub workspaces are the
matching convention, but they require an SDK floor of `^3.6.0`, and this
package targets `>=3.0.0` to stay reachable. Raising the floor to gain shared
resolution across a single package would cost reach and buy nothing. The
directory layout is adopted now — it is the part that makes a second package
additive — and the workspace root is added the day a second package actually
exists, which is also the day the shared lockfile starts paying for itself.

Until then, run every command from inside the package directory rather than
from `dart/`.

## Conventions

- `Rule` is an `abstract interface class` — implemented, never extended.
- Context is `Map<String, Object?>`, never `Map<String, dynamic>`. `dynamic`
  disables type checking; `Object?` still accepts a map straight out of
  `jsonDecode` without a cast.
- lowerCamelCase throughout: `runAll`, `runNamed`, `runGroup`, `ruleNames`,
  `groupNames`, `ruleName`.
- **Zero runtime dependencies.** `dev_dependencies` are fine.
- Public API lives in `lib/verdict_rules.dart`; everything else is `lib/src/`.
- Keep `example/` runnable. pub.dev scores its presence and surfaces it on the
  package page, so it is the first code most readers see — not an afterthought.

## This package ships full, real source — same category as Python

Worth recording for the day this language has its own evals (see
[`csharp/AGENTS.md` — no local source to peek at](../csharp/AGENTS.md#worth-watching-once-evals-exist-here-no-local-source-to-peek-at)
for the full context): a Python eval was seen opening the
installed package's own source to double-check a signature already fully
documented in
[`references/python/agent-notes.md`](../skills/verdict/references/python/agent-notes.md),
and it found nothing the doc didn't already say. Whether an agent does the
same here is confounded by the same fact that made it cheap in Python — no
`.pubignore` and no pubspec exclude entries in this package, so pub's own
default applies: `lib/` is exactly what a consumer's pub cache holds, real
and commented, never a compiled artifact. Dart has no compiled-distribution
stage for libraries at all, so this is not a choice this package made — it's
true of every package on pub.dev. Sits at the same end of the spectrum as
[`python/AGENTS.md`](../python/AGENTS.md); contrast
[`js/AGENTS.md` — distribution shape](../js/AGENTS.md#distribution-shape-is-effectively-permanent)
(bundled, not raw) and
[`csharp/AGENTS.md` — no local source to peek at](../csharp/AGENTS.md#worth-watching-once-evals-exist-here-no-local-source-to-peek-at)
(no local source at all).

## Before calling a change done

```bash
cd dart/packages/verdict_rules && dart analyze && dart test
```

`dart analyze` must report no issues — `analysis_options.yaml` enables
strict casts, inference and raw types deliberately.

For a release, also `dart pub publish --dry-run` and expect zero warnings.

## Tests prove behaviour, not just booleans

Short-circuiting is proven with a call log, never with the final boolean.
Vacuous-truth polarities and unknown-lookup throws each get their own test.
See the repo-root [`docs/testing/`](../docs/testing/README.md).
