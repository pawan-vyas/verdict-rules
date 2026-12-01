import 'dart:async';

import 'package:test/test.dart';
import 'package:verdict_rules/verdict_rules.dart';

/// Pins that each evaluator builds its result once, from one sequential
/// loop, with nothing observable changed: the same results whether a
/// predicate completes at once or only after other work runs, and a failed
/// future -- never a synchronous throw -- when a predicate throws.
void main() {
  /// A rule whose predicate completes on a later event-loop turn.
  FunctionRule<Object?> deferred(String name, bool passed) => FunctionRule(
        name,
        (_) => Future.delayed(Duration.zero,
            () => PredicateOutcome(passed, detail: '$name detail')),
      );

  /// A rule whose predicate completes without suspending.
  FunctionRule<Object?> immediate(String name, bool passed) => FunctionRule(
        name,
        (_) async => PredicateOutcome(passed, detail: '$name detail'),
      );

  /// The same tree of every shipped composite over leaves built by [leaf].
  Rule<Object?> tree(FunctionRule<Object?> Function(String, bool) leaf) =>
      AndRule('all', [
        OrRule('any', [leaf('a', false), leaf('b', true)]),
        NotRule('not', leaf('c', false)),
        AndRule('inner', [leaf('d', true), leaf('e', false), leaf('f', true)]),
      ]);

  /// Everything a result carries, recursively, as one comparable string.
  String shape(RuleResult result) =>
      '${result.ruleName}:${result.passed}:${result.detail}:'
      '[${result.decidedByIndices.join(',')}]'
      '(${result.subResults.map(shape).join(';')})';

  test('deferred and immediate predicates produce the same result', () async {
    final now = await tree(immediate).evaluate(null);
    final later = await tree(deferred).evaluate(null);

    expect(shape(later), shape(now));
    expect(now.passed, isFalse);
    expect(now.failingLeaves.map((leaf) => leaf.ruleName), ['e']);
  });

  test(
      'every evaluator fails its future, never throws, when a predicate throws',
      () async {
    final thrower =
        FunctionRule<Object?>('throws', (_) => throw StateError('boom'));
    final evaluations = <Future<RuleResult> Function()>[
      () => SequentialEvaluator<Object?>(
              decider: (_, __, ___) => null, vacuousResult: true)
          .evaluate('seq', [thrower], null),
      () => ShortCircuitEvaluator<Object?>(stopOn: false)
          .evaluate('short', [immediate('first', true), thrower], null),
      () => AndRule<Object?>('all', [thrower]).evaluate(null),
      () => OrRule<Object?>('any', [NotRule('not', thrower)]).evaluate(null),
    ];

    for (final evaluate in evaluations) {
      late Future<RuleResult> pending;
      expect(() => pending = evaluate(), returnsNormally);
      await expectLater(
          pending,
          throwsA(
              isA<StateError>().having((e) => e.message, 'message', 'boom')));
    }
  });

  test(
      'the sequential and short-circuit evaluators differ only in the '
      'deciding indices', () async {
    final rules = [immediate('a', true), immediate('b', false)];

    final generic = await SequentialEvaluator<Object?>(
      decider: (latest, soFar, total) {
        if (!latest.passed) return false;
        return soFar.length == total ? true : null;
      },
      vacuousResult: true,
    ).evaluate('x', rules, null);
    final shortCircuit = await ShortCircuitEvaluator<Object?>(stopOn: false)
        .evaluate('x', rules, null);

    // Failing on the last sub-rule: the generic rule cannot tell it from a
    // full pass, so it names every child; the short-circuit evaluator names
    // the trigger.
    expect(generic.decidedByIndices, [0, 1]);
    expect(shortCircuit.decidedByIndices, [1]);
    expect(shortCircuit.passed, generic.passed);
    expect(shortCircuit.subResults.map(shape), generic.subResults.map(shape));
  });
}
