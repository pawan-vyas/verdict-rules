import 'package:test/test.dart';
import 'package:verdict_rules/verdict_rules.dart';

/// A synchronous rule that records every evaluation in [log].
SyncFunctionRule<Object?> counting(String name, bool passes, List<String> log,
        {String? group}) =>
    SyncFunctionRule(name, (_) {
      log.add(name);
      return PredicateOutcome(passes, detail: '$name detail');
    }, group: group);

/// A synchronous rule whose predicate records itself, then throws [error].
SyncFunctionRule<Object?> throwing(
        String name, Object error, List<String> log) =>
    SyncFunctionRule(name, (_) {
      log.add(name);
      throw error;
    });

/// Everything a result carries, recursively, as one comparable string.
String shape(RuleResult result) =>
    '${result.ruleName}:${result.passed}:${result.detail}:${result.data}:'
    '${result.decidedByIndices}(${result.subResults.map(shape).join(';')})';

void main() {
  group('SyncFunctionRule', () {
    test('builds the result from the predicate outcome', () {
      final payload = Object();
      final rule = SyncFunctionRule<int>(
          'adult',
          (age) =>
              PredicateOutcome(age >= 18, detail: 'age check', data: payload),
          group: 'eligibility');

      final result = rule.evaluateSync(21);

      expect(result.ruleName, 'adult');
      expect(result.passed, isTrue);
      expect(result.detail, 'age check');
      expect(result.data, same(payload));
      expect(result.subResults, isEmpty);
      expect(rule.group, 'eligibility');
      expect(rule.evaluateSync(17).passed, isFalse);
    });

    test('evaluate returns the same result as a future', () async {
      final rule =
          SyncFunctionRule<int>('adult', (age) => PredicateOutcome(age >= 18));

      expect(shape(await rule.evaluate(21)), shape(rule.evaluateSync(21)));
    });

    test('evaluateSync throws the predicate error as-is', () {
      final error = StateError('boom');

      expect(() => throwing('broken', error, []).evaluateSync(null),
          throwsA(same(error)));
    });

    test('evaluate never throws at the call and fails the future instead',
        () async {
      final error = StateError('boom');
      late Future<RuleResult> future;

      expect(() => future = throwing('broken', error, []).evaluate(null),
          returnsNormally);
      await expectLater(future, throwsA(same(error)));
    });

    test('is a SyncRule and a Rule, not a composite', () {
      final Rule<Object?> rule = counting('leaf', true, []);

      expect(rule, isA<SyncRule<Object?>>());
      expect(rule, isNot(isA<CompositeRule<Object?>>()));
    });

    test('toString names the rule and its group', () {
      expect(counting('leaf', true, []).toString(), 'SyncFunctionRule "leaf"');
      expect(counting('leaf', true, [], group: 'core').toString(),
          'SyncFunctionRule "leaf" (core)');
    });
  });

  group('SyncAndRule', () {
    test('stops at the first failure and runs nothing after it', () {
      final log = <String>[];
      final result = SyncAndRule<Object?>('all', [
        counting('a', true, log),
        counting('b', false, log),
        counting('c', true, log),
      ]).evaluateSync(null);

      expect(result.passed, isFalse);
      expect(log, ['a', 'b']);
      expect(result.decidedByIndices, [1]);
    });

    test('runs every sub-rule when all pass, and every one decides', () {
      final log = <String>[];
      final result = SyncAndRule<Object?>(
              'all', [counting('a', true, log), counting('b', true, log)])
          .evaluateSync(null);

      expect(result.passed, isTrue);
      expect(log, ['a', 'b']);
      expect(result.decidedByIndices, [0, 1]);
    });

    test('a failure on the last sub-rule is the one that decides', () {
      final result = SyncAndRule<Object?>(
              'all', [counting('a', true, []), counting('b', false, [])])
          .evaluateSync(null);

      expect(result.decidedByIndices, [1]);
    });

    test('an empty list passes vacuously', () {
      final result = SyncAndRule<Object?>('all', []).evaluateSync(null);

      expect(result.passed, isTrue);
      expect(result.subResults, isEmpty);
      expect(SyncAndRule.vacuousResult, AndRule.vacuousResult);
      expect(SyncAndRule.vacuousResult, isTrue);
    });

    for (final position in [0, 1, 2]) {
      test('a throw at sub-rule $position stops evaluation in both forms',
          () async {
        final error = StateError('boom');
        SyncAndRule<Object?> build(List<String> log) => SyncAndRule('all', [
              for (var i = 0; i < 3; i++)
                i == position
                    ? throwing('r$i', error, log)
                    : counting('r$i', true, log),
            ]);
        final syncLog = <String>[];
        final asyncLog = <String>[];

        expect(() => build(syncLog).evaluateSync(null), throwsA(same(error)));
        await expectLater(build(asyncLog).evaluate(null), throwsA(same(error)));

        final expected = [for (var i = 0; i <= position; i++) 'r$i'];
        expect(syncLog, expected);
        expect(asyncLog, expected);
      });
    }

    test('copies its sub-rules at construction', () {
      final a = counting('a', true, []);
      final passed = <SyncRule<Object?>>[a];
      final rule = SyncAndRule<Object?>('all', passed);

      passed.add(counting('b', false, []));

      expect(rule.subRules, [a]);
      expect(rule.evaluateSync(null).passed, isTrue);
      expect(rule, isA<CompositeRule<Object?>>());
    });

    test('toString names the rule, its group and its size', () {
      expect(
          SyncAndRule<Object?>('all', [counting('a', true, [])], group: 'core')
              .toString(),
          'SyncAndRule "all" (core) — 1 sub-rule(s)');
      expect(SyncAndRule<Object?>('all', []).toString(),
          'SyncAndRule "all" — 0 sub-rule(s)');
    });
  });

  group('SyncOrRule', () {
    test('stops at the first pass and runs nothing after it', () {
      final log = <String>[];
      final result = SyncOrRule<Object?>('any', [
        counting('a', false, log),
        counting('b', true, log),
        counting('c', false, log),
      ]).evaluateSync(null);

      expect(result.passed, isTrue);
      expect(log, ['a', 'b']);
      expect(result.decidedByIndices, [1]);
    });

    test('runs every sub-rule when all fail, and every one decides', () {
      final log = <String>[];
      final result = SyncOrRule<Object?>(
              'any', [counting('a', false, log), counting('b', false, log)])
          .evaluateSync(null);

      expect(result.passed, isFalse);
      expect(log, ['a', 'b']);
      expect(result.decidedByIndices, [0, 1]);
    });

    test('an empty list fails vacuously', () {
      expect(SyncOrRule<Object?>('any', []).evaluateSync(null).passed, isFalse);
      expect(SyncOrRule.vacuousResult, OrRule.vacuousResult);
      expect(SyncOrRule.vacuousResult, isFalse);
    });

    test('both forms agree and its parts are readable', () async {
      final rule = SyncOrRule<Object?>(
          'any', [counting('a', false, []), counting('b', true, [])],
          group: 'core');

      expect(shape(await rule.evaluate(null)), shape(rule.evaluateSync(null)));
      expect(rule.subRules, hasLength(2));
      expect(rule.toString(), 'SyncOrRule "any" (core) — 2 sub-rule(s)');
      expect(SyncOrRule<Object?>('any', []).toString(),
          'SyncOrRule "any" — 0 sub-rule(s)');
    });
  });

  group('SyncNotRule', () {
    for (final innerPasses in [true, false]) {
      test('inverts an inner ${innerPasses ? 'pass' : 'failure'}', () async {
        final log = <String>[];
        final rule =
            SyncNotRule<Object?>('not', counting('inner', innerPasses, log));

        final result = rule.evaluateSync(null);

        expect(result.passed, !innerPasses);
        expect(log, ['inner']);
        expect(result.subResults, hasLength(1));
        expect(result.decidedByIndices, [0]);
        expect(shape(await rule.evaluate(null)), shape(result));
      });
    }

    test('a throwing inner rule throws, and fails the future', () async {
      final error = StateError('boom');
      final rule = SyncNotRule<Object?>('not', throwing('inner', error, []));

      expect(() => rule.evaluateSync(null), throwsA(same(error)));
      await expectLater(rule.evaluate(null), throwsA(same(error)));
    });

    test('parts and toString', () {
      final inner = counting('inner', true, []);

      expect(SyncNotRule<Object?>('not', inner).subRules, [inner]);
      expect(SyncNotRule<Object?>('not', inner, group: 'core').toString(),
          'SyncNotRule "not" (core)');
      expect(
          SyncNotRule<Object?>('not', inner).toString(), 'SyncNotRule "not"');
    });
  });

  group('evaluateSync on the evaluators', () {
    bool? twoPasses(RuleResult latest, List<RuleResult> soFar, int total) =>
        soFar.where((r) => r.passed).length >= 2 ? true : null;

    test('SequentialEvaluator stops where the decider stops', () {
      final log = <String>[];
      final result =
          SequentialEvaluator<Object?>(decider: twoPasses, vacuousResult: false)
              .evaluateSync(
                  'two',
                  [
                    counting('a', true, log),
                    counting('b', false, log),
                    counting('c', true, log),
                    counting('d', true, log),
                  ],
                  null);

      expect(result.passed, isTrue);
      expect(result.ruleName, 'two');
      expect(log, ['a', 'b', 'c']);
      expect(result.decidedByIndices, [2]);
    });

    test('SequentialEvaluator falls back to the vacuous result', () {
      final result = SequentialEvaluator<Object?>(
              decider: twoPasses, vacuousResult: false)
          .evaluateSync(
              'two', [counting('a', true, []), counting('b', false, [])], null);

      expect(result.passed, isFalse);
      expect(result.decidedByIndices, [0, 1]);
    });

    test('SequentialEvaluator takes the decider verdict once everything ran',
        () {
      final result = SequentialEvaluator<Object?>(
              decider: (_, soFar, total) => soFar.length == total ? true : null,
              vacuousResult: false)
          .evaluateSync(
              'x', [counting('a', false, []), counting('b', false, [])], null);

      expect(result.passed, isTrue);
    });

    test('SequentialEvaluator calls the decider once more after exhaustion',
        () {
      final calls = <(String, List<String>, int)>[];
      final result = SequentialEvaluator<Object?>(
              decider: (latest, soFar, total) {
                calls.add((
                  latest.ruleName,
                  [for (final r in soFar) r.ruleName],
                  total
                ));
                return null;
              },
              vacuousResult: false)
          .evaluateSync(
              'e',
              [
                counting('a', true, []),
                counting('b', true, []),
                counting('c', true, [])
              ],
              null);

      expect(calls, hasLength(4));
      expect(calls.last.$1, 'c');
      expect(calls.last.$2, ['a', 'b', 'c']);
      expect(calls.last.$3, 3);
      expect(result.ruleName, 'e');
      expect(result.passed, isFalse);
      expect(result.decidedByIndices, [0, 1, 2]);
    });

    test('SequentialEvaluator honours a verdict reached only on the final call',
        () {
      var seen = 0;
      final result = SequentialEvaluator<Object?>(
              decider: (_, __, total) => ++seen <= total ? null : true,
              vacuousResult: false)
          .evaluateSync(
              'e', [counting('a', true, []), counting('b', true, [])], null);

      expect(result.passed, isTrue);
    });

    for (final vacuous in [true, false]) {
      test('SequentialEvaluator returns $vacuous for no rules', () {
        var calls = 0;
        final result = SequentialEvaluator<Object?>(
                decider: (_, __, ___) {
                  calls++;
                  return null;
                },
                vacuousResult: vacuous)
            .evaluateSync('none', [], null);

        expect(result.passed, vacuous);
        expect(calls, 0);
      });
    }

    final cases = [
      (
        stopOn: false,
        outcomes: [true, false, true],
        passed: false,
        ran: 2,
        decidedBy: [1]
      ),
      (
        stopOn: false,
        outcomes: [true, true],
        passed: true,
        ran: 2,
        decidedBy: [0, 1]
      ),
      (
        stopOn: true,
        outcomes: [false, true, false],
        passed: true,
        ran: 2,
        decidedBy: [1]
      ),
      (
        stopOn: true,
        outcomes: [false, false],
        passed: false,
        ran: 2,
        decidedBy: [0, 1]
      ),
      (
        stopOn: true,
        outcomes: <bool>[],
        passed: false,
        ran: 0,
        decidedBy: <int>[]
      ),
      (
        stopOn: false,
        outcomes: <bool>[],
        passed: true,
        ran: 0,
        decidedBy: <int>[]
      ),
    ];
    for (final c in cases) {
      test('ShortCircuitEvaluator(stopOn: ${c.stopOn}) over ${c.outcomes}',
          () async {
        final syncLog = <String>[];
        final asyncLog = <String>[];
        final evaluator = ShortCircuitEvaluator<Object?>(stopOn: c.stopOn);

        final result = evaluator.evaluateSync(
            'x',
            [
              for (var i = 0; i < c.outcomes.length; i++)
                counting('r$i', c.outcomes[i], syncLog)
            ],
            null);
        final asyncResult = await evaluator.evaluate(
            'x',
            [
              for (var i = 0; i < c.outcomes.length; i++)
                counting('r$i', c.outcomes[i], asyncLog)
            ],
            null);

        expect(result.passed, c.passed);
        expect(syncLog, hasLength(c.ran));
        expect(result.decidedByIndices, c.decidedBy);
        expect(shape(result), shape(asyncResult));
        expect(syncLog, asyncLog);
      });
    }
  });

  group('a synchronous rule inside an asynchronous tree', () {
    test('an AndRule evaluates it and short-circuits past it', () async {
      final log = <String>[];
      final tree = AndRule<Object?>('mixed', [
        counting('sync-pass', true, log),
        FunctionRule('async-fail', (_) async {
          log.add('async-fail');
          return const PredicateOutcome(false);
        }),
        counting('never', true, log),
      ]);

      expect((await tree.evaluate(null)).passed, isFalse);
      expect(log, ['sync-pass', 'async-fail']);
    });

    test('a synchronous composite nests in asynchronous ones and the engine',
        () async {
      final log = <String>[];
      final inner = SyncOrRule<Object?>(
          'inner', [counting('a', false, log), counting('b', true, log)],
          group: 'g');
      final outer = AndRule<Object?>(
          'outer', [inner, NotRule('not', counting('c', false, log))]);

      final result = await outer.evaluate(null);

      expect(result.passed, isTrue);
      expect(log, ['a', 'b', 'c']);
      expect(shape(result.subResults[0]), shape(inner.evaluateSync(null)));
      expect((await RulesEngine<Object?>([inner]).runGroup('g', null)).passed,
          isTrue);
    });

    test('a throw inside it fails the asynchronous composite', () async {
      final error = StateError('boom');

      await expectLater(
          OrRule<Object?>('mixed', [throwing('broken', error, [])])
              .evaluate(null),
          throwsA(same(error)));
    });
  });

  group('SyncRulesEngine', () {
    SyncRulesEngine<Object?> engine(List<String> log) => SyncRulesEngine([
          counting('a', true, log, group: 'core'),
          counting('b', false, log, group: 'core'),
          counting('c', true, log, group: 'elective'),
          counting('d', true, log),
        ]);

    test('runAllSync evaluates every rule in order, never short-circuiting',
        () {
      final log = <String>[];
      final run = engine(log).runAllSync(null);

      expect(run.passed, isFalse);
      expect(log, ['a', 'b', 'c', 'd']);
      expect(run.results.map((r) => r.ruleName), ['a', 'b', 'c', 'd']);
    });

    test('runAllSync over no rules passes vacuously', () {
      final run = SyncRulesEngine<Object?>([]).runAllSync(null);

      expect(run.passed, isTrue);
      expect(run.results, isEmpty);
    });

    test('tryRunNamedSync: present but failing, and null when absent', () {
      final log = <String>[];
      final e = engine(log);

      expect(e.tryRunNamedSync('b', null)?.passed, isFalse);
      expect(e.tryRunNamedSync('missing', null), isNull);
      expect(log, ['b']);
    });

    test('runNamedSync returns the result or throws ArgumentError', () {
      final e = engine([]);

      expect(e.runNamedSync('a', null).passed, isTrue);
      expect(
          () => e.runNamedSync('missing', null),
          throwsA(isA<ArgumentError>()
              .having((error) => error.invalidValue, 'invalidValue', 'missing')
              .having((error) => error.name, 'name', 'name')));
    });

    test('tryRunGroupSync runs the group, null for an absent or empty label',
        () {
      final log = <String>[];
      final e = engine(log);

      expect(e.tryRunGroupSync('core', null)?.passed, isFalse);
      expect(log, ['a', 'b']);
      expect(e.tryRunGroupSync('missing', null), isNull);
      expect(e.tryRunGroupSync('', null), isNull);
    });

    test('runGroupSync returns the result or throws ArgumentError', () {
      final e = engine([]);

      expect(e.runGroupSync('elective', null).passed, isTrue);
      expect(
          () => e.runGroupSync('missing', null),
          throwsA(isA<ArgumentError>()
              .having((error) => error.invalidValue, 'invalidValue', 'missing')
              .having((error) => error.name, 'name', 'group')));
    });

    test('an empty composite in a group still passes vacuously', () {
      expect(
          SyncRulesEngine<Object?>([SyncAndRule('empty', [], group: 'g')])
              .runGroupSync('g', null)
              .passed,
          isTrue);
    });

    test('a rule throw propagates from every run mode', () {
      final error = StateError('boom');
      final e = SyncRulesEngine<Object?>([
        SyncAndRule('all', [throwing('broken', error, [])], group: 'g')
      ]);

      expect(() => e.runAllSync(null), throwsA(same(error)));
      expect(() => e.runNamedSync('all', null), throwsA(same(error)));
      expect(() => e.runGroupSync('g', null), throwsA(same(error)));
    });

    test('names and groups are snapshots taken at construction', () {
      final rules = <SyncRule<Object?>>[counting('a', true, [], group: 'g')];
      final e = SyncRulesEngine<Object?>(rules);

      rules.add(counting('b', false, [], group: 'h'));

      expect(e.ruleNames, ['a']);
      expect(e.groupNames, ['g']);
      expect(e.runAllSync(null).passed, isTrue);
    });

    test('a later rule with the same name replaces an earlier one', () {
      final e = SyncRulesEngine<Object?>(
          [counting('a', true, []), counting('a', false, [])]);

      expect(e.runNamedSync('a', null).passed, isFalse);
    });

    test('toString counts rules and groups', () {
      expect(engine([]).toString(), 'SyncRulesEngine — 4 rule(s), 2 group(s)');
    });
  });

  group('differential: the synchronous family against FunctionRule', () {
    const leaves = 7;
    SyncRulePredicate<int> bit(int index, List<String> log) => (mask) {
          log.add('leaf$index');
          return PredicateOutcome((mask & (1 << index)) != 0,
              detail: 'bit $index', data: index);
        };
    bool? atLeastTwo(RuleResult latest, List<RuleResult> soFar, int total) {
      final passed = soFar.where((r) => r.passed).length;
      if (passed >= 2) return true;
      return passed + (total - soFar.length) < 2 ? false : null;
    }

    final sequential =
        SequentialEvaluator<int>(decider: atLeastTwo, vacuousResult: false);

    SyncRule<int> syncTree(List<String> log) {
      SyncRule<int> leaf(int i) => SyncFunctionRule('leaf$i', bit(i, log));
      return SyncAndRule('all', [
        SyncOrRule('any', [leaf(0), leaf(1)]),
        SyncNotRule('not', leaf(2)),
        _SyncAtLeastTwo(sequential, [leaf(3), leaf(4), leaf(5)]),
        SyncOrRule('empty-or', []),
        leaf(6),
      ]);
    }

    Rule<int> asyncTree(List<String> log) {
      Rule<int> leaf(int i) {
        final predicate = bit(i, log);
        return FunctionRule('leaf$i', (mask) async => predicate(mask));
      }

      return AndRule('all', [
        OrRule('any', [leaf(0), leaf(1)]),
        NotRule('not', leaf(2)),
        _AsyncAtLeastTwo(sequential, [leaf(3), leaf(4), leaf(5)]),
        OrRule('empty-or', []),
        leaf(6),
      ]);
    }

    test('every form returns the same result in the same order', () async {
      for (var mask = 0; mask < 1 << leaves; mask++) {
        final syncLog = <String>[];
        final syncAsyncLog = <String>[];
        final asyncLog = <String>[];

        final sync = syncTree(syncLog).evaluateSync(mask);
        final syncAsync = await syncTree(syncAsyncLog).evaluate(mask);
        final asyncResult = await asyncTree(asyncLog).evaluate(mask);

        expect(shape(sync), shape(asyncResult), reason: 'mask $mask');
        expect(shape(syncAsync), shape(asyncResult), reason: 'mask $mask');
        expect(syncLog, asyncLog, reason: 'mask $mask');
        expect(syncAsyncLog, asyncLog, reason: 'mask $mask');
      }
    });

    test('the engines return the same run results', () async {
      String runShape(RunResult run) =>
          '${run.passed}|${run.results.map(shape).join('|')}';
      for (var mask = 0; mask < 8; mask++) {
        final syncEngine = SyncRulesEngine<int>([
          SyncFunctionRule('a', bit(0, []), group: 'g'),
          SyncNotRule('b', SyncFunctionRule('b-inner', bit(1, [])), group: 'g'),
          SyncFunctionRule('c', bit(2, [])),
        ]);
        final asyncEngine = RulesEngine<int>([
          FunctionRule('a', (m) async => bit(0, [])(m), group: 'g'),
          NotRule('b', FunctionRule('b-inner', (m) async => bit(1, [])(m)),
              group: 'g'),
          FunctionRule('c', (m) async => bit(2, [])(m)),
        ]);

        expect(runShape(syncEngine.runAllSync(mask)),
            runShape(await asyncEngine.runAll(mask)));
        expect(runShape(syncEngine.runGroupSync('g', mask)),
            runShape(await asyncEngine.runGroup('g', mask)));
        expect(shape(syncEngine.runNamedSync('b', mask)),
            shape(await asyncEngine.runNamed('b', mask)));
      }
    });
  });
}

/// A consumer's own synchronous composite over [SequentialEvaluator.evaluateSync].
class _SyncAtLeastTwo implements SyncRule<int> {
  _SyncAtLeastTwo(this._evaluator, this._rules);

  final SequentialEvaluator<int> _evaluator;
  final List<SyncRule<int>> _rules;

  @override
  String get name => 'two';

  @override
  String? get group => null;

  @override
  RuleResult evaluateSync(int context) =>
      _evaluator.evaluateSync(name, _rules, context);

  @override
  Future<RuleResult> evaluate(int context) async => evaluateSync(context);
}

/// The same composite over [SequentialEvaluator.evaluate].
class _AsyncAtLeastTwo implements Rule<int> {
  _AsyncAtLeastTwo(this._evaluator, this._rules);

  final SequentialEvaluator<int> _evaluator;
  final List<Rule<int>> _rules;

  @override
  String get name => 'two';

  @override
  String? get group => null;

  @override
  Future<RuleResult> evaluate(int context) =>
      _evaluator.evaluate(name, _rules, context);
}
