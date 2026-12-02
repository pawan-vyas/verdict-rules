import 'dart:io';

import 'package:test/test.dart';

/// Runs the analyzer over small programs written against this package and
/// requires a compile-time error for every shape that would let a
/// synchronous evaluation meet an asynchronous rule, and none for the shapes
/// the synchronous family allows.
///
/// The programs are written under `.dart_tool/`, inside the package, so they
/// resolve `package:verdict_rules` without being part of `dart analyze` of
/// the package itself.
void main() {
  const preamble = '''
import 'package:verdict_rules/verdict_rules.dart';

Future<void> sample() async {
  final asyncLeaf = FunctionRule<int>('async', (n) async => PredicateOutcome(n > 0));
  final syncLeaf = SyncFunctionRule<int>('sync', (n) => PredicateOutcome(n > 0));
  bool? decider(RuleResult l, List<RuleResult> s, int t) => null;
  print([asyncLeaf, syncLeaf, decider]);
''';

  const rejected = {
    'async_predicate':
        "SyncFunctionRule<int>('x', (n) async => PredicateOutcome(n > 0));",
    'bool_predicate': "SyncFunctionRule<int>('x', (n) => n > 0);",
    'async_rule_in_and': "SyncAndRule<int>('x', [syncLeaf, asyncLeaf]);",
    'async_rule_in_or': "SyncOrRule<int>('x', <Rule<int>>[syncLeaf]);",
    'async_rule_in_not': "SyncNotRule<int>('x', asyncLeaf);",
    'async_composite_in_and':
        "SyncAndRule<int>('x', [AndRule<int>('y', [syncLeaf])]);",
    'short_circuit_evaluate_sync':
        "ShortCircuitEvaluator<int>(stopOn: false).evaluateSync('x', [asyncLeaf], 0);",
    'sequential_evaluate_sync':
        "SequentialEvaluator<int>(decider: decider, vacuousResult: true).evaluateSync('x', [asyncLeaf], 0);",
    'sync_engine': 'SyncRulesEngine<int>([asyncLeaf]);',
    'narrowing': 'final SyncRule<int> narrowed = asyncLeaf as Rule<int>;',
  };

  const accepted = {
    'sync_tree':
        "final RuleResult r = SyncAndRule<int>('x', [syncLeaf, SyncNotRule<int>('n', syncLeaf)]).evaluateSync(1); print(r);",
    'evaluators':
        "final RuleResult a = ShortCircuitEvaluator<int>(stopOn: false).evaluateSync('x', [syncLeaf], 1); final RuleResult b = SequentialEvaluator<int>(decider: decider, vacuousResult: true).evaluateSync('x', <SyncFunctionRule<int>>[syncLeaf], 1); print([a, b]);",
    'sync_engine':
        'final RunResult run = SyncRulesEngine<int>([syncLeaf]).runAllSync(1); print(run);',
    'sync_rule_in_async_tree':
        "final RuleResult m = await AndRule<int>('x', [syncLeaf, asyncLeaf]).evaluate(1); print(m);",
  };

  late Map<String, List<String>> errorsByCase;

  setUpAll(() async {
    final directory = Directory('.dart_tool/verdict_sync_type_checks');
    if (directory.existsSync()) directory.deleteSync(recursive: true);
    directory.createSync(recursive: true);
    final cases = {
      for (final entry in rejected.entries)
        'rejected_${entry.key}': entry.value,
      for (final entry in accepted.entries)
        'accepted_${entry.key}': entry.value,
    };
    for (final entry in cases.entries) {
      File('${directory.path}/${entry.key}.dart')
          .writeAsStringSync('$preamble  ${entry.value}\n}\n');
    }

    final result = await Process.run(Platform.resolvedExecutable,
        ['analyze', '--format=machine', directory.path]);
    errorsByCase = {for (final name in cases.keys) name: <String>[]};
    for (final line in '${result.stdout}\n${result.stderr}'.split('\n')) {
      final fields = line.split('|');
      if (fields.length < 4 || fields[0] != 'ERROR') continue;
      final name = fields[3].split('/').last.replaceAll('.dart', '');
      errorsByCase[name]?.add(fields[2]);
    }
  });

  for (final name in rejected.keys) {
    test('the analyzer rejects $name', () {
      expect(errorsByCase['rejected_$name'], isNotEmpty);
    });
  }

  for (final name in accepted.keys) {
    test('the analyzer accepts $name', () {
      expect(errorsByCase['accepted_$name'], isEmpty);
    });
  }
}
