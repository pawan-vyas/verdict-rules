# Changelog

Release history for the verdict AI-agent skill. Format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

This versions **the guidance**, not any language's API, so it moves on its own
cadence — see `docs/maintenance/releases/verdict-agent-skill.md`. Tagged `skill-vX.Y.Z`.

## [0.9.0] - 2026-12-02

- **The synchronous rule family.** `SKILL.md` states the guarantee — every
  built-in rule and the engine have a `Sync` sibling returning the same
  results directly, a synchronous rule fits any asynchronous composite,
  and an asynchronous rule in a synchronous one is a type error — and when
  to choose the family: every check only reads its context. It names the
  trap this opens: blocking on the asynchronous form (`.Result`,
  `GetAwaiter().GetResult()`, `asyncio.run` per call) instead of building
  the tree from synchronous rules. It states the two-form contract a
  consumer's own synchronous rule owes. Each language's notes carry the
  API and the spelling of that contract.
- **The registry-version example names the current release, 0.4.2.**

## [0.8.2] - 2026-12-02

- **The registry-version example names the current release, 0.4.1.** The 0.4.1 packages evaluate with fewer
  allocations and async layers; the public API, every result and the guidance are unchanged.

## [0.8.1] - 2026-10-17

- **The repository map says where an extending page's language code lives.**
  Each `docs/extending/<name>/` directory holds a language-neutral
  `README.md` and a `<language>.md` per SDK, but the map named only the
  directory, so agents guessed a path, received a 404 and worked from the
  installed types instead. The map now states the layout.
- **A rule shape that stops early points at the public evaluators.**
  `SKILL.md` now says to compose `SequentialEvaluator` (or
  `ShortCircuitEvaluator`) with a stop rule rather than hand-write an
  evaluation loop, which a JS agent without the extending page had done.
- **The JS notes cover a page with no bundler.** Load the global bundle from
  a CDN with the version pinned in the URL and an integrity hash for that
  exact version.
- **The Python notes say to use `dataclasses.asdict` to serialize a
  result**, not a hand-written tree walker.
- **The version-resolution example names the current release tag.**

## [0.8.0] - 2026-10-03

- **Walking a rule tree is documented, and the trap named.** A composite now
  exposes the rules it was built from, before anything is evaluated, under a
  contract separate from `Rule` -- so `SKILL.md` states it as a guarantee and
  each language's notes carry the walk in its own idiom, with the narrowing
  spelling that language uses (`isinstance`, a type guard, `is`, a pattern
  match). The trap is the reason it is written down: a type switch over
  `AndRule`/`OrRule`/`NotRule` silently walks past any other composite,
  including the reader's own, and reports the rules inside it as absent rather
  than failing. The notes say to test for the contract instead.
- **The predicate contract is corrected in every language's notes.** A
  predicate returns a `PredicateOutcome` — `passed` plus an optional
  detail and payload — and the `FunctionRule` wrapping it owns the rule's
  name and builds the `RuleResult`. All four `agent-notes.md` previously
  showed a predicate constructing a `RuleResult` directly, which the
  library rejects; code written from that guidance raised immediately.
  Each language's notes now carry a worked predicate, and `SKILL.md`
  states the contract as a cross-language guarantee.
- **The result-inspection surface is documented.** `subResults`,
  `decidedBy`, and the flattened `leaves`/`failingLeaves` views, in each
  language's own spelling, with the short-circuit caveat beside them: a
  passing `OrRule` has no failing leaves even when an earlier branch
  failed on the way to that pass, and a failed `AndRule` reports the
  failing leaves of the one sub-rule that stopped it -- a single leaf only
  when that sub-rule is itself a leaf. Each language's worked snippet
  reads the whole list rather than indexing the first entry.
  C#'s notes spell `GetLeaves()`/`GetFailingLeaves()`/`GetDecidedBy()`
  as methods, which is that SDK alone.
- **Which views are stored and which are derived is now stated.** A
  result holds its children and the *positions* of the deciding ones;
  everything else is computed on access. Every constructor example
  passes `decidedByIndices` (in each language's spelling) rather than
  child results, and each language's notes name the error type a
  position outside the children raises. Guidance that built a result by
  handing it the deciding children produces code that no longer
  compiles.
- **Serializing a result is documented per language**, including that
  the derived views are absent from the output and that the opaque
  `data` slot is the one part that can fail to encode. Dart's notes
  carry `toJson()`, which that SDK needs and no other does —
  `jsonEncode` cannot encode an arbitrary object.
- **JS's notes state that result instances are frozen**, since
  `readonly` is a compile-time claim erased at runtime.
- **How to resolve which version's documentation to read now covers a
  local pin, not only a registry version.** `SKILL.md` previously gave one
  path: derive a `<language>-v<version>` tag from the installed version. A
  project consuming verdict by local path, project reference or checked-out
  clone has no version to derive from, so an agent following that
  instruction had no documented option left and would either read the
  default branch — the one thing the instruction forbids — or skip the
  deeper documents entirely. That is the mode every current adopter uses.
  Four cases now, branching on what the manifest from Step 1 already said:
  read the files on disk for a local pin (the most reliable case, with no
  resolution step to get wrong), the matching tag for a registry version,
  the same ref for a commit SHA or branch, and read nothing while saying so
  when none of those resolve.
- **Keying an audit trail on a leaf's own rule name** — never a
  composite's, whose name says only that something in the group failed
  and which changes when its children are renamed or reordered — is
  stated in `SKILL.md` and shown per language.
- **`NotRule` is documented**, in every type list, every constructor
  table, and the vacuous-truth guarantee (it wraps one rule, so it has
  no vacuous case).
- **`SKILL.md` no longer implies a composite's children live in a
  result's `data`.** `data` is opaque and carries only what a predicate
  attached; children live in the result's sub-results.
- JS/TS's notes record that `RuleResult`/`RunResult` are classes, so they
  are value imports rather than `import type`, and that a custom
  composite constructs its result rather than spreading one. Dart's drop
  a `const constructors` claim the types no longer have. C#'s drop a
  version-gated parenthetical.
- Every code sample in all four languages was executed against the real
  package before this entry was written.

## [0.7.0] - 2026-10-01

- **New: `references/issue-reporting.md`.** Tells an agent using verdict
  in a real application when and how to report back to
  `pawan-vyas/verdict-rules` instead of silently working around
  something: a genuine verdict-side defect (reproduces without the
  application's own code), or the same workaround for a gap in verdict
  recurring across separate, unrelated projects — evidence worth
  surfacing even though the agent itself never decides whether to act on
  it. Both report shapes share the same redaction rules: no domain
  names, no context values or application data, no logs or stack frames
  beyond verdict's own. Linked from `SKILL.md`'s "If you find something
  worth telling verdict about" section.

## [0.6.2] - 2026-09-18

- **The fetch tier is gone.** `fetch-docs.sh`, its generated
  `fetch-catalog.tsv`, `commands/verdict-fetch-docs.md`,
  `MANIFEST.toml`, and `scripts/skill_manifest.py` are all removed —
  along with the bundled `docs/architecture/` copy `scripts/build.sh`
  used to assemble. Every relative link any of that machinery carried
  was one design assumption (a vendored path resolving the same as its
  source-repo path) away from silently breaking once vendored into a
  real downstream project, which is exactly how this happened in
  practice. In its place, `scripts/generate_repository_map.py` builds
  `references/REPOSITORY-MAP.md` at build time — a one-line-per-entry
  index of what exists in the source repository (design rationale,
  worked samples, extension scenarios), for an agent to fetch itself if
  a task warrants it. Nothing in the shipped skill links to it or to
  anything else outside `references/`; the assembled bundle now
  contains exactly one markdown link in total, an external one in this
  file.
- **Determining the installed version is entirely the agent's own job**
  now, with no shipped script and no canned per-language command
  examples — each `references/<language>/agent-notes.md` states the
  requirement (the actual installed version, not a manifest range)
  without naming a specific command, so an agent reaches for whatever
  tooling actually fits the project in front of it.
- **`SKILL.md` gained a "Step 3 — reach for extending" section** stating
  `Rule`'s structural contract directly, so an agent recognizes when a
  requirement calls for something `FunctionRule`/`AndRule`/`OrRule`
  don't directly cover, rather than force-fitting one of them or
  assuming verdict has no answer. `REPOSITORY-MAP.md` names real, worked
  instances of the same idea.
- **Repository links now name a tag, not a filename list** —
  `SKILL.md`'s "Where to look next" section states the `<language>-v<version>`
  tag convention explicitly, so an agent reads documentation matching
  what a project has installed rather than defaulting to the current
  default branch and describing an API the project does not have.
- **Two real frontmatter/prose leaks of sample-specific vocabulary into
  otherwise domain-agnostic language** were found and fixed in
  `SKILL.md` and the per-language `agent-notes.md` files — phrasing
  that mirrored this repository's own sample directory names rather
  than describing an independently-recognizable general category,
  which works against the library's own stated domain-agnostic ethos.
- **Every language's "Mistakes that show up in generated `<language>`
  specifically" section is removed entirely**, after re-auditing every
  bullet against a stricter bar: specific to this library's own API,
  not generic language trivia a capable model already has; not a
  blanket prohibition that would incorrectly veto a legitimate
  extension pattern; not already stated more generally in `SKILL.md`'s
  own guarantees or visible two sections up in the same file's own "API
  in one screen" block; and warning about a mistake that can actually
  ship silently wrong — not one a compiler or an obvious runtime error
  already surfaces immediately, which an agent resolves from the error
  text alone with no verdict-specific context needed. Applied bullet by
  bullet, nothing survived across all four languages: composite
  concurrency (`asyncio.gather`/`Promise.all`/`Task.WhenAll`/
  `Future.wait`) is now covered once, generally, by `SKILL.md`'s own
  Step 2; context-type homogeneity across a composite's sub-rules is
  now stated once, generally, as its own new Step 2 guarantee, instead
  of a per-language note about which compiler happens to enforce it; a
  predicate returning a bare boolean, a missing `implements`/`: IRule`
  declaration, an inheritance direction, and a missing generic type
  argument are all compiler or runtime errors an agent already resolves
  from the diagnostic text; a nominal-vs-structural-typing explanation
  duplicated what the API block's own inline comment already said; a
  falsy-vs-nullish footgun and a `dynamic`-vs-`object?` typing note were
  general language trivia, not verdict-specific; and a `RuleResult`
  field misattribution and an exception-catching style preference were
  real but ordinary implementation care, not a pattern distinctive to
  generated code. `SKILL.md`'s Step 1 no longer promises this content.
- Each language's own `agent-notes.md` gained a "Which run mode" table
  (one fast pass/fail verdict vs. every rule's own outcome vs. a strict
  vs. non-raising lookup) — the one genuinely load-bearing table that
  used to live only in the now-removed `docs/architecture/` copy.
- **JS/TS's `UnknownLookupError` now appears in that SDK's own "API in
  one screen" block**, with its `kind` (`"rule"`/`"group"`) and `key`
  fields. It is the only custom error type any SDK defines — Python
  raises `KeyError`, Dart throws `ArgumentError`, C# throws
  `KeyNotFoundException`, all built-ins already named inline in their
  own API blocks — and its two discriminating fields were not
  discoverable from anywhere else in the notes, so a consumer catching
  it had no way to tell a missing rule from a missing group without
  parsing the message string. Verified against the real published
  package, not read off the source.
- **Each language's own "Testing what matters" section is removed
  entirely.** Recommending a specific testing methodology (a call log,
  property-based testing, an oracle/differential approach, a named
  example project) is this repository's own opinion about how to test
  well, not an objective fact about the SDK's surface the way the
  rest of `agent-notes.md` is. `references/REPOSITORY-MAP.md` already
  names `docs/testing/` in the source repository as the real checklist,
  so nothing is orphaned — it is simply no longer duplicated, narrowed,
  and re-opinionated inside a file meant to stay a plain reference.
  Each `agent-notes.md` is now exactly three sections: install/import,
  the API in one screen, and which run mode to reach for.
- **Each SDK's trailing prose is folded into its own "API in one screen"
  block.** What was there described the API in sentences — a constructor
  signature, which types are frozen/immutable/plain-interface, that
  `TContext` is inferred from the predicate, that a dict context is no
  less first-class than a typed one, where C#'s `cancellationToken` is
  actually checked — all of it API surface, and all of it shorter as a
  comment or a literal call form beside the thing it describes. Every
  signature was re-verified against real source and, where cheap, run:
  C#'s results are primary-constructor `sealed class`es, Dart's are
  `const` constructors with named parameters, Python's are frozen
  dataclasses, JS/TS's are readonly interfaces built as object literals.
  One claim was overstated and is now scoped: C# checks cancellation
  between rules in every composite and in each engine run that evaluates
  more than one rule — not in the single-rule lookups, where there is
  nothing in between. The four files are now 46 to 62 lines.
- **The C# notes' cancellation and arity statements are corrected against
  `VerdictRules` 0.3.2.** Compressing the prose into the API block meant
  re-verifying it against source, which surfaced a real library bug: an
  already-cancelled token was ignored on every path that did not loop
  over more than one rule. Fixing it (see that package's own changelog)
  also made the two arities one implementation plus a specialization, so
  the note no longer claims the generic forms are an independent
  implementation -- they are now where the behaviour lives, and the
  dict-context forms forward to them.
- Two follow-on cleanups from the above: `SKILL.md`'s own opening
  paragraphs no longer restate the frontmatter description in different
  words, and the three SDKs that restated the new context-homogeneity
  guarantee in their own prose ("every sub-rule must share the same
  `TContext`") no longer do, now that `SKILL.md` states it once for
  every language. JS/TS also lost a pointer to a "mistake below" that
  no longer exists.
- **`install.sh`'s dev-repo layout vendored an incomplete skill** —
  `skills/verdict/`'s own source tree carries only hand-written
  content; the generated `REPOSITORY-MAP.md` is produced by
  `scripts/build.sh` and was never included. `install.sh` now builds
  fresh and vendors from that output instead. Found by vendoring into a
  real downstream project and testing the fetch path end to end, not by
  inspection.
- The `SKILL.md` instructions for identifying a project's language no
  longer name a fixed list of manifest filenames — they point at
  `references/` itself (whichever languages this skill actually ships
  for) rather than an enumerated list that would need editing every
  time a language is added.

## [0.6.1] - 2026-09-18

- **`loyalty-tier-promotion` and `shipping-fee-waiver` samples
  converted to a typed context**, all four languages -- rebalancing
  the samples index away from an unintended dict-context skew (most
  samples were dict-shaped even though a typed context is exactly as
  first-class). `shipping-fee-waiver` showcases a typed context whose
  fields include an injected service dependency, typed as a
  `Protocol`/interface rather than `Any`/`object`/`unknown`.
- **`MANIFEST.toml` compressed 201 → 67 lines**, no data change: a
  `[topics]` table replaces per-topic `[[fetch_group]]` boilerplate, a
  flat `docs` array replaces destination-equals-source one-offs, and a
  `[quickstarts]` table replaces the per-language
  destination-is-always-`<lang>/quickstart.md` case. The file's own
  comments trimmed to the same bar as shipped source.
- **`scripts/fetch-docs.sh` ships as a real executable script**, not a
  prose recipe an agent has to regenerate. Reads a build-time-generated
  `fetch-catalog.tsv` and auto-detects each language's installed
  version itself, so every `references/<language>/agent-notes.md`'s
  "Fetching the deeper documents" section is one line. Supports
  multiple languages in one call for a polyglot monorepo.
- **`SKILL.md`'s "what the engine guarantees" list trimmed**, and its
  sequential-evaluation bullet reworded to scope explicitly to a
  composite's own sub-rule evaluation, not a blanket statement about
  concurrency elsewhere in a codebase.
- **One new eval per language** (`employee-bonus-eligibility`) added
  to test real dict-vs-typed-context adherence; all 23 existing evals
  audited for the same bias and found not to carry it.

## [0.6.0] - 2026-09-17

- **`Rule<TContext>` generics land across all four languages.** Every
  `references/<language>/agent-notes.md` updated: the API-in-one-screen
  block shows the generic signature, and each file's own mistakes
  section covers that language's own generic gotchas (C#'s arity
  coexistence between `IRule`/`IRule<TContext>`, TypeScript's lack of a
  default type parameter, Dart's breaking migration from a bare
  `implements Rule`, Python's erased-at-runtime `Protocol[TContext]`).
- **`MANIFEST.toml` gains two `fetch_group` entries**: the new extending
  scenario `docs/extending/reusing-a-rule-across-contexts/` (the
  `ProjectingRule` adapter for reusing one typed rule across two
  differently-shaped contexts) and the new sample
  `docs/samples/marketplace-eligibility/`.

## [0.5.9] - 2026-09-17

- **Dart's `references/dart/agent-notes.md` install snippet fixed** --
  was a caret-pinned `pubspec.yaml` dependency block (`^0.0.2`, already
  stale by the time this was caught -- Dart had shipped 0.0.3), matching
  a real staleness risk found live in three places this same day. Now
  `dart pub add verdict_rules`, matching pub.dev's own real "Installing"
  tab for this package (checked directly), which resolves to whatever
  is current automatically -- removing the drift risk instead of just
  fixing this one instance of it. Also notes it works unchanged in a
  Flutter project (`flutter pub add verdict_rules` there).

## [0.5.8] - 2026-09-16

- **C# lands as a shipped language.** `references/csharp/agent-notes.md`
  -- install/import, the full API in one screen (including the
  `CancellationToken cancellationToken = default` every async method
  carries, checked between sub-rules by every composite and by
  `RulesEngine`'s own run methods), mistakes specific to C# (forgetting
  `: IRule`, `Task.WhenAll` in a composite, catching
  `KeyNotFoundException` where `RuleNames`/`GroupNames` should be
  reached for instead, an already-`Func<...>`-typed value not
  implicitly converting to `RulePredicate`, a method group or lambda
  missing the trailing `CancellationToken` parameter needed to satisfy
  `RulePredicate`'s arity), testing checklist, and the fetch recipe.
  `MANIFEST.toml` gains `"csharp"` in `languages` (every existing
  `fetch_group` topic becomes fetchable for C# now that its own
  `<topic>/csharp.md` exists for every topic except the Python-only
  `graduation-requirement-verdict` sample) and C#'s own quickstart
  `[[fetch]]` entry.

## [0.5.7] - 2026-09-16

- **`MANIFEST.toml` gains two `fetch_group` entries**, for two new
  sample scenarios demonstrating UI-side capability --
  `docs/samples/signup-form-readiness/` (an `AndRule` gating a form's
  submit control, re-evaluated live) and
  `docs/samples/premium-upsell-panel/` (an `OrRule` gating a UI panel,
  with a genuinely async branch and a visible short-circuit saving).
  Both are JS/TS and Dart only today -- the same "an unresolved fetch
  404s, expected, not an error" handling as any other per-language
  gap, no special-case needed.

## [0.5.6] - 2026-09-15

- **Dart lands as a shipped language.** `references/dart/agent-notes.md`
  -- install/import, the full API in one screen, mistakes specific to
  Dart (forgetting `implements Rule`, `Future.wait` in a composite,
  `RuleResult.detail` being a non-nullable `String`, `ArgumentError`'s
  genericity compared to JS's `UnknownLookupError` or Python's
  `KeyError`), testing checklist, and the fetch recipe. `MANIFEST.toml`
  gains `"dart"` in `languages` (every existing `fetch_group` topic
  becomes fetchable for Dart once its own `<topic>/dart.md` exists --
  none do yet) and Dart's own quickstart `[[fetch]]` entry.

## [0.5.5] - 2026-09-15

- **`MANIFEST.toml`'s fetch tier no longer hand-duplicates one row per
  language per topic.** Every topic that fetches a spec plus each
  language's own implementation (testing, every extending scenario,
  every sample) is now a single `[[fetch_group]]` — a `readme` and a
  `{lang}`-templated `pattern` — expanded against a new top-level
  `languages` list. A language with no file for a given topic yet is
  skipped rather than erroring, so a topic doesn't have to land in
  every language at once. Shipping a new language now means adding it
  to `languages` once, not editing all fourteen topic blocks — the
  file that used to grow by two lines per language per topic (a shared
  file every language's own branch had to write new rows into, the
  exact shape that caused two real rebase conflicts already this
  project) now grows by one line, total, per language. Nothing an
  agent fetches changed: `scripts/skill_manifest.py`'s `rows("fetch",
  ...)` returns the identical (source, destination) pairs as before,
  confirmed by diffing its output against the pre-change manifest.
- **`commands/verdict-fetch-docs.md` now describes both manifest
  shapes.** It previously told an agent to fetch each `[[fetch]]`
  entry only — since the shipped `MANIFEST.toml` is read directly by a
  consumer's own agent, not through this repository's Python parser,
  an agent following the old instructions literally would have
  silently skipped every `[[fetch_group]]` topic once this schema
  shipped. Fixed before it ever shipped that way.
- `references/python/agent-notes.md` and `references/js/agent-notes.md`
  updated to match: the manifest holds two entry shapes now, one
  needing `{lang}` substitution before fetching.

## [0.5.4] - 2026-09-15

- **`references/python/agent-notes.md`'s testing section names
  property-based and oracle/differential testing**, matching the fix
  already made to the JS/TS reference — Python's own file had the
  identical gap, since both predate the pattern being named at all.
  Points at `python/examples/graduation_verdict/` as the real, shipped
  instance.

## [0.5.3] - 2026-09-15

- **`references/js/agent-notes.md`'s testing section names property-based
  and oracle/differential testing** for a rule set built from stored
  configuration at runtime, alongside the contracts it already named
  (short-circuit proofs, vacuous-truth polarities, the present-but-failing
  fallback case). Found via a real eval run: an agent satisfied every
  contract already named here but reached for one more hand-picked
  fixture instead of systematic coverage for the one dimension this
  section didn't name — the guidance existed already, but only in
  fetch-tier docs an agent correctly won't fetch before a real release
  tag exists.

## [0.5.2] - 2026-09-15

> **No `skill-v0.5.2` tag exists, and that is correct.** The bump to `0.5.2`
> was superseded by the bump to `0.5.3` before the release workflow next ran,
> so everything below shipped inside `skill-v0.5.3` -- the commit that set
> `0.5.2` is first contained by that tag. The entry is kept rather than folded
> in, because `0.5.2` really was the manifest version for a while.

- **The skill routes to JS/TS for the first time.** Adds
  `references/js/agent-notes.md`, matching Python's own depth: install
  and import, the full API on one screen, mistakes specific to
  generated JS/TS code (`Promise.all` in a composite, `||`'s
  falsy-coercion footgun where Python's `or` was saved by its result
  types happening to be truthy but this one is not, catching
  `UnknownLookupError` where `ruleNames`/`groupNames` should be reached
  for instead), and the testing checklist.
- Documents that a language's evals can run before that language's own
  first registry publish, and how the fixture manifest's pinned version
  is meant to be read in that case (`evals/README.md`).
- **JS/TS gets its own concrete architecture and testing docs**:
  `docs/architecture/js.md` ships automatically (the whole directory is
  bundled) and `docs/testing/js.md` is a new fetch-tier row, both at
  the same depth as Python's own. `references/js/agent-notes.md`
  corrected: it claimed `docs/extension.md` was bundled already, which
  was true when first written but not after this session's `docs/extending/`
  split moved it to fetch-tier.
- **JS/TS gets its own quickstart**,
  `js/packages/verdict-rules/docs/quickstart.md`, a new fetch-tier row
  matching Python's own. `references/js/agent-notes.md`'s own fetch
  recipe updated to match — it previously said this language had no
  quickstart or samples yet, which had already stopped being true
  earlier in this same entry.

## [0.5.1] - 2026-09-15

No guidance changed.

- **`plugin.json`'s and `marketplace.json`'s own descriptions drop "only
  Python ships today."** The clause was correct when written and would
  have gone stale the moment a second language actually shipped, on a
  page neither file can retroactively edit once a marketplace caches
  it. "Polyglot design" alone states the fact that stays true regardless
  of which languages exist yet.

## [0.5.0] - 2026-09-13

- **`docs/architecture.md` (bundled) is now `docs/architecture/`, a
  directory: `README.md` carries the shared, language-agnostic design;
  each language gets its own concrete file alongside it (`python.md`
  today). The manifest's bundled entry copies the whole directory, so a
  future language's own file ships automatically with no manifest edit.
  `SKILL.md`'s routing table points at the new path.
- **Sample docs are now one directory per scenario**,
  `docs/samples/<scenario>/README.md` (the language-agnostic spec) plus
  `<language>.md` (that language's implementation) alongside it — no
  numbering, no per-language samples directory scattered inside that
  language's own package tree. All 7 scenarios now have a spec, read
  once and implemented per language. The manifest's fetch tier was
  rewritten to match: each scenario fetches its spec and Python
  implementation as a pair, preserving the directory shape so the
  implementation doc's own same-directory link to its spec still
  resolves once fetched.
- **`graduation_verdict`'s docs were untangled from being partly
  Python-only.** Its language-agnostic design now lives at
  `docs/samples/graduation-requirement-verdict/`, same as every other
  scenario; its data contract stays at `fixtures/graduation_verdict/`,
  now with the "how to extend the curriculum" guidance folded in. The
  Python implementation's own code and operational testing doc stay in
  `python/examples/graduation_verdict/`, unmoved — only the docs that
  were duplicating the spec moved out. A new
  `docs/maintenance/adding-a-fixture.md` documents this shape for a
  future cross-language fixture, not shipped (maintainer document).
- **`docs/maintenance.md` (never shipped) is now `docs/maintenance/`**,
  split into one focused, keyword-named file per concern, plus a
  `releases/` directory following the same shared-plus-per-target
  pattern as the architecture split. Not bundled or fetched — this
  entry exists because `extension.md`'s and `architecture/README.md`'s
  own links into it changed shape.
- **`docs/extension.md` (bundled) is now `docs/extending/`**, one
  directory per extension scenario ("recipes" renamed to "scenarios"
  throughout), each with a language-agnostic spec (`README.md`) and,
  where one exists, a concrete per-language file (`python.md` today) —
  the same shape as the samples split above. No longer bundled: seven
  scenarios is too much to ship on every install, so the manifest's
  single bundled entry became one fetch-tier pair per scenario,
  preserving the directory shape the same way the samples entries do.
  `SKILL.md`'s routing and its predicate-isolation example both point
  at the new paths.
- **Every `docs/extending/` and `docs/samples/` fetch entry's
  destination now mirrors its source path**, landing at
  `references/docs/extending/...` and `references/docs/samples/...`
  instead of a `references/python/...` alias — these are
  language-agnostic docs, the same status `docs/testing.md` already
  had, so they get the same treatment: one destination, read by every
  language's agent, with no second entry needed when a new language
  ships. Only a destination whose *source* is itself language-specific
  (the quickstart, the example project) still aliases to a shorter
  `references/python/...` path.
- **`docs/testing.md` is now `docs/testing/`**, the last doc still
  bundling one language's specifics into an otherwise-shared file:
  `README.md` carries the seven testing contracts and the checklist,
  generically; `python.md` carries the current coverage snapshot, the
  concrete file layout, and a table naming which test proves which
  contract. The manifest's single fetch entry becomes a pair, both
  destinations mirroring their source paths per the rule above.

## [0.4.0] - 2026-09-13

- **`extension.md`'s Recipe 4 now names the testing bar explicitly.**
  "As the rule set grows more varied, testing needs to scale with it —
  property-based or oracle/differential testing over a wide space, not
  hand-picked fixtures one at a time." This is bundled-tier, so it ships
  regardless of a consumer's own release-tag state — `testing.md`, which
  carries the same guidance in full depth, is fetch-tier and can be
  unreachable before a language's own first tag exists.
- **The manifest is now `MANIFEST.toml`**, not a hand-rolled
  tab-separated file. Same two tiers, same fields, machine-parsable
  without a custom parser — read via stdlib `tomllib` (Python 3.11+),
  through one shared module (`scripts/skill_manifest.py`) instead of two
  independent hand-rolled readers. No content moved; nothing a consumer
  reads changed shape.

## [0.3.4] - 2026-09-13

No guidance changed.

- **`.claude-plugin/marketplace.json`'s own `description` corrected to
  plain ASCII** — the same em-dash the 0.3.3 fix missed, sitting in a
  second file that duplicates part of `plugin.json`'s own description.

## [0.3.3] - 2026-09-13

No guidance changed.

- **`description` field corrected to plain ASCII** — it carried a
  JSON-escaped em-dash (`—`) in two places. Every conformant parser
  reads it identically either way; corrected for readability of the raw
  file, not for behavior.

## [0.3.2] - 2026-09-13

No guidance changed.

- **`MANIFEST`'s fetch-tier source paths and the curl recipe in
  `references/python/agent-notes.md`** now point at
  `python/packages/verdict-rules/docs/...`, matching the Python
  distribution-root restructure. Both previously pointed at
  `python/docs/...`.

## [0.3.1] - 2026-09-13

- **States plainly, for the first time, that a predicate's own exception
  is never caught** — unchanged behavior, newly documented. Added to
  Step 2's list alongside sequential evaluation, vacuous-truth polarity,
  emptiness-vs-absence, and result opacity — the same kind of fact that
  produces silently-wrong code if assumed otherwise, since "engine" invites
  the opposite assumption from what this package actually does.
- **`extension.md` gains Recipe 7**, the wrapper that isolates one flaky
  predicate's exception from the rest of a run without changing anything
  about how the engine itself behaves — bundled automatically, no
  MANIFEST change needed.

## [0.3.0] - 2026-09-12

Re-architected so the skill carries the engine's own documentation rather
than restating it, and so adding a language touches nothing shared.

- **The reference files are now the repository's own documents.**
  `architecture.md` and `extension.md` are copied verbatim into the
  bundle by `scripts/build.sh`, from a hand-authored `MANIFEST`. Six
  hand-written files per language become one. They previously restated
  the same facts in compressed form, which is why they went stale twice —
  once when `run_group` changed, once when `try_run_*` was added.
- **`SKILL.md` names no language.** It routes to
  `references/<language>/agent-notes.md`, so each language owns one
  directory and a new SDK is purely additive. Its description no longer
  says "if/elif", which was Python syntax in a polyglot skill.
- **Deeper material is fetched on demand**, pinned to the version the
  consuming project actually has installed — the testing guide, the
  quickstart, the samples and the worked example. A `/verdict-fetch-docs`
  command does it where a harness has commands; `agent-notes.md` carries
  the equivalent recipe where it does not. Fetching from the default
  branch is explicitly refused: documentation for a version a project
  does not have is worse than none.
- **`when-to-extend-the-core.md` is gone.** It duplicated
  `docs/future_plan.md` almost verbatim, and was maintainer guidance
  living in a consumer artifact — which is why maintainer-facing edits
  kept forcing skill releases consumers gained nothing from.
- `scripts/check_skill_bundle.py` validates the assembled bundle: that
  `SKILL.md` routes to nothing the manifest omits, and that links
  between bundled documents resolve where the manifest put them.

Hand-written skill content drops from 788 lines to 248.

## [0.2.1] - 2026-09-12

- **`testing-patterns.md` now asks for the whole fallback matrix**, not
  just the absent case. Testing `try_run_group` only against a missing
  group looks complete and is not: the dangerous case is a *present*
  group wrongly returning `None`, which makes a caller's default fire
  and approve something that actually failed.
- **`gotchas.md` gains the Python-specific `or` footgun.** Other
  languages write this with `??`, which fires only on null; Python's
  `or` fires on any falsy value. It works here only because the result
  types are always truthy — a property of this library rather than of
  the pattern — so the explicit `if x is not None` form is what the
  skill now recommends.

## [0.2.0] - 2026-09-12

- Documents `try_run_named`/`try_run_group` in `core-concepts.md`, and
  the framing that matters: they are the primitives, and the raising
  forms are assertions on top.
- `gotchas.md` now warns against reaching for the `try_` forms to avoid
  thinking about absence, which is the way they will be misused.
- `testing-patterns.md` asks for both halves to be tested, and for
  `None` to be distinguished from `passed=False`.

## [0.1.1] - 2026-09-12

The AI-agent skill under `skills/verdict/`, which versions independently
of any language SDK — see `docs/maintenance.md`.

- **Corrected the account of unknown-group behaviour**, which
  `python-v0.1.1` changed. Three reference files stated the old
  behaviour: `core-concepts.md` as API reference,
  `gotchas.md` as a named pitfall, and `testing-patterns.md` as
  something to write a test for. An agent following any of them would
  have produced code expecting a vacuous pass where a `KeyError` is now
  raised.
- **Added the emptiness-versus-absence distinction** to `gotchas.md` as
  its own section, since it is the reasoning behind the change rather
  than a detail of it: an empty composite folds to its identity because
  the caller handed over a set, while an unknown lookup raises because a
  group exists only when some rule declares it. `testing-patterns.md`
  now asks for both to be tested separately.
- **Documented `RulesEngine.rule_names` and `group_names`** in
  `core-concepts.md`, without which an agent has no way to know that
  checking before calling is an option.

No change to `SKILL.md` itself or to the workflow it describes.
