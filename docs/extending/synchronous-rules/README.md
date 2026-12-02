<!-- Title: Extending — Synchronous Rules -->
# Extending verdict: synchronous rules

> When every check in a decision only reads its context, build it from the
> synchronous rule family and get a result directly — no task, promise,
> future or coroutine, no event loop. A synchronous rule still fits any
> asynchronous tree, so the choice is per rule, and a consumer's own
> synchronous rule owes one two-form contract.

Every built-in rule has a synchronous sibling — `SyncFunctionRule`,
`SyncAndRule`, `SyncOrRule`, `SyncNotRule` — and so does the engine
(`SyncRulesEngine`). Each evaluator, `SequentialEvaluator` and
`ShortCircuitEvaluator`, has a synchronous evaluate member beside its
asynchronous one. The synchronous contract **extends** the rule contract,
which is what makes the family free to mix in:

- **A synchronous rule is also a rule.** Every existing composite,
  evaluator and engine accepts it unchanged, and its asynchronous evaluate
  returns its synchronous result, already complete.
- **An asynchronous rule is never a synchronous one.** A synchronous
  composite, evaluator member or engine accepts only synchronous rules, so
  the type checker rejects a tree that could be pending, and a
  synchronous evaluation always returns at once.

The design record is
[`../../design/0001-synchronous-predicates.md`](../../design/0001-synchronous-predicates.md);
the guarantees are in
[`../../architecture/README.md`](../../architecture/README.md#synchronous-rules).

```mermaid
graph TB
    Need{"🔀 Does any check in this<br/>decision wait on I/O?"}
    AllSync("⚡ Synchronous family:<br/>a result directly")
    Mixed("⏳ Asynchronous composite,<br/>synchronous leaves inside it")
    OwnRule["📄 Your own synchronous rule"]
    Contract[["🔍 Both forms agree;<br/>the async form never throws at the call"]]

    %% Link 0: Need -> AllSync
    Need -->|"[1]<br/>No"| AllSync
    %% Link 1: Need -> Mixed
    Need -->|"[2]<br/>Some do"| Mixed
    %% Link 2: AllSync -> OwnRule
    AllSync -->|"[3]<br/>a shape the built-ins<br/>do not cover"| OwnRule
    %% Link 3: Mixed -> OwnRule
    Mixed -->|"[4]<br/>the same rule, either tree"| OwnRule
    %% Link 4: OwnRule -> Contract
    OwnRule -->|"[5]<br/>owes"| Contract

    style Need fill:#B47EFF,stroke:#9654E8,stroke-width:2px,color:#000
    style AllSync fill:#51CF66,stroke:#37B24D,stroke-width:2px,color:#000
    style Mixed fill:#FFD43B,stroke:#F08C00,stroke-width:2px,color:#000
    style OwnRule fill:#D0D0D0,stroke:#999999,stroke-width:2px,color:#000
    style Contract fill:#FFB84D,stroke:#E69500,stroke-width:2px,color:#000

    %% Link Index:
    %% 0: every check only reads its context -> the synchronous family end to end
    %% 1: some checks wait -> an asynchronous composite, holding synchronous leaves where they fit
    %% 2: a combination the built-ins lack -> your own synchronous rule over an evaluator's synchronous member
    %% 3: the same synchronous rule serves both trees
    %% 4: whatever tree it sits in, it owes the two-form contract
    linkStyle 0 stroke:#8CE99A,stroke-width:2px
    linkStyle 1 stroke:#FFE066,stroke-width:2px
    linkStyle 2 stroke:#E0E0E0,stroke-width:2px
    linkStyle 3 stroke:#E0E0E0,stroke-width:2px
    linkStyle 4 stroke:#FFCB7A,stroke-width:3px
```

> **Reading the Diagram**:
>
> 1. **No check waits** — build the whole decision from the synchronous
>    family and evaluate it synchronously. The result is equal, field by
>    field, to what the asynchronous family returns over the same checks.
> 2. **Some checks wait** — keep the asynchronous composite, and write the
>    checks that only read their context as synchronous rules anyway: they
>    fit inside it, and a shipped asynchronous composite reaches them
>    without an extra task per child where its language supports that.
> 3. **A shape the built-ins do not cover** — write your own synchronous
>    rule over an evaluator's synchronous member, the same way a custom
>    asynchronous composite composes the evaluator (see
>    [`../new-rule-shape/`](../new-rule-shape/README.md)).
> 4. **Either tree** — your synchronous rule is also a rule.
> 5. **The contract it owes**: its synchronous and asynchronous forms return
>    equal results, and the asynchronous form never throws at the call — an
>    exception surfaces as a faulted task, rejected promise, failed future
>    or raising coroutine, as the built-in rules' do.

**Do not block on the asynchronous form.** Waiting synchronously on an
asynchronous evaluate — `.Result` or `GetAwaiter().GetResult()` in C#,
`asyncio.run()` around every call in Python — pays for the machinery the
synchronous family exists to remove, and in C# can deadlock under a
synchronization context. When a decision is synchronous, build it from
synchronous rules and call the synchronous member.

## What this demonstrates

- A decision built from synchronous rules returns its result directly.
- A synchronous rule sits inside an asynchronous composite unchanged; the
  reverse is a type error.
- A consumer's own synchronous rule implements both forms, with equal
  results and an asynchronous form that never throws at the call.
- A custom synchronous composite composes an evaluator's synchronous
  member rather than hand-rolling its loop.

## Related

- [`../wrapping-a-predicate/`](../wrapping-a-predicate/README.md) — the
  asynchronous leaf this family mirrors.
- [`../new-rule-shape/`](../new-rule-shape/README.md) — composing the
  evaluators directly.
- [`../reusing-a-rule-across-contexts/`](../reusing-a-rule-across-contexts/README.md)
  — the projecting adapter, which has a synchronous form in each
  `marketplace_eligibility` example.
- [`../../../fixtures/README.md`](../../../fixtures/README.md) — both
  fixtures run a second time, in every language, through a build made of
  synchronous rules, and return the same results.
