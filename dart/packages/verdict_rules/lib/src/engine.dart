import 'result.dart';
import 'rule.dart';

/// The rules an engine holds, in registration order, indexed by name and by
/// group once at construction -- the one lookup path [RulesEngine] and
/// `SyncRulesEngine` share. A later rule replaces an earlier one of the same
/// name; a rule with no group, or an empty one, is in no group.
///
/// Internal: not exported from the package library.
class RuleIndex<TRule extends Rule<Object?>> {
  /// Every held rule, in registration order -- an unmodifiable copy.
  final List<TRule> rules;
  final Map<String, TRule> _byName;
  final Map<String, List<TRule>> _byGroup;

  RuleIndex(List<TRule> rules)
      : rules = List.unmodifiable(rules),
        _byName = {for (final r in rules) r.name: r},
        _byGroup = _indexByGroup(rules);

  static Map<String, List<R>> _indexByGroup<R extends Rule<Object?>>(
      List<R> rules) {
    final byGroup = <String, List<R>>{};
    for (final rule in rules) {
      final group = rule.group;
      if (group != null && group.isNotEmpty) {
        byGroup.putIfAbsent(group, () => <R>[]).add(rule);
      }
    }
    return byGroup;
  }

  /// Every rule name, in registration order.
  Iterable<String> get ruleNames => _byName.keys;

  /// Every group label carried by at least one rule, in first-seen order.
  Iterable<String> get groupNames => _byGroup.keys;

  /// How many groups there are.
  int get groupCount => _byGroup.length;

  /// The rule with this name, or null.
  TRule? named(String name) => _byName[name];

  /// The rules carrying this label, in registration order -- never empty --
  /// or null.
  List<TRule>? group(String group) => _byGroup[group];
}

/// Holds a set of rules and answers questions about them.
///
/// The engine's run modes never short-circuit.
class RulesEngine<TContext> {
  final RuleIndex<Rule<TContext>> _index;

  RulesEngine(List<Rule<TContext>> rules) : _index = RuleIndex(rules);

  /// Every rule name registered here, in registration order.
  Iterable<String> get ruleNames => _index.ruleNames;

  /// Every group label carried by at least one rule, in first-seen order.
  Iterable<String> get groupNames => _index.groupNames;

  /// Evaluate every registered rule. Never short-circuits.
  Future<RunResult> runAll(TContext context) async {
    final results = <RuleResult>[];
    for (final rule in _index.rules) {
      results.add(await rule.evaluate(context));
    }
    return RunResult(passed: results.every((r) => r.passed), results: results);
  }

  /// Evaluate one rule by name, or return null if no such rule exists.
  ///
  /// Null means absent, never failed.
  Future<RuleResult?> tryRunNamed(
    String name,
    TContext context,
  ) async {
    final rule = _index.named(name);
    if (rule == null) return null;
    return rule.evaluate(context);
  }

  /// Evaluate exactly one rule, looked up by name.
  ///
  /// Throws [ArgumentError] if no rule has this name.
  Future<RuleResult> runNamed(String name, TContext context) async {
    final result = await tryRunNamed(name, context);
    if (result == null) {
      throw ArgumentError.value(name, 'name', 'No rule with this name');
    }
    return result;
  }

  /// Evaluate a group, or return null if no such group exists.
  ///
  /// Null means absent, never vacuously passed.
  Future<RunResult?> tryRunGroup(
    String group,
    TContext context,
  ) async {
    final rules = _index.group(group);
    if (rules == null) return null;
    final results = <RuleResult>[];
    for (final rule in rules) {
      results.add(await rule.evaluate(context));
    }
    return RunResult(passed: results.every((r) => r.passed), results: results);
  }

  /// Evaluate every rule sharing a group label. Never short-circuits.
  ///
  /// Throws [ArgumentError] if no rule carries this label.
  Future<RunResult> runGroup(String group, TContext context) async {
    final result = await tryRunGroup(group, context);
    if (result == null) {
      throw ArgumentError.value(group, 'group', 'No rules in this group');
    }
    return result;
  }

  @override
  String toString() =>
      'RulesEngine — ${_index.rules.length} rule(s), ${_index.groupCount} group(s)';
}
