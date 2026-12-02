<!-- Title: Verdict Design Records -->
# Verdict — Design records

> One record per design decision that changes what the packages offer:
> the problem, the decisions, the proposal per language, the
> alternatives weighed, and what the maintainer decided. A record is
> written before the change is built and ships in the same pull request.
> The current design itself lives in [`../architecture/`](../architecture/README.md);
> a record explains how a part of it came to be.

| Record | Decides |
| :-- | :-- |
| [`0001-synchronous-predicates.md`](0001-synchronous-predicates.md) | A synchronous rule family beside the asynchronous one — synchronous predicates, `Sync*Rule` types, the evaluators' synchronous members and `SyncRulesEngine` — enforced by each language's type checker, added without changing an existing signature |

A new record takes the next number and a short slug
(`0002-<slug>.md`). Adding one is a new file and a new row here; no
existing record changes to make room for it.
