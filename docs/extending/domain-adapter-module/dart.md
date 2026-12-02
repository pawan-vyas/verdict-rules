<!-- Title: Extending — Keep Your Own Domain Out Of Verdict (Dart) -->
# Keep your own domain out of verdict: Dart

> The concept and the diagram are in [`README.md`](README.md) — read
> that first. This page is the concrete Dart code, illustrating a
> rate-limiting adapter (one of the two illustrations the spec names),
> and — since the point of the boundary is that `verdict_rules` itself
> is replaceable behind it — a second implementation of the identical
> contract that doesn't use `verdict_rules` at all.

```dart
import 'package:verdict_rules/verdict_rules.dart';

/// This adapter's own domain type -- verdict never sees it directly,
/// only carries it through as the result's opaque payload.
class RateLimitStatus {
  final String window;
  final int used;
  final int quota;

  RateLimitStatus({required this.window, required this.used, required this.quota});

  @override
  String toString() => 'RateLimitStatus(window: $window, used: $used, quota: $quota)';
}

/// The contract every call site depends on. Nothing here mentions
/// verdict_rules -- an `abstract interface class` so it's implemented,
/// never extended, the same reasoning Rule itself uses.
abstract interface class RateLimiter {
  Future<List<RateLimitStatus>> check(
    Map<String, Object?> context,
    Map<String, int> windows,
  );
}

/// The only place in this codebase that imports from verdict_rules.
class VerdictRateLimiter implements RateLimiter {
  @override
  Future<List<RateLimitStatus>> check(
    Map<String, Object?> context,
    Map<String, int> windows,
  ) async {
    Rule ruleFor(String window, int quota) => FunctionRule(
          '${window}_under_quota',
          (ctx) async {
            final used = ctx['${window}_used']! as int;
            final status =
                RateLimitStatus(window: window, used: used, quota: quota);
            return PredicateOutcome(used < quota, data: status);
          },
        );

    // runAll, not a composite: the contract promises one status per window,
    // and a composite short-circuits -- the first window over quota would
    // end evaluation and the rest would be missing from the returned list,
    // silently.
    final engine = RulesEngine(
      windows.entries.map((e) => ruleFor(e.key, e.value)).toList(),
    );
    final run = await engine.runAll(context);
    return run.results.map((r) => r.data! as RateLimitStatus).toList();
  }
}

/// A hand-rolled replacement for VerdictRateLimiter -- same contract,
/// zero verdict_rules. Adding this is a new class; nothing above
/// changed to make room for it.
class SimpleRateLimiter implements RateLimiter {
  @override
  Future<List<RateLimitStatus>> check(
    Map<String, Object?> context,
    Map<String, int> windows,
  ) async {
    return windows.entries
        .map((e) => RateLimitStatus(
              window: e.key,
              used: context['${e.key}_used']! as int,
              quota: e.value,
            ))
        .toList();
  }
}
```

The domain type rides through on the predicate's own `data`, which
`FunctionRule` copies onto the result it builds. Verdict never reads it —
reading it back out is this adapter's business and nobody else's.

The composition root — the one place that decides which implementation
is actually running — is a single line:

```dart
// Before: wired to the verdict_rules-backed implementation.
RateLimiter rateLimiter = VerdictRateLimiter();

// After: swapped for the hand-rolled one. One line, here, changes.
rateLimiter = SimpleRateLimiter();

// Every call site in the codebase, unaffected either way:
final statuses = await rateLimiter.check(
  {'minute_used': 3, 'hour_used': 40},
  {'minute': 5, 'hour': 100},
);
print(statuses);
// [RateLimitStatus(window: minute, used: 3, quota: 5), RateLimitStatus(window: hour, used: 40, quota: 100)]
```

That last line is the actual proof: it's identical before and after the
swap. Nothing that calls `rateLimiter.check(...)` knows or cares which
class it's holding. Unlike JS/TS's structural `interface`, `RateLimiter`
here is a nominal contract — both classes say `implements RateLimiter`
explicitly — but the boundary still holds exactly the same way: nothing
about `SimpleRateLimiter` names or depends on `VerdictRateLimiter`, so
the swap costs one assignment, not a rewrite.

## A synchronous rule in the same adapter

A window whose count is already in the context needs nothing to wait for,
so its rule can be synchronous. It is evaluated on its own with no
future, and it still sits inside an asynchronous composite beside a rule
that does wait — see
[`../synchronous-rules/`](../synchronous-rules/README.md):

```dart
const burstQuota = 10;

final burst = SyncFunctionRule<Context>('burst_under_quota', (ctx) {
  final used = ctx['burst_used'] as int;
  return PredicateOutcome(used < burstQuota,
      data: RateLimitStatus(window: 'burst', used: used, quota: burstQuota));
});

Future<void> burstAndDaily() async {
  print(burst.evaluateSync({'burst_used': 3}).data); // RateLimitStatus(window: burst, used: 3, quota: 10)

  final daily = FunctionRule<Context>(
      'daily_under_quota', (ctx) async => PredicateOutcome((ctx['daily_used'] as int) < 1000));
  final gate = AndRule<Context>('all_windows', [burst, daily]);
  print((await gate.evaluate({'burst_used': 3, 'daily_used': 120})).passed); // true
}
```

## Related

- [`README.md`](README.md) — the language-agnostic scenario this page
  implements.
