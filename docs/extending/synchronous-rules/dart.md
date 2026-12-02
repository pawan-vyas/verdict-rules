<!-- Title: Extending — Synchronous Rules (Dart) -->
# Synchronous rules: Dart

> The concept, the diagram, and the contract are in
> [`README.md`](README.md) — read that first. This page is the concrete
> Dart code.

## A decision with no future

```dart
import 'package:verdict_rules/verdict_rules.dart';

class Person {
  final int age;
  final String country;
  const Person(this.age, this.country);
}

final adult = SyncFunctionRule<Person>(
    'adult', (p) => PredicateOutcome(p.age >= 18, detail: 'age ${p.age}'));
final resident =
    SyncFunctionRule<Person>('resident', (p) => PredicateOutcome(p.country == 'nz'));
final eligible = SyncAndRule<Person>('eligible', [adult, resident]);

void main() {
  final RuleResult verdict = eligible.evaluateSync(const Person(21, 'nz'));
  print(verdict.passed); // true
  print(eligible
      .evaluateSync(const Person(15, 'nz'))
      .failingLeaves
      .map((l) => l.ruleName)
      .toList()); // [adult]
}
```

## A synchronous rule inside an asynchronous tree

```dart
Future<void> mixedTree() async {
  final creditCheck = FunctionRule<Person>('credit', (p) async => const PredicateOutcome(true));
  final mixed = AndRule<Person>('eligible', [adult, creditCheck]);
  print((await mixed.evaluate(const Person(21, 'nz'))).passed); // true
}
```

The reverse — a `FunctionRule<T>` inside a `SyncAndRule<T>`, or passed to
`ShortCircuitEvaluator<T>.evaluateSync` — is a compile error: a `Rule<T>`
is not a `SyncRule<T>`. So is an `async` predicate given to
`SyncFunctionRule`: its `Future<PredicateOutcome>` is not a
`PredicateOutcome`.

## Your own synchronous rule

Implement `SyncRule<T>`: `evaluateSync`, and an `async` `evaluate` that
returns it. An `async` function turns a throw into a failed future, so the
asynchronous form never throws at the call.

```dart
final _atLeastTwo = SequentialEvaluator<Person>(
  decider: (latest, soFar, total) {
    final passed = soFar.where((r) => r.passed).length;
    if (passed >= 2) return true;
    return passed + (total - soFar.length) < 2 ? false : null;
  },
  vacuousResult: false,
);

class AtLeastTwo implements SyncRule<Person> {
  AtLeastTwo(this.name, List<SyncRule<Person>> rules)
      : _rules = List.unmodifiable(rules);

  @override
  final String name;

  @override
  String? get group => null;

  final List<SyncRule<Person>> _rules;

  @override
  RuleResult evaluateSync(Person context) =>
      _atLeastTwo.evaluateSync(name, _rules, context);

  @override
  Future<RuleResult> evaluate(Person context) async => evaluateSync(context);
}

Future<void> ownRule() async {
  final two = AtLeastTwo('two_of_two', [adult, resident]);
  print(SyncAndRule<Person>('outer', [two]).evaluateSync(const Person(30, 'nz')).passed); // true
  print((await two.evaluate(const Person(30, 'au'))).passed); // false
}
```

## Related

- [`README.md`](README.md) — the spec this implements.
- [`../../../dart/examples/graduation_verdict/lib/src/sync_graduation_check.dart`](../../../dart/examples/graduation_verdict/lib/src/sync_graduation_check.dart)
  — the full worked version, run against the shared fixture.
