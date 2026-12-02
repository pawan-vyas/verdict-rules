# Changelog

Release history for the `verdict-rules` Python package. Format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versioning follows
[semantic versioning](https://semver.org/), scoped to this package — it releases
independently of the other language SDKs and of the AI-agent skill, each of
which keeps its own changelog beside its own manifest.

Tagged `python-vX.Y.Z`.

## [Unreleased]

## [0.4.2] - 2026-12-02

### Added

- **A synchronous rule family, for checks that never wait.**
  `SyncRulePredicate` (`Callable[[TContext], PredicateOutcome]`), the
  `SyncRule` protocol (a `Rule` with `evaluate_sync(context) -> RuleResult`),
  and `SyncFunctionRule`, `SyncAndRule`, `SyncOrRule`, `SyncNotRule` and
  `SyncRulesEngine` (`run_all_sync`, `run_named_sync`, `try_run_named_sync`,
  `run_group_sync`, `try_run_group_sync`), in `verdict.sync_rule` and
  exported from `verdict`. `SequentialEvaluator` and `ShortCircuitEvaluator`
  gain `evaluate_sync(name, rules, context)`. The synchronous forms return
  the same results, order, short-circuit, vacuous results and exceptions as
  the asynchronous ones, with no event loop. A synchronous rule is also a
  `Rule`, so it fits every existing composite and engine, and calling its
  `evaluate` never raises. Under pyright strict an asynchronous rule in a
  synchronous position does not type-check, and without a checker the
  synchronous constructors and `evaluate_sync` members raise `TypeError`
  before any rule runs; a coroutine returned by a
  predicate is closed and rejected with the existing `TypeError`. Nothing
  existing changed: no signature, no result, no behaviour.

## [0.4.1] - 2026-12-02

### Changed

- **Less work per evaluation, with the public API and every result
  unchanged.** `ShortCircuitEvaluator` builds its result once from the shared
  sequential loop, instead of awaiting `SequentialEvaluator.evaluate` and
  copying its result with `dataclasses.replace`. `RuleResult` checks its
  deciding indices without building a list unless one is out of range.

## [0.4.0] - 2026-10-03

### Added

- The `marketplace_eligibility` example reads its policy thresholds from
  the shared `fixtures/marketplace_eligibility/thresholds.json` rather than
  declaring its own literals, so the four ports cannot drift from each other
  or from the data their suites assert against.
- Doc comments in this package's own source state current behaviour only.
  `PredicateOutcome`, `FunctionRule.evaluate` and `AndRule` each explained
  themselves by contrast with an earlier design, which ships into rendered API
  docs and IDE tooltips where a reader has no context for it. Each keeps its
  rationale in present tense.
- **`CompositeRule`** — a runtime-checkable `Protocol` a rule built from
  other rules satisfies, exposing `sub_rules`: the parts it was built from,
  readable before anything is evaluated. `AndRule`/`OrRule`/`NotRule`
  satisfy it; a `FunctionRule` does not, so "structure or terminal check" is
  answerable without naming concrete types. A negation reports a one-element
  sequence rather than a differently-named single rule, so a walk needs no
  knowledge of which composite it holds, and a vacuous composite reports an
  empty one. Walk a tree with `isinstance(rule, CompositeRule)`, never an
  `isinstance` chain over the three built-ins: a chain silently walks past
  any other composite, a consumer's own included, reporting the rules inside
  it as absent rather than failing. `Rule` is unchanged, so an existing rule
  keeps satisfying it. This describes what was *built*; `sub_results` and the
  flattened views describe what *ran*.
- **`RuleResult.sub_results`** — a composite's own children, in
  evaluation order, holding exactly what it evaluated: never padded to
  the full sub-rule list, never flattened into the parent. An empty
  `sub_results` *is* the leaf signal, structurally.
- **`RuleResult.leaves` / `RuleResult.failing_leaves`**, and the same
  pair on `RunResult`, flattened across every rule a run evaluated. A
  consumer keying an audit trail on the refusing rules can read every
  `rule_name` in `result.failing_leaves` without knowing the tree's shape --
  the whole list, since a failed `AndRule` reports the failing leaves of the
  one sub-rule that stopped it, which is a single leaf only when that
  sub-rule is itself a leaf.
  `failing_leaves` is an independent recursion, not a filter over
  `leaves`: a passed result contributes none even when an earlier
  short-circuited branch failed on the way to that pass, and a failed
  result with no failing children is itself the leaf.
- **`RuleResult.decided_by`** — which of `sub_results` explain *this*
  result's own verdict. One level, non-recursive; not the same question
  `failing_leaves` answers. A `@property`, derived from
  `decided_by_indices`, which is the stored field a constructor call
  passes: the positions of the deciding children within `sub_results`,
  not the children themselves. Holding the same results under two fields
  makes the stored graph a DAG, and `dataclasses.asdict` (and every other
  tree-shaped walk) expands a shared node once per path — serialized size
  doubled per nesting level, measured at 13 MB for sixteen levels. An
  index naming a child the result does not have raises `IndexError` at
  construction, which the objects form admitted no check for.
- **`RuleResult` and `RunResult` are serializable.**
  `json.dumps(dataclasses.asdict(result))` emits the stored fields only;
  `leaves`/`failing_leaves`/`decided_by` are `@property` accessors,
  absent from the output and recomputable from what is there. `data`
  remains opaque, so encoding whatever a caller put in it is the caller's
  own responsibility.
- **`NotRule`** — passes exactly when its one wrapped rule fails. No
  vacuous case, since it wraps exactly one rule.
- **`SequentialEvaluator` / `ShortCircuitEvaluator`** — the sequencing
  `AndRule`/`OrRule` compose, now public so a custom composite composes
  the same primitive rather than hand-rolling a loop.
  `SequentialEvaluator` takes a `StepDecider` returning `True`/`False`
  to stop or `None` to continue; `ShortCircuitEvaluator` is the narrower
  case where one sub-result value ends evaluation.
- `FunctionRule`, `AndRule`, `OrRule`, `NotRule` and `RulesEngine` define
  `__repr__`, matching `RuleResult`/`RunResult`'s dataclass-generated
  ones: `FunctionRule "name"` (or `"name" (group)`), `AndRule "name"
  (group) — N sub-rule(s)`, `NotRule "name"`, `RulesEngine — N rule(s),
  M group(s)`.

### Changed

- **A predicate returns a `PredicateOutcome`, not a `RuleResult`.**
  Migration: `return RuleResult(rule_name=..., passed=x, detail=d)`
  becomes `return PredicateOutcome(passed=x, detail=d)`. The
  `FunctionRule` wrapping it owns the name and builds the result, so a
  predicate can no longer set a `rule_name` that silently disagrees with
  the rule it belongs to. A predicate still returning a `RuleResult`
  raises `TypeError` rather than appearing to work.
- **A composite's children live in `sub_results`, not `data`.**
  Migration: the `cast(list[RuleResult], result.data)` walk every caller
  wrote becomes `result.sub_results`, or `result.failing_leaves` if the
  goal was the refusing leaf. `data` stays opaque and now carries only
  what a predicate attached.
- **A custom rule that put its children in `data` now reads as a
  *leaf*.** The silent one: a hand-rolled composite — a negation written
  as `RuleResult(name, not inner.passed, data=[inner])`, say — still
  compiles and still evaluates, but its child disappears from `leaves`
  and `decided_by`, which report it as a single terminal check.
  Migration: pass children as `sub_results`, with `decided_by_indices`
  naming the ones that explain the verdict — or wrap `NotRule`, if the
  custom rule was only ever a negation.
- **`AndRule`/`OrRule` leave their own `detail` empty.** Composing a
  shared evaluator leaves no channel richer than a boolean to build a
  string from. The failing sub-rule and its own detail are in
  `sub_results`/`decided_by`/`failing_leaves`. Migration, reproducing
  0.3's own `AndRule` text for a flat composite:

  ```python
  " | ".join(f"{leaf.rule_name!r} failed: {leaf.detail}" for leaf in result.failing_leaves)
  ```

### Fixed

- **`RunResult.failing_leaves` disagreed with
  `RuleResult.failing_leaves`** in both directions. It filtered the
  flattened leaves by `not passed` instead of forwarding to each result's
  own property, and a result's verdict is not a function of its leaves'
  verdicts: a failed `NotRule` wraps a child that *passed*, so filtering
  found a passing leaf and reported no failure on a failed run, while a
  passed `OrRule` holding a recovered-from failed branch reported that
  branch as a failure on a passing run. Now forwards per result.
  `RunResult.leaves` was always correct and is unchanged. Reported from
  downstream use of the Dart package; the same defect was present in all
  four SDKs.
- **A composite's sub-rules, a result's children, and an engine's rules
  are copied on construction, not aliased.** A caller that kept the list
  it passed could change a composite's sub-rules — and its verdict —
  after construction, and appending a result to the very list it was
  built from produced a result containing itself, which every traversal
  recursed through. `frozen=True` does not help: it stops reassignment
  of the field, not mutation of the list the field points at.
- **`RulesEngine`'s own views could disagree.** Its name and group
  indexes are snapshots taken in the constructor while its iteration
  list was aliased, so `rule_names` reported what was registered and
  `run_all` iterated whatever the caller's list held by then.

## [0.3.1] - 2026-09-18

### Changed

- Every doc comment and inline comment in the package's own source
  trimmed to state current behavior only -- design rationale,
  alternatives-considered framing, and cross-references to the deeper
  docs for "the full reasoning" cut, not relocated.

## [0.3.0] - 2026-09-18

### Added

- `Rule` is now generic over the context it reads from
  (`Rule[TContext]`), along with `FunctionRule`, `AndRule`, `OrRule`,
  and `RulesEngine`. Erased at runtime. `TContext` is inferred from a
  predicate's own annotation.
- `TContext` exported from the package root.

### Changed

- [`docs/architecture/python.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.3.0/docs/architecture/python.md) gained a "Generic context, concretely"
  section.

## [0.2.9] - 2026-09-17

### Changed

- README formatting: removed a redundant aside about the PyPI/import
  name split from the Install section -- the code sample right below
  it already shows the import directly.

## [0.2.8] - 2026-09-16

### Changed

- **The "Emptiness is not absence" guarantee now also names
  `try_run_named`/`try_run_group`** -- the PyPI landing page previously
  never mentioned either primitive anywhere, unlike the JS/TS and Dart
  package pages, which both cover the equivalent try-prefixed lookup.
  Package identical to `0.2.7` otherwise.

## [0.2.7] - 2026-09-16

### Changed

- **The PyPI landing page's first example now uses a reusable
  `at_least(name, field, floor)` predicate factory** (`eligible` --
  `age_ok`/`score_ok`), matching the shape JS's and Dart's own package
  pages already use, instead of two hand-written predicates with no
  shared abstraction between them.
- **The structural-typing example swaps `OverEighteen`/`age` for
  `IsBusinessHours`/`hour`** -- kept distinct from the main example's
  own `age` field now that both live on the same page.
- **[`docs/quickstart.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.2.7/python/packages/verdict-rules/docs/quickstart.md)'s complete example now nests a composite**
  (`AndRule` containing an `OrRule`, one branch of which is itself a
  further `AndRule`) and demonstrates `run_group` alongside a passing
  and a failing call, rather than repeating the same flat two-rule
  `AndRule` + `run_named` shape the package README's own first example
  already covers.

Package identical to `0.2.6` otherwise.

## [0.2.6] - 2026-09-15

### Changed

- **`keywords` drops `policy-evaluation` and adds `decision`**, now
  `rules-engine`, `rule-evaluation`, `eligibility`, `decision`,
  `decision-engine`, `async`. `policy` names a rule together with what
  happens when it's enforced -- this package only ever evaluates and
  never acts on the result, so a "policy" keyword invited a search for
  something this package doesn't do. `decision` stays: it's this
  package's own output, a judgment reached, not an act of enforcing
  anything. Package identical to `0.2.5` otherwise.

## [0.2.5] - 2026-09-15

### Changed

- **Drops the "Where to go next" row pointing back at the top-level
  `README.md`.** `docs/architecture/` is already linked in the same
  table and already covers "why it's shaped this way," in more depth
  than a narrative pointer would — a second row saying the same thing
  again was dead weight, not a different fact. Package identical to
  `0.2.4` otherwise.

## [0.2.4] - 2026-09-15

### Changed

- **The PyPI landing page gains a "If it has the shape, it is a rule"
  section**, showing a plain class satisfying `Rule` structurally with
  no inheritance and no registration. `package-readmes.md`'s own
  authoring template already named this section for Python's
  `Protocol`, alongside TypeScript's `interface`; every later language's
  README picked it up, but Python's own predates the template and had
  gone without it.
- **Drops the `## Development` section.** It duplicated a subset of
  `CONTRIBUTING.md`'s own Python section on a page a consumer landed on
  to install the package, not to change it — `package-readmes.md` no
  longer mandates this section for any language.
- **Cuts the blockquote to a single fact.** The second sentence pointed
  to the top-level `README.md` while narrating what this file itself
  was for — the document talking about itself, the same failure
  `package-readmes.md` already names for every other doc in this repo.
  That pointer moves to `## Where to go next`'s own first row instead.
  Package identical to `0.2.3` otherwise.

## [0.2.3] - 2026-09-14

### Changed

- **The PyPI landing page's structure now matches the new, shared
  package-README template** ([`docs/maintenance/doc-authoring/package-readmes.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.2.3/docs/maintenance/doc-authoring/package-readmes.md)):
  gains a **"What it guarantees"** section (short-circuiting, vacuous
  truth's polarity, emptiness-vs-absence, opaque `RuleResult.data`,
  zero runtime dependencies) — the one section a skimming reader most
  needed and this page didn't have. Title, blockquote, "Where to go
  next", and "Development" were already the template's own shape;
  written first here, then applied to JS/TS's own README to match.

No code changed; the package itself is identical to `0.2.2`.

## [0.2.2] - 2026-09-14

### Fixed

- Four **"Where to go next"** links in this package's PyPI metadata pointed
  at `docs/architecture.md`, `docs/extension.md`, `docs/maintenance.md`, and
  the old numbered samples path — all moved or renamed by the `docs/`
  restructuring that shipped alongside this release, none of it touching
  this package's own code. They now point at `docs/architecture/`,
  `docs/extending/`, `docs/maintenance/`, and `docs/samples/`.

No code changed; the package itself is identical to `0.2.1`. It is a release
rather than something left for the next one for the same reason `0.2.1`
was: PyPI metadata is immutable per version, so a link can only be
corrected by publishing a new one.

## [0.2.1] - 2026-09-12

### Fixed

- The **Changelog** link in this package's PyPI metadata pointed at a
  repository-root `CHANGELOG.md` that no longer exists — each package now
  keeps its history beside its own manifest. It points at
  [`python/CHANGELOG.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.2.1/python/CHANGELOG.md).

No code changed; the package itself is identical to `0.2.0`. It is a release
rather than something left for the next one because PyPI metadata is immutable
per version, so a link can only be corrected by publishing a new one, and
nothing else was scheduled to carry it.

Versions `0.1.0`, `0.1.1` and `0.2.0` keep the dead link permanently and
cannot be corrected — yanking them would tell installers a release is broken
in order to fix a documentation link. From this version the project page is
right, which is what a reader lands on.

## [0.2.0] - 2026-09-12

- **Added `RulesEngine.try_run_named()` and `try_run_group()`**, which
  return `None` instead of raising when nothing matches. `None` means
  *absent*, never *failed* — a rule that exists and fails is still a
  `RuleResult` with `passed=False`.

  These exist because `0.1.1` made unknown lookups raise, and while that
  is the right default it is not right for every caller. Absence is a
  legitimate, expected state in several real situations — a rule set
  that varies per tenant, an optional group behind a feature flag, a
  name in configuration a deployment has not adopted yet — and what it
  should *mean* differs per consumer. The engine cannot know whether an
  absent group means "no constraint applies" or "the configuration is
  broken", so it hands the decision back rather than guessing.

- **`run_named()` and `run_group()` are unchanged in behaviour**, and are
  now implemented as two-line assertions on top of the `try_` forms.
  There is one lookup path rather than two implementations that could
  drift. Prefer them by default: a `KeyError` in development is a typo
  found in seconds, whereas the same typo behind
  `try_run_group(...) or default_pass` is a rule set that silently
  stopped being enforced.

- [`docs/extension.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.2.0/docs/extension.md) gains **Recipe 6**, working through the four real
  shapes absence takes and why a library default would be wrong for
  three of them.

- The shared fixture now pins both halves for both lookups, so no
  language port can ship the strict form without the lenient one.

## [0.1.1] - 2026-09-12

- **`RulesEngine.run_group()` now raises `KeyError` for an unknown
  group**, matching `run_named()`. It previously returned a `RunResult`
  with zero results and `passed=True`. That path had no valid use: a
  group exists exactly when some rule declares it, so a lookup matching
  nothing always means the group is unknown, never that it is
  legitimately empty — and a misspelled group name silently passing is
  the worst failure mode for an eligibility or access-control caller.
  Released as a patch under the pre-1.0 carve-out documented in
  [`docs/maintenance.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.1.1/docs/maintenance.md).
- **Added `RulesEngine.rule_names` and `RulesEngine.group_names`.**
  Read-only tuples of the registered names, so a caller who cannot know
  in advance whether a name exists can check rather than catch.
- Empty composites are unchanged and deliberately so: `AndRule([])`
  still passes and `OrRule([])` still fails, being the identities of the
  folds they perform. [`docs/architecture.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.1.1/docs/architecture.md) now states the distinction
  as a design position — this package is permissive about emptiness and
  strict about absence.

## [0.1.0] - 2026-09-07

Initial public release.

- Core engine: `Rule` (structural `Protocol`), `FunctionRule`,
  `AndRule`, `OrRule`, `RulesEngine`, `RuleResult`, `RunResult`.
  Sequential (never concurrent) evaluation, real short-circuiting,
  vacuous-truth polarities decided explicitly per composite shape.
- Zero external dependencies; `requires-python = ">=3.10"`.
- Full doc suite ([`docs/architecture.md`](https://github.com/pawan-vyas/verdict-rules/blob/python-v0.1.0/docs/architecture.md), `extension.md`,
  `maintenance.md`, `testing.md`, `future_plan.md`), worked samples
  (`python/docs/samples/`), and a full tested example project
  (`python/examples/graduation_verdict/`, including a 500-case
  differential/chaos test suite against an independent oracle).
- An AI-agent skill (`skills/verdict/`) with the marketplace-vendoring
  model (`.claude-plugin/`, `scripts/{install,build,get}.sh`) for
  following verdict's own conventions when building with or extending
  it, in any harness.
