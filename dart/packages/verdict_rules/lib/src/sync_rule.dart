import 'engine.dart';
import 'result.dart';
import 'rule.dart';

/// Signature of the predicate [SyncFunctionRule] wraps: decides at once.
///
/// An `async` function returns a `Future<PredicateOutcome>`, which is not a
/// [PredicateOutcome], so an asynchronous predicate cannot reach a
/// synchronous rule.
typedef SyncRulePredicate<TContext> = PredicateOutcome Function(
    TContext context);

/// A rule that evaluates without waiting. Also a [Rule], so it sits inside
/// any asynchronous composite, evaluator or engine unchanged.
///
/// The two forms agree: [evaluateSync] and [evaluate] return equal results
/// for the same context, and [evaluate] never throws at the call -- an
/// exception surfaces as a failed future, as [FunctionRule]'s does.
///
/// The synchronous composites, the evaluators' `evaluateSync` members and
/// [SyncRulesEngine] accept only this type, so a tree that could be pending
/// does not compile.
///
/// Declared `abstract interface class` for the same reason [Rule] is:
/// consumers implement it, they never extend it.
abstract interface class SyncRule<TContext> implements Rule<TContext> {
  /// Evaluate this rule against [context], returning at once. An exception
  /// propagates from this call.
  RuleResult evaluateSync(TContext context);
}

/// Wraps a plain synchronous predicate as a [SyncRule].
///
/// The synchronous sibling of [FunctionRule]. `TContext` is inferred from the
/// wrapped predicate's own parameter type.
class SyncFunctionRule<TContext> implements SyncRule<TContext> {
  @override
  final String name;

  @override
  final String? group;

  final SyncRulePredicate<TContext> _predicate;

  SyncFunctionRule(this.name, SyncRulePredicate<TContext> predicate,
      {this.group})
      : _predicate = predicate;

  /// Runs the wrapped predicate and builds this rule's own result -- the one
  /// place that owns [name].
  @override
  RuleResult evaluateSync(TContext context) {
    final outcome = _predicate(context);
    return RuleResult(
      ruleName: name,
      passed: outcome.passed,
      detail: outcome.detail,
      data: outcome.data,
    );
  }

  /// [evaluateSync] as a future; a throw fails the future.
  @override
  Future<RuleResult> evaluate(TContext context) async => evaluateSync(context);

  @override
  String toString() => group == null
      ? 'SyncFunctionRule "$name"'
      : 'SyncFunctionRule "$name" ($group)';
}

/// Composite that passes only if every sub-rule passes, evaluated
/// synchronously.
///
/// The synchronous sibling of [AndRule]: the same result, order,
/// short-circuit and vacuous result. Accepts only [SyncRule] sub-rules.
class SyncAndRule<TContext>
    implements SyncRule<TContext>, CompositeRule<TContext> {
  /// What an empty [SyncAndRule] evaluates to, the same as
  /// [AndRule.vacuousResult].
  static const bool vacuousResult = true;

  @override
  final String name;

  @override
  final String? group;

  final List<SyncRule<TContext>> _rules;

  /// An instance field, as in [AndRule]: a static member cannot use the
  /// class type parameter.
  final ShortCircuitEvaluator<TContext> _evaluator =
      ShortCircuitEvaluator<TContext>(stopOn: false);

  SyncAndRule(this.name, List<SyncRule<TContext>> rules, {this.group})
      : _rules = List.unmodifiable(rules);

  /// The sub-rules this composite evaluates, in order -- a copy taken at
  /// construction.
  @override
  List<SyncRule<TContext>> get subRules => _rules;

  /// Evaluates sub-rules in order, stopping at the first failure, and
  /// returns at once.
  @override
  RuleResult evaluateSync(TContext context) =>
      _evaluator.evaluateSync(name, _rules, context);

  /// [evaluateSync] as a future that completes once; a throw fails it.
  @override
  Future<RuleResult> evaluate(TContext context) async => evaluateSync(context);

  @override
  String toString() {
    final groupSuffix = group == null ? '' : ' ($group)';
    return 'SyncAndRule "$name"$groupSuffix — ${_rules.length} sub-rule(s)';
  }
}

/// Composite that passes as soon as any sub-rule passes, evaluated
/// synchronously.
///
/// The synchronous sibling of [OrRule]: the same result, order,
/// short-circuit and vacuous result. Accepts only [SyncRule] sub-rules.
class SyncOrRule<TContext>
    implements SyncRule<TContext>, CompositeRule<TContext> {
  /// What an empty [SyncOrRule] evaluates to, the same as
  /// [OrRule.vacuousResult].
  static const bool vacuousResult = false;

  @override
  final String name;

  @override
  final String? group;

  final List<SyncRule<TContext>> _rules;

  /// An instance field, as in [AndRule]: a static member cannot use the
  /// class type parameter.
  final ShortCircuitEvaluator<TContext> _evaluator =
      ShortCircuitEvaluator<TContext>(stopOn: true);

  SyncOrRule(this.name, List<SyncRule<TContext>> rules, {this.group})
      : _rules = List.unmodifiable(rules);

  /// The sub-rules this composite evaluates, in order -- a copy taken at
  /// construction.
  @override
  List<SyncRule<TContext>> get subRules => _rules;

  /// Evaluates sub-rules in order, stopping at the first pass, and returns
  /// at once.
  @override
  RuleResult evaluateSync(TContext context) =>
      _evaluator.evaluateSync(name, _rules, context);

  /// [evaluateSync] as a future that completes once; a throw fails it.
  @override
  Future<RuleResult> evaluate(TContext context) async => evaluateSync(context);

  @override
  String toString() {
    final groupSuffix = group == null ? '' : ' ($group)';
    return 'SyncOrRule "$name"$groupSuffix — ${_rules.length} sub-rule(s)';
  }
}

/// Composite that passes exactly when its one wrapped synchronous rule
/// fails, evaluated synchronously.
///
/// The synchronous sibling of [NotRule], with the same result.
class SyncNotRule<TContext>
    implements SyncRule<TContext>, CompositeRule<TContext> {
  @override
  final String name;

  @override
  final String? group;

  final SyncRule<TContext> _rule;

  final List<SyncRule<TContext>> _subRules;

  SyncNotRule(this.name, SyncRule<TContext> rule, {this.group})
      : _rule = rule,
        _subRules = List.unmodifiable([rule]);

  /// The one negated rule, as a list, built once at construction.
  @override
  List<SyncRule<TContext>> get subRules => _subRules;

  /// Evaluates the wrapped rule and inverts its verdict; `decidedBy` is the
  /// one inner result, in both directions.
  @override
  RuleResult evaluateSync(TContext context) {
    final inner = _rule.evaluateSync(context);
    return RuleResult(
      ruleName: name,
      passed: !inner.passed,
      subResults: [inner],
      decidedByIndices: [0],
    );
  }

  /// [evaluateSync] as a future that completes once; a throw fails it.
  @override
  Future<RuleResult> evaluate(TContext context) async => evaluateSync(context);

  @override
  String toString() =>
      group == null ? 'SyncNotRule "$name"' : 'SyncNotRule "$name" ($group)';
}

/// Holds a set of synchronous rules and answers questions about them at
/// once.
///
/// The synchronous sibling of [RulesEngine]: the same three run modes,
/// lookups and results, over [SyncRule] only, so no run can meet a pending
/// rule. The run modes never short-circuit, and a rule's exception
/// propagates from the call. The same rules also fit a [RulesEngine], for an
/// asynchronous run.
class SyncRulesEngine<TContext> {
  final RuleIndex<SyncRule<TContext>> _index;

  SyncRulesEngine(List<SyncRule<TContext>> rules) : _index = RuleIndex(rules);

  /// Every rule name registered here, in registration order.
  Iterable<String> get ruleNames => _index.ruleNames;

  /// Every group label carried by at least one rule, in first-seen order.
  Iterable<String> get groupNames => _index.groupNames;

  /// Evaluate every registered rule. Never short-circuits.
  RunResult runAllSync(TContext context) => _run(_index.rules, context);

  /// Evaluate one rule by name, or return null if no such rule exists.
  ///
  /// Null means absent, never failed.
  RuleResult? tryRunNamedSync(String name, TContext context) =>
      _index.named(name)?.evaluateSync(context);

  /// Evaluate exactly one rule, looked up by name.
  ///
  /// Throws [ArgumentError] if no rule has this name.
  RuleResult runNamedSync(String name, TContext context) =>
      tryRunNamedSync(name, context) ??
      (throw ArgumentError.value(name, 'name', 'No rule with this name'));

  /// Evaluate a group, or return null if no such group exists.
  ///
  /// Null means absent, never vacuously passed.
  RunResult? tryRunGroupSync(String group, TContext context) {
    final rules = _index.group(group);
    return rules == null ? null : _run(rules, context);
  }

  /// Evaluate every rule sharing a group label. Never short-circuits.
  ///
  /// Throws [ArgumentError] if no rule carries this label.
  RunResult runGroupSync(String group, TContext context) =>
      tryRunGroupSync(group, context) ??
      (throw ArgumentError.value(group, 'group', 'No rules in this group'));

  static RunResult _run<TContext>(
      List<SyncRule<TContext>> rules, TContext context) {
    final results = [for (final rule in rules) rule.evaluateSync(context)];
    return RunResult(passed: results.every((r) => r.passed), results: results);
  }

  @override
  String toString() =>
      'SyncRulesEngine — ${_index.rules.length} rule(s), ${_index.groupCount} group(s)';
}
