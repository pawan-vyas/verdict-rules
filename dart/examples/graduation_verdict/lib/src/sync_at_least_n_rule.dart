import 'package:verdict_rules/verdict_rules.dart';

import 'at_least_n_rule.dart';

/// The synchronous [AtLeastNRule]: the same evaluator, through
/// [SequentialEvaluator.evaluateSync].
///
/// Both forms agree, as every synchronous rule's must: [evaluate] returns
/// what [evaluateSync] returns, and never throws at the call.
class SyncAtLeastNRule implements SyncRule<Context> {
  @override
  final String name;

  @override
  final String? group;

  final List<SyncRule<Context>> _rules;
  final int _minimum;
  final SequentialEvaluator<Context> _evaluator;

  SyncAtLeastNRule(this.name, List<SyncRule<Context>> rules, int minimum,
      {this.group})
      : _rules = List.unmodifiable(rules),
        _minimum = minimum,
        _evaluator = atLeastNEvaluator(minimum);

  @override
  RuleResult evaluateSync(Context context) {
    final result = _evaluator.evaluateSync(name, _rules, context);
    final passedCount = result.subResults.where((r) => r.passed).length;
    return RuleResult(
      ruleName: result.ruleName,
      passed: result.passed,
      detail: '$passedCount of ${_rules.length} passed, needed $_minimum',
      subResults: result.subResults,
      decidedByIndices: result.decidedByIndices,
    );
  }

  @override
  Future<RuleResult> evaluate(Context context) async => evaluateSync(context);
}
