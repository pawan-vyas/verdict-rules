<!-- Title: Verdict Architecture -->
# Verdict — Architecture

> Why `verdict` is shaped the way it is, and the behavior a caller can
> rely on that isn't obvious from the API surface alone — independent of
> any specific consumer's domain or any one language's type system.
> [`../../README.md`](../../README.md) is the narrative overview; that
> language's own quickstart is the core concepts and one worked example.
> The concrete realization in a real type system, with real method
> names, is that language's own file in this directory.

## Design philosophy

Three responsibilities, kept separate on purpose:

- **What a rule *is*** — a structural interface any object can satisfy
  without inheriting from anything, plus a small set of concrete shapes
  every SDK ships: a plain-predicate wrapper, the AND/OR composites, and
  a negation wrapper (`NotRule`) built on the same interface rather than
  as a special case.
- **How a set of rules gets *run*** — one engine type, holding rules by
  name and by group, with a small, closed set of run modes.
- **What evaluation *produces*** — a plain, immutable result shape,
  never a bare boolean, so *why* is always available next to *whether*.

**Structural typing over nominal typing** is the reason the
plain-predicate rule shape can exist at all: it's not a special case the
engine recognizes, it's an ordinary rule that happens to delegate to a
function. A custom rule implementation in any language never needs to
import from this package or inherit from anything it provides — it only
needs to expose the same shape (a name, a group, an evaluation
operation) that every built-in rule already does. Each language's own
file in this directory covers how that language expresses it (Python's
`Protocol`, for instance) and what the decision costs a language
without structural typing at all.

Zero external dependencies and no knowledge of any specific domain
(rate limiting, validation, feature flags, ...) are both load-bearing,
not incidental — see the top-level [`../../README.md`](../../README.md)
for the reasoning.

## Type structure

The four built-in rule shapes and the engine relate to each other the
same way in every language, independent of how each one's type system
expresses it — each language's own file in this directory has the
concrete diagram in that language's own type syntax. The relationships
that matter, and why:

> **Design Rationale**:
>
> 1. **The two composites realize the same interface they aggregate** —
>    the classic Composite pattern shape. This is what makes arbitrarily
>    deep nesting free: an AND composite can hold another AND (or OR, or
>    a plain rule) as one of its own sub-rules with no special-casing
>    anywhere, since from the outside a composite rule is
>    indistinguishable from a plain one.
> 2. **Aggregation, not composition, for sub-rules**: a rule instance's
>    lifecycle isn't owned by any one composite that references it — the
>    same plain-predicate rule could legitimately be reused inside two
>    different composites, since rules are stateless wrappers around a
>    predicate.
> 3. **The engine depends on its result types rather than holding
>    them** — it produces fresh instances per call, never retains one
>    between calls. There's no cache, no evaluation history; every run
>    call is a clean, independent evaluation against whatever context
>    it's given.
> 4. **A run's results never flatten a composite's own sub-results into
>    the outer list** — a short-circuited composite still contributes
>    exactly one result to the outer run; its sub-rules' individual
>    outcomes live nested inside that one result's own `sub_results`.
>    Walking a run's results always gives one entry per *top-level* rule
>    the engine was configured with, regardless of how deep any
>    individual rule's own internal composition goes. See "Inspecting a
>    composite's own decision" below for how to walk that nesting.
> 5. **`AndRule`/`OrRule` are built on a shared, composable evaluator**,
>    not a hand-rolled loop each — a composite delegates "evaluate this
>    list sequentially, stop when a decider says so" to a reusable piece,
>    rather than reimplementing sequencing and short-circuiting per
>    composite type. The payoff: a custom composite can compose the same
>    primitive directly instead of hand-rolling its own loop — see
>    [`../extending/new-rule-shape/`](../extending/new-rule-shape/README.md).
> 6. **A composite's parts are readable, under a contract separate from
>    `Rule`** — a composite satisfies both, a leaf only `Rule`, so "is this
>    structure or a terminal check" is answerable without naming a concrete
>    type. The separation is the design: putting the parts on a contract
>    rather than on the three built-in types means one walk reaches a
>    composite this package never defined, including a consumer's own. A
>    switch over `AndRule`/`OrRule`/`NotRule` instead falls through to the
>    leaf case on a fourth kind and reports the rules inside it as *absent*
>    — wrong, and silent. This is the same reason nothing in this package
>    dispatches on a concrete rule type either. The member is uniform, so a
>    negation reports a one-element list rather than a differently-named
>    single rule, and a vacuous composite reports an empty one. It describes
>    what was *built*; (4)'s sub-results describe what *ran*, and the two
>    differ exactly because a composite short-circuits. See
>    [`../extending/walking-a-rule-tree/`](../extending/walking-a-rule-tree/README.md).

### Generic context

`Rule` is generic over the context it reads from (`TContext`) in every
language, added on top of the type structure above without changing
any of it — `FunctionRule`, `AndRule`, `OrRule`, and `RulesEngine` are
each generic the same way. Each language's own mechanics differ
genuinely (arity-coexisting interfaces in C#, no default type parameter
in TypeScript, erased-at-runtime `Protocol[TContext]` in Python, one
real breaking migration in Dart) — see that language's own file in this
directory for the concrete realization — but the design decisions below
are identical everywhere:

- **Dict-context stays first-class, permanently — never an "escape
  hatch."** A rule meant to be reused across genuinely different
  aggregate shapes (a fact whose nesting path differs between a
  checkout flow and an onboarding flow, say) is naturally served by an
  untyped context; a strictly-typed rule would need an explicit
  projecting adapter at every reuse site instead — see
  [`../extending/reusing-a-rule-across-contexts/README.md`](../extending/reusing-a-rule-across-contexts/README.md).
- **A composite requires every sub-rule to share the exact same
  `TContext`.** This is the real guarantee typing the leaf buys over
  dict-context: two rules secretly expecting different shapes of an
  untyped context can be combined today and only fail at runtime on a
  missing field; once `TContext` is a concrete type, that mismatch is
  caught before the composite ever runs.
- **`RuleResult`/`RunResult` stay non-generic.** Context is input, read
  at every predicate call site; a result's data payload is output,
  written once and already documented as opaque. A composite's own data
  already holds a list of sub-results, each potentially carrying an
  unrelated domain object in its own data — genericizing that field
  would force every rule that might ever compose under one `AndRule` to
  share a single data type, which real, already-shipped code
  contradicts (see
  [`../extending/domain-adapter-module/`](../extending/domain-adapter-module/README.md)).
- **The registry/catalog boundary — a fully heterogeneous, runtime-
  string-keyed set of independently-typed rules looked up by name — is
  explicitly out of scope for typing.** No generics design in any
  language makes that lookup fully static, because the type information
  doesn't exist until the name is read. `RulesEngine<TContext>` serves
  the cohesive, single-context case; a plain, untyped `RulesEngine`
  remains the answer for a genuinely heterogeneous catalog.

## Execution model: sequential, not concurrent

Composites evaluate their sub-rules one at a time, in the order given —
never scheduling them concurrently. This is a deliberate choice, not an
oversight:

- **Short-circuiting only means something if later work never starts.**
  Concurrent evaluation would already have kicked off every sub-rule's
  work before the first result comes back, defeating the entire point of
  an AND composite stopping at the first failure (or an OR at the first
  pass) — a rule whose predicate has a real side effect (a DB write, an
  external call) would still have fired even though its outcome could
  no longer change the composite's own result. Each language's own file
  in this directory names the specific concurrency primitive that looks
  tempting there and why reaching for it breaks the guarantee.
- **Evaluation order is a real part of the contract**, not an
  implementation detail — a caller ordering rules cheapest-first can
  rely on that ordering being honored exactly, not raced.

```mermaid
sequenceDiagram
    participant Caller as 📞 Caller
    participant Comp as 🔀 AndRule
    participant R1 as ✅ under_daily_limit
    participant R2 as ❌ account_in_good_standing
    participant R3 as ⏭️ a_third_rule

    Caller->>Comp: evaluate(context)
    Comp->>R1: evaluate(context)
    R1-->>Comp: RuleResult(passed=True)
    Comp->>R2: evaluate(context)
    R2-->>Comp: RuleResult(passed=False)
    Note over Comp,R3: Short-circuits here — R3.evaluate()<br/>is never called at all
    Comp-->>Caller: RuleResult(passed=False,<br/>sub_results=[R1's result, R2's result],<br/>decided_by=[R2's result])
```

> **Key Steps**:
>
> 1. **`R1` passes, evaluation continues**: an AND composite only stops
>    on a *failure*, so a passing sub-rule just moves on to the next one
>    in order.
> 2. **`R2` fails, the composite stops immediately**: the loop returns
>    as soon as it sees a failure — `R3` is never invoked, has no
>    observable effect on this evaluation at all.
> 3. **The composite's own result carries only what actually ran**: its
>    `sub_results` holds two entries, not three, since `R3` never
>    contributed one. A caller inspecting that list sees an honest record
>    of what was actually evaluated, not a placeholder for skipped rules.
> 4. **`decided_by` names only `R2`, not both `R1` and `R2`** — `R1`'s
>    pass is part of what ran, but it isn't *why* the composite failed.
>    See "Inspecting a composite's own decision" below for the
>    distinction this draws on.
>
> **An OR composite is the exact mirror**: stops at the first *pass*
> instead of the first *failure*, otherwise identical in shape.

The engine's own run-everything and run-by-group modes are different on
purpose: they evaluate every rule unconditionally, with no
short-circuiting at all — see the next section for why.

## Synchronous rules

Every evaluation above is asynchronous: a predicate returns a task,
promise, future or coroutine, and so does every rule and composite above
it. A predicate that only reads its context pays for that on every call,
and a caller with no event loop cannot get a result without blocking.
Every SDK therefore ships a second, **synchronous family** beside the
first, added without changing any existing signature (the decision and
its alternatives are in
[`../design/0001-synchronous-predicates.md`](../design/0001-synchronous-predicates.md)):

| Asynchronous | Synchronous sibling |
| --- | --- |
| The rule contract | A synchronous rule contract that **extends** it, adding one synchronous evaluate member |
| The predicate type | A synchronous predicate type: context in, outcome out, nothing to wait for |
| The plain-predicate rule, `AndRule`, `OrRule`, `NotRule` | `SyncFunctionRule`, `SyncAndRule`, `SyncOrRule`, `SyncNotRule` |
| Each evaluator's evaluate | A synchronous evaluate member on the same evaluator |
| The engine and its three run modes | `SyncRulesEngine`, the same three modes, synchronously |

```mermaid
graph LR
    SyncLeaf["⚡ A synchronous rule"]
    AsyncLeaf["⏳ An asynchronous rule"]
    AsyncTree[["🔀 Asynchronous composite,<br/>evaluator or engine"]]
    SyncTree[["⚡ Synchronous composite,<br/>evaluator member or engine"]]

    %% Link 0: SyncLeaf -> AsyncTree
    SyncLeaf -->|"[1]<br/>fits: it is also a rule"| AsyncTree
    %% Link 1: AsyncLeaf -> AsyncTree
    AsyncLeaf -->|"[2]<br/>fits, as today"| AsyncTree
    %% Link 2: SyncLeaf -> SyncTree
    SyncLeaf -->|"[3]<br/>fits"| SyncTree
    %% Link 3: AsyncLeaf -> SyncTree
    AsyncLeaf -->|"[4]<br/>does not type-check"| SyncTree

    style SyncLeaf fill:#51CF66,stroke:#37B24D,stroke-width:2px,color:#000
    style AsyncLeaf fill:#D0D0D0,stroke:#909090,stroke-width:2px,color:#000
    style AsyncTree fill:#B47EFF,stroke:#9654E8,stroke-width:2px,color:#000
    style SyncTree fill:#51CF66,stroke:#37B24D,stroke-width:2px,color:#000

    %% Link Index:
    %% 0: a synchronous rule is also a rule, so every asynchronous composite accepts it
    %% 1: an asynchronous rule fits an asynchronous tree, unchanged
    %% 2: a synchronous tree accepts synchronous rules
    %% 3: an asynchronous rule in a synchronous tree is rejected by the type checker
    linkStyle 0 stroke:#C9B3FF,stroke-width:2px
    linkStyle 1 stroke:#E0E0E0,stroke-width:2px
    linkStyle 2 stroke:#8CE99A,stroke-width:2px
    linkStyle 3 stroke:#FF8787,stroke-width:2px
```

> **Reading the Diagram**:
>
> 1. **A synchronous rule is also a rule.** Its asynchronous evaluate
>    returns its synchronous result as an already-completed task, so any
>    existing composite, evaluator or engine accepts it unchanged.
> 2. **An asynchronous rule keeps working everywhere it worked before.**
> 3. **A synchronous tree accepts synchronous rules only**, so its result
>    can be returned directly, never pending.
> 4. **The reverse is a type error, not a run-time check.** A synchronous
>    composite, evaluator member or engine accepts only the synchronous
>    contract, so a tree that could be pending does not compile (C#,
>    Dart) or type-check (TypeScript, Python under pyright). JavaScript
>    and Python can run without a checker, so their synchronous composites,
>    evaluator members and engines also throw a `TypeError` at
>    construction or at the call, before any rule runs.

**Same results, by construction.** For the same rules and context, the
synchronous form returns a result equal field by field — verdict,
detail, data, sub-results, deciding positions — to the asynchronous form
of the same tree, and to the asynchronous composites over the same
leaves. Each evaluator keeps one step decider and one result builder;
only the loop that drives them exists twice, so order, short-circuiting
and the vacuous result cannot drift between the two forms. Each SDK pins
this with a differential suite over every combination of leaf outcomes,
and runs both shared fixtures a second time through a synchronous build.

**Errors.** A predicate that throws makes the synchronous form throw that
exception at the call, unwrapped. The asynchronous form of a synchronous
rule never throws at the call: the exception surfaces as a faulted task,
rejected promise, failed future or raising coroutine, exactly as a
plain-predicate rule's does. C#'s synchronous forms take no cancellation
token; the asynchronous form of a synchronous rule checks its token once,
before it evaluates.

**A consumer's own synchronous rule** owes the same two-form contract:
both forms return equal results, and the asynchronous form never throws
at the call. See
[`../extending/synchronous-rules/`](../extending/synchronous-rules/README.md).

## Inspecting a composite's own decision

A composite's result carries three different, independent answers to
three different questions — conflating them is the most common mistake
when walking a result tree:

| Field/operation | Answers | Shape |
| --- | --- | --- |
| `sub_results` | What actually ran, in evaluation order | One level — this result's immediate children only |
| `decided_by` | Which of those children *explain this result's own verdict* | One level, a subset of `sub_results` |
| `leaves` / `failing_leaves` | The terminal checks at the bottom of the whole tree | Fully recursive — flattens every nesting level |

**Only `sub_results` is stored; the other two are derived.** A result holds
its children and the *positions* of the deciding ones
(`decided_by_indices`), and computes everything else on access. This is what
makes a result serializable, and both derivations would otherwise break it:
a leaf's own leaves list is itself, so storing it puts the result inside the
result; and storing the deciding children as results rather than positions
makes the object graph a DAG, which every tree-shaped encoder expands once
per path — doubling the output at every nesting level. Storing one tree and
deriving the rest leaves nothing for the two views to disagree with either.

**`sub_results` is exactly what ran, never padded, never flattened.** A
short-circuited `AndRule` or `OrRule`'s `sub_results` holds only the
sub-rules actually evaluated before stopping — the diagram above shows
two entries, not three, because `R3` never ran. An empty `sub_results`
*is* the leaf signal, structurally: there is no separate "is this a
leaf" flag to check or forget to set.

**`decided_by` is narrower: which of those sub-results is the reason
for the verdict, not everything that happened to run.** For a
short-circuited composite, that's normally just the one sub-result that
triggered the stop — `R2` in the diagram above, not `R1` and `R2`
together, even though both are in `sub_results`. When a composite
genuinely has to evaluate every sub-rule to reach its verdict (an
`AndRule` where everything passes, an `OrRule` where everything fails),
`decided_by` is all of `sub_results` — there's no single sub-result to
point to instead. `NotRule`'s `decided_by` is always its one wrapped
result, in both directions: a failing `NotRule` failed *because* its
inner rule passed, which is a real, correct answer to "why," not an
inconsistency with the short-circuit case.

A short-circuited composite deciding on its own *last* sub-rule and a
composite that genuinely had to evaluate every sub-rule to reach a
verdict can look identical by count alone — both have `decided_by`
covering every entry in `sub_results`. Each language's own evaluator
resolves this using *which condition* actually stopped evaluation, not
just how many sub-results exist — see that language's own file in this
directory for the concrete mechanism.

**`leaves`/`failing_leaves` answer a different, recursive question**:
not "what explains this one result," but "what are the terminal checks,
arbitrarily deep, that this whole tree bottoms out in." Two independent
recursions, not one filtered by the other:

- `leaves` is every result with no `sub_results` of its own, found by
  walking all the way down. For a plain leaf result, that's itself.
- `failing_leaves` is the terminal checks that explain a *failure*,
  specifically. A passed result always contributes none, even past an
  earlier short-circuited branch that itself failed along the way — an
  `OrRule` whose first branch failed before its second one passed
  reports no failing leaves at all, correctly, because the rule passed.
  A failed result with no failing children is itself the leaf — this is
  what keeps a failed `NotRule` correct without it having to misrepresent
  its own structure: its one child *passed*, so recursing would find no
  failures underneath it, and the flattened list still needs exactly one
  entry — the `NotRule`'s own result.

**Building a composite from these primitives directly** — rather than
only using the built-in `AndRule`/`OrRule` — is covered in
[`../extending/new-rule-shape/`](../extending/new-rule-shape/README.md).

## Three ways to run rules, and when each is the right one

Every SDK exposes the same three conceptual modes, under whichever
naming convention that language's own ecosystem expects — each
language's own file in this directory has the concrete method names:

| Mode | Short-circuits? | Use when |
| --- | --- | --- |
| A composite's own evaluate | Yes | One fast, efficient verdict — the common case for "is this allowed?" |
| Run everything the engine holds | No | A full diagnostic picture — every rule's own pass/fail, useful for a status page or an audit trail, not just a single yes/no |
| Look up one rule, or one named group — **strict form** | No (single rule: N/A) | You already know the key exists; absence would be a bug you want raised immediately |
| Look up one rule, or one named group — **non-raising form** | No (single rule: N/A) | Absence is expected, and your own domain — not the engine — decides what it means |

Whether a key can legitimately be absent is a fact about the **caller's
own data**, not about the engine, so it is answered by choosing between
the last two rows rather than by configuring one method.

```mermaid
graph TB
    Need{"🔀 What do you need?"}
    UseComposite("✅ A composite's own<br/>evaluate")
    UseRunAll("✅ Run everything<br/>the engine holds")
    ByKey["🔑 Looked up by name or group label"]
    Absent{"❓ Can that key<br/>legitimately be absent?"}
    UseStrict("✅ The strict form —<br/>raises on a miss")
    UseTry("✅ The non-raising form —<br/>reports absence instead")

    %% Link 0: Need -> UseComposite
    Need -->|"[1]<br/>fastest possible verdict"| UseComposite
    %% Link 1: Need -> UseRunAll
    Need -->|"[2]<br/>full diagnostic picture"| UseRunAll
    %% Link 2: Need -> ByKey
    Need -->|"[3]<br/>one rule, or a named subset"| ByKey
    %% Link 3: ByKey -> Absent
    ByKey -->|"[4]<br/>then one more question"| Absent
    %% Link 4: Absent -> UseStrict
    Absent -->|"[5]<br/>No — a miss is a bug"| UseStrict
    %% Link 5: Absent -> UseTry
    Absent -->|"[6]<br/>Yes — my domain decides"| UseTry

    style Need fill:#B47EFF,stroke:#9654E8,stroke-width:2px,color:#000
    style Absent fill:#B47EFF,stroke:#9654E8,stroke-width:2px,color:#000
    style ByKey fill:#D0D0D0,stroke:#909090,stroke-width:2px,color:#000
    style UseComposite fill:#51CF66,stroke:#37B24D,stroke-width:2px,color:#000
    style UseRunAll fill:#51CF66,stroke:#37B24D,stroke-width:2px,color:#000
    style UseStrict fill:#51CF66,stroke:#37B24D,stroke-width:2px,color:#000
    style UseTry fill:#FFD43B,stroke:#F08C00,stroke-width:2px,color:#000

    %% Link Index:
    %% 0: a fast yes/no reaches for a composite's own evaluate
    %% 1: a full per-rule breakdown reaches for running everything
    %% 2: anything looked up by key goes through one more decision
    %% 3: that decision is about absence, not about which run mode
    %% 4: absence is a bug -> the strict form, which says so immediately
    %% 5: absence is expected -> the non-raising form, and the caller decides
    linkStyle 0 stroke:#C9B3FF,stroke-width:2px
    linkStyle 1 stroke:#C9B3FF,stroke-width:2px
    linkStyle 2 stroke:#C9B3FF,stroke-width:2px
    linkStyle 3 stroke:#E0E0E0,stroke-width:2px
    linkStyle 4 stroke:#C9B3FF,stroke-width:3px
    linkStyle 5 stroke:#FFE066,stroke-width:3px
```

This same shape holds for every language's SDK — only the method names
in each language's own table change; the decision tree itself does not.
`SyncRulesEngine` offers the same three modes over synchronous rules,
returning its results directly (see "Synchronous rules" above).

The engine's own methods deliberately never short-circuit — that's what
composing rules into a composite *before* handing them to the engine is
for. The engine and the composite rules solve two different problems:
the engine answers "run these named/grouped things and tell me about
each one," composition answers "reach one verdict as cheaply as
possible." Reach for whichever matches what the call site actually
needs — they compose together fine (an engine can hold a composite as
one of its named rules, evaluated as a single unit via its by-name
lookup, its own sub-rule detail still available in that one result's
data).

## Extensibility

**Adding a new rule shape** (a third composite type, a weighted
combinator, anything) needs nothing from this package at all — no
registration, no base class to extend. Any object exposing the same
structural shape every built-in rule does already satisfies the
interface, in whatever way a given language verifies that at runtime
(each language's own file in this directory names its own mechanism —
Python's is `@runtime_checkable`).
Building rules up from configuration at runtime is the direct payoff of
this: a caller's own factory function can construct whatever rule shape
a config row calls for, and every engine method and composite already
knows how to run it, with zero changes on this package's side. See
[`../extending/`](../extending/README.md) for the full set of scenarios
this enables (wrapping a predicate, a genuinely new composite shape, the
one-adapter-module pattern, building from stored config, nesting) with
worked code for each.

**Adding a new engine run mode** is a real change to this package — the
existing lookup structures already cover "by name" and "by group"; a
genuinely new selection axis needs its own index built the same way.
See [`../maintenance/README.md`](../maintenance/README.md#where-to-make-a-change)
for the full "where to make a change" guide this is one row of.

## Testing

### Emptiness is not absence

Two situations look alike and are deliberately handled in opposite ways,
identically in every language's SDK.

**Emptiness** is a set you were handed that happened to have nothing in
it. An empty AND composite passes and an empty OR composite fails,
because those are the identities of the folds they perform. A caller
who builds rules from configuration and gets none back has a
legitimate, meaningful result: nothing to enforce.
[`../extending/data-driven-rule-construction/`](../extending/data-driven-rule-construction/README.md)
depends on exactly that.

**Absence** is asking for something that does not exist. Looking up an
unknown rule name or an unknown group both raise/throw (each language's
own file in this directory names its own exception type — Python's is
`KeyError`). A group exists only
because some rule declared it, so a group lookup that matches nothing
is never a legitimately empty group — it can only be a misspelling or a
stale name. Returning a vacuous pass there would mean a typo silently
approves, which in an access-control or eligibility adapter is the
worst possible failure mode.

The distinction is worth stating plainly because it is the one place
this package is deliberately strict: it is permissive about arithmetic
and strict about lookups.

**Strict by default, not by force.** Every language's SDK also exposes
a non-raising lookup form that returns an explicit absence value
instead, for callers whose own domain has an answer for absence — a
per-tenant rule set, an optional group behind a flag, a name in
configuration a deployment has not adopted yet. Absence never means
*vacuously passed*; a rule that exists and fails is still a real,
failing result.

The engine refuses to pick a fallback because it cannot: absence means
"no constraint applies" to one consumer and "the configuration is
broken" to another, and a single default would be wrong for one of
them. [`../extending/absence-vs-failure/`](../extending/absence-vs-failure/README.md)
works through the four shapes this takes in practice.

The non-raising forms are the **primitives**; the raising forms are
two-line assertions on top of them, so there is one lookup path rather
than two implementations that could drift.

The invariant that makes a caller's fallback safe to write: **a lookup
that matches always reports its real verdict.** A failing group returns
a failing result, never an absence value, so no choice of default can
mask it. The fallback is reached only on absence — which is why code
written as "use the result if present, else assume compliant" means
"pass when absent", not "pass when convenient". Every engine also
exposes what names and groups exist, for enumerating an engine rather
than probing one name.

Short-circuiting (both directions) and every vacuous-truth edge case
above are the specific things worth proving, not just executing — see
[`../testing/`](../testing/README.md) for the full reasoning and what a
new contribution's own tests need to add.

## Related docs

- [`../../README.md`](../../README.md) — the narrative front door.
- [`../maintenance/`](../maintenance/README.md) — changing this package
  itself: the zero-release-step consumption model, where to make a
  given kind of change, and the consumer-impact checklist for a shape
  change.
- [`../extending/`](../extending/README.md) — building on top of this
  package from a consumer's own code, with no changes here: wrapping a
  predicate, a new composite shape, the one-adapter-module pattern, and
  nesting.
- [`../testing/`](../testing/README.md) — how this package's own test
  suite is organized and what a change needs to prove.
- [`../../fixtures/README.md`](../../fixtures/README.md) —
  worked, domain-flavored examples of where a rule engine like this
  earns its keep, including the data-driven pattern this package is
  designed for.
