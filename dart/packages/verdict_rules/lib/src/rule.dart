import 'result.dart';
import 'sync_rule.dart';

/// The context passed to every rule when no more specific type is declared.
typedef Context = Map<String, Object?>;

/// The contract every rule satisfies, generic over the context it reads from.
///
/// Declared `abstract interface class`: consumers implement it, they never
/// extend it.
abstract interface class Rule<TContext> {
  /// Unique identifier for this rule, used for engine lookups and to attribute
  /// a [RuleResult] back to its source.
  String get name;

  /// Optional group label. Rules sharing one can be run together.
  String? get group;

  /// Evaluate this rule against [context].
  Future<RuleResult> evaluate(TContext context);
}

/// A rule built from other rules, whose parts can be read without evaluating
/// it.
///
/// Satisfied by [AndRule], [OrRule] and [NotRule] -- and, deliberately, by a
/// consumer's own composite. That is the point of putting this on an interface
/// rather than on the three built-in classes: one walk reaches a combinator
/// this package never saw, where an `is`-chain over concrete classes silently
/// walks past it and reports the rules inside it as absent.
///
/// A leaf rule does not implement this, so "is this structure, or a terminal
/// check" is answerable without naming concrete classes:
///
/// ```dart
/// List<String> leafNames<T>(Rule<T> rule) => rule is CompositeRule<T>
///     ? rule.subRules.expand(leafNames<T>).toList()
///     : [rule.name];
/// ```
///
/// Describes a rule tree, before anything is evaluated. It makes no claim
/// about what ran -- that is [RuleResult.subResults]' job, and the two differ
/// precisely because a composite short-circuits.
///
/// Declared `abstract interface class` for the same reason [Rule] is:
/// consumers implement it, they never extend it.
abstract interface class CompositeRule<TContext> implements Rule<TContext> {
  /// The rules this composite is built from, in evaluation order: exactly one
  /// for a negation, and empty for a vacuous [AndRule]/[OrRule], which is a
  /// valid composite with no parts.
  List<Rule<TContext>> get subRules;
}

/// What a [RulePredicate] reports back to the [FunctionRule] wrapping it.
///
/// Deliberately carries no name -- a predicate has no legitimate reason to
/// restate a name that is already fixed, once, on the [FunctionRule]
/// wrapping it; nothing else ever attributes a [RuleResult] to the wrong
/// rule. Carries no `group` either, and never will: if [RuleResult] ever
/// grows a `group` field, it stays exclusively sourced from
/// [FunctionRule.group], the same way `name` already is, rather than
/// reopening a path for a predicate to diverge on it.
class PredicateOutcome {
  /// Whether the predicate's own condition was satisfied.
  final bool passed;

  /// Optional human-readable explanation. Empty when there is nothing
  /// beyond the boolean.
  final String detail;

  /// Optional payload; opaque to this package.
  final Object? data;

  const PredicateOutcome(this.passed, {this.detail = '', this.data});

  @override
  String toString() => detail.isEmpty
      ? (passed ? 'PASS' : 'FAIL')
      : '${passed ? 'PASS' : 'FAIL'} ($detail)';
}

/// Signature of the predicate [FunctionRule] wraps.
///
/// Reports a [PredicateOutcome] -- never a [RuleResult] directly. The
/// predicate has no way to construct a [RuleResult] itself, which is what
/// keeps `FunctionRule.name` the single source of truth for the result's
/// own `ruleName`; see [PredicateOutcome] for why.
typedef RulePredicate<TContext> = Future<PredicateOutcome> Function(
    TContext context);

/// Wraps a plain async predicate as a [Rule].
///
/// `TContext` is inferred from the wrapped predicate's own parameter type.
class FunctionRule<TContext> implements Rule<TContext> {
  @override
  final String name;

  @override
  final String? group;

  final RulePredicate<TContext> _predicate;

  FunctionRule(this.name, RulePredicate<TContext> predicate, {this.group})
      : _predicate = predicate;

  /// Runs the wrapped predicate and builds this rule's own result.
  ///
  /// Not a pass-through: the predicate reports only a [PredicateOutcome], so
  /// this is the one place that owns [name], built fresh from it on every
  /// call.
  @override
  Future<RuleResult> evaluate(TContext context) async {
    final outcome = await _predicate(context);
    return RuleResult(
      ruleName: name,
      passed: outcome.passed,
      detail: outcome.detail,
      data: outcome.data,
    );
  }

  @override
  String toString() =>
      group == null ? 'FunctionRule "$name"' : 'FunctionRule "$name" ($group)';
}

/// Decides, after one more sub-rule has been evaluated, whether a
/// [SequentialEvaluator] should stop.
///
/// Invoked once per step -- once per sub-rule evaluated -- never as a
/// one-shot classifier of the whole run. Not parameterized by any context
/// type: it only ever reads [RuleResult]/counts, never the evaluation
/// context itself.
///
/// Returns `true`/`false` to stop now with that verdict, or `null` to keep
/// evaluating the next sub-rule.
typedef StepDecider = bool? Function(
  RuleResult latest,
  List<RuleResult> soFar,
  int total,
);

/// Evaluates a list of sub-rules sequentially against one context, letting
/// a [StepDecider] choose when to stop.
///
/// Composable -- hold one as a field and delegate to it, the same way
/// [FunctionRule] holds a predicate. This is the one true sequential,
/// [RuleResult.subResults]-correct implementation in this package;
/// [ShortCircuitEvaluator] is built on top of it rather than reimplementing
/// it, and a custom composite should do the same rather than hand-rolling
/// its own loop.
class SequentialEvaluator<TContext> {
  final StepDecider _decider;
  final bool _vacuousResult;

  /// - [decider]: called once per sub-rule evaluated, see [StepDecider].
  /// - [vacuousResult]: what to report when `rules` is empty, or when
  ///   [decider] never resolves to anything but `null` even after every
  ///   sub-rule has been evaluated. Independent of [decider] -- not every
  ///   decider's own exhaustion behavior generalizes to the zero-iteration
  ///   case (a fixed threshold like "at least N" does not derive this from
  ///   any single fact the decider closes over).
  SequentialEvaluator(
      {required StepDecider decider, required bool vacuousResult})
      : _decider = decider,
        _vacuousResult = vacuousResult;

  /// Evaluates every rule in [rules], in order, against [context], stopping
  /// as soon as this evaluator's own [StepDecider] returns a non-null
  /// verdict.
  ///
  /// Returns a [RuleResult] named [name], whose [RuleResult.subResults] is
  /// exactly the sub-results actually produced -- every one of them when
  /// [rules] is exhausted without an early stop, or every one up to and
  /// including the sub-result that triggered an early stop.
  Future<RuleResult> evaluate(
    String name,
    List<Rule<TContext>> rules,
    TContext context,
  ) =>
      _evaluateSteps(
          _decider, _vacuousResult, _genericResult, name, rules, context);

  /// The synchronous form of [evaluate]: the same result, order,
  /// short-circuit and vacuous result, from the same decider and the same
  /// result builder, returned at once. An exception from a sub-rule
  /// propagates from this call.
  RuleResult evaluateSync(
    String name,
    List<SyncRule<TContext>> rules,
    TContext context,
  ) =>
      _evaluateStepsSync(
          _decider, _vacuousResult, _genericResult, name, rules, context);

  @override
  String toString() => 'SequentialEvaluator<$TContext>';
}

/// Builds a composite's result from what its sequential loop produced: its
/// name, the sub-results in order, the verdict, and how many sub-rules there
/// were.
typedef _ResultBuilder = RuleResult Function(
  String name,
  List<RuleResult> soFar,
  bool passed,
  int total,
);

/// The one sequential loop behind [SequentialEvaluator] and
/// [ShortCircuitEvaluator]: evaluates [rules] in order until [decider]
/// decides or the list is exhausted, then hands what ran to [build], so each
/// evaluator builds its result once, inside this one async function.
Future<RuleResult> _evaluateSteps<TContext>(
  StepDecider decider,
  bool vacuousResult,
  _ResultBuilder build,
  String name,
  List<Rule<TContext>> rules,
  TContext context,
) async {
  // Checked before the loop, not derived from a post-loop fallback
  // indexing the last evaluated result -- an empty list has no last
  // element, so this must be an independent branch, not a special case
  // of the one below.
  if (rules.isEmpty) {
    return build(name, const [], vacuousResult, 0);
  }

  final soFar = <RuleResult>[];
  for (final rule in rules) {
    final latest = await rule.evaluate(context);
    soFar.add(latest);
    final early = decider(latest, soFar, rules.length);
    if (early != null) {
      return build(name, soFar, early, rules.length);
    }
  }
  final decided = decider(soFar.last, soFar, rules.length);
  return build(name, soFar, decided ?? vacuousResult, rules.length);
}

/// The synchronous twin of [_evaluateSteps]: the same loop, the same decider
/// and the same builder, over synchronous rules, without a future.
RuleResult _evaluateStepsSync<TContext>(
  StepDecider decider,
  bool vacuousResult,
  _ResultBuilder build,
  String name,
  List<SyncRule<TContext>> rules,
  TContext context,
) {
  if (rules.isEmpty) {
    return build(name, const [], vacuousResult, 0);
  }

  final soFar = <RuleResult>[];
  for (final rule in rules) {
    final latest = rule.evaluateSync(context);
    soFar.add(latest);
    final early = decider(latest, soFar, rules.length);
    if (early != null) {
      return build(name, soFar, early, rules.length);
    }
  }
  final decided = decider(soFar.last, soFar, rules.length);
  return build(name, soFar, decided ?? vacuousResult, rules.length);
}

/// [SequentialEvaluator]'s result. Generic default, correct for a custom
/// decider with no simpler shortcut available: decided with items still
/// unevaluated -> just the one that flipped it; decided only once everything
/// was seen (or there was nothing to see) -> all of them. Provably wrong for
/// [ShortCircuitEvaluator] specifically, which builds its own result using
/// the one extra fact (stopOn) a fully generic decider has no access to.
RuleResult _genericResult(
  String name,
  List<RuleResult> soFar,
  bool passed,
  int total,
) =>
    RuleResult(
      ruleName: name,
      passed: passed,
      subResults: soFar,
      decidedByIndices: soFar.length < total
          ? <int>[soFar.length - 1]
          : <int>[for (var i = 0; i < soFar.length; i++) i],
    );

/// Stops at the first sub-rule whose own [RuleResult.passed] equals
/// [stopOn] -- the shape [AndRule]/[OrRule] both are.
///
/// Wraps [SequentialEvaluator] internally; a caller never needs to know
/// that type exists unless it needs more than this covers (a
/// running-history-dependent decision, which this type's own decider
/// cannot express -- compose [SequentialEvaluator] directly for that
/// instead).
class ShortCircuitEvaluator<TContext> {
  final bool _stopOn;
  final StepDecider _decider;
  final _ResultBuilder _build;

  /// [stopOn] is the [RuleResult.passed] value that ends evaluation early.
  /// The empty-list result (`!stopOn`) is not a second, independently-set
  /// argument -- it is the same fact the exhaustion case already computes,
  /// so stating it twice could only ever agree or silently contradict it.
  ShortCircuitEvaluator({required bool stopOn})
      : _stopOn = stopOn,
        _decider = ((latest, soFar, total) {
          if (latest.passed == stopOn) return stopOn;
          return soFar.length == total ? !stopOn : null;
        }),
        // The trigger was found if and only if the last evaluated
        // sub-result's own `passed` equals `stopOn`, regardless of where it
        // landed; otherwise every evaluated child (none, when vacuous)
        // explains the verdict.
        _build = ((name, soFar, passed, total) {
          final evaluated = soFar.length;
          final triggered = evaluated > 0 && soFar.last.passed == stopOn;
          return RuleResult(
            ruleName: name,
            passed: passed,
            subResults: soFar,
            decidedByIndices: triggered
                ? <int>[evaluated - 1]
                : <int>[for (var i = 0; i < evaluated; i++) i],
          );
        });

  /// See [SequentialEvaluator.evaluate] -- same result, except
  /// [RuleResult.decidedBy]
  /// is recomputed here rather than trusting [SequentialEvaluator]'s own
  /// generic rule.
  ///
  /// That generic rule can't distinguish "found the trigger, which
  /// happened to be the last item evaluated" from "genuinely exhausted
  /// every item without ever finding it" using count alone -- an
  /// [AndRule] failing on its *last* sub-rule has
  /// `subResults.length == total` exactly like a genuine full pass does.
  /// [_stopOn] is the one extra fact that tells them apart.
  Future<RuleResult> evaluate(
    String name,
    List<Rule<TContext>> rules,
    TContext context,
  ) =>
      _evaluateSteps(_decider, !_stopOn, _build, name, rules, context);

  /// The synchronous form of [evaluate]: the same result, with
  /// [RuleResult.decidedBy] recomputed from `stopOn` by the same builder,
  /// returned at once. An exception from a sub-rule propagates from this
  /// call.
  RuleResult evaluateSync(
    String name,
    List<SyncRule<TContext>> rules,
    TContext context,
  ) =>
      _evaluateStepsSync(_decider, !_stopOn, _build, name, rules, context);

  @override
  String toString() => 'ShortCircuitEvaluator<$TContext> (stopOn: $_stopOn)';
}

/// Composite that passes only if every sub-rule passes.
///
/// Short-circuits on the first failing sub-rule. An empty list passes
/// vacuously. Composes a single [ShortCircuitEvaluator] rather than
/// implementing evaluation itself -- see that type and [SequentialEvaluator]
/// for the one place short-circuiting/[RuleResult.subResults]/vacuous-truth
/// are actually implemented.
///
/// Every sub-rule must be a [Rule] of the exact same `TContext`.
class AndRule<TContext> implements CompositeRule<TContext> {
  /// What an empty [AndRule] evaluates to -- pinned, not wired into
  /// construction ([ShortCircuitEvaluator] derives this internally from
  /// `stopOn`).
  static const bool vacuousResult = true;

  @override
  final String name;

  @override
  final String? group;

  final List<Rule<TContext>> _rules;

  @override
  List<Rule<TContext>> get subRules => _rules;

  /// The one true implementation this composite forwards to.
  ///
  /// An instance field, not a shared static one: Dart does not allow a
  /// generic class's static member to reference that class's own type
  /// parameter (unlike C#'s per-closed-type statics, or Python's
  /// erased-generics class attribute), so each [AndRule] instance builds
  /// its own. Harmless -- [ShortCircuitEvaluator] is stateless beyond the
  /// `decider` it closes over, so this costs one extra allocation per
  /// [AndRule] constructed, not a behavior difference.
  final ShortCircuitEvaluator<TContext> _evaluator =
      ShortCircuitEvaluator<TContext>(stopOn: false);

  AndRule(this.name, List<Rule<TContext>> rules,
      {this.group}) // Copied, not aliased: a caller retaining the list it passed could
      // otherwise change this composite's sub-rules, and its verdict,
      // after construction. Matches RulesEngine's own idiom.
      : _rules = List.unmodifiable(rules);

  @override
  Future<RuleResult> evaluate(TContext context) =>
      _evaluator.evaluate(name, _rules, context);

  @override
  String toString() {
    final groupSuffix = group == null ? '' : ' ($group)';
    return 'AndRule "$name"$groupSuffix — ${_rules.length} sub-rule(s)';
  }
}

/// Composite that passes as soon as any sub-rule passes.
///
/// Short-circuits on the first passing sub-rule. An empty list fails
/// vacuously. The same same-`TContext` requirement across sub-rules applies
/// here too. Composes a single [ShortCircuitEvaluator], the same way
/// [AndRule] does with the opposite `stopOn`.
class OrRule<TContext> implements CompositeRule<TContext> {
  /// What an empty [OrRule] evaluates to -- pinned, not wired into
  /// construction. See [AndRule.vacuousResult].
  static const bool vacuousResult = false;

  @override
  final String name;

  @override
  final String? group;

  final List<Rule<TContext>> _rules;

  @override
  List<Rule<TContext>> get subRules => _rules;

  /// See [AndRule._evaluator] for why this is an instance field, not a
  /// shared static one.
  final ShortCircuitEvaluator<TContext> _evaluator =
      ShortCircuitEvaluator<TContext>(stopOn: true);

  OrRule(this.name, List<Rule<TContext>> rules,
      {this.group}) // Copied, not aliased: a caller retaining the list it passed could
      // otherwise change this composite's sub-rules, and its verdict,
      // after construction. Matches RulesEngine's own idiom.
      : _rules = List.unmodifiable(rules);

  @override
  Future<RuleResult> evaluate(TContext context) =>
      _evaluator.evaluate(name, _rules, context);

  @override
  String toString() {
    final groupSuffix = group == null ? '' : ' ($group)';
    return 'OrRule "$name"$groupSuffix — ${_rules.length} sub-rule(s)';
  }
}

/// Composite that passes exactly when its one wrapped rule fails.
///
/// No [SequentialEvaluator]/[ShortCircuitEvaluator] composed in -- one
/// child, no sequence to iterate, so that machinery would be indirection
/// for nothing it uses.
class NotRule<TContext> implements CompositeRule<TContext> {
  @override
  final String name;

  @override
  final String? group;

  final Rule<TContext> _rule;

  final List<Rule<TContext>> _subRules;

  NotRule(this.name, Rule<TContext> rule, {this.group})
      : _rule = rule,
        _subRules = List.unmodifiable([rule]);

  /// The one negated rule, as a list.
  ///
  /// Exactly one part, always, built once at construction. Named the same as
  /// every other composite's so a walk over a rule tree needs no knowledge of
  /// which composite it is holding.
  @override
  List<Rule<TContext>> get subRules => _subRules;

  /// Evaluates the wrapped rule and inverts its verdict.
  ///
  /// `subResults` is the one-element `[inner]`, truthfully -- never
  /// flattened away. An empty `subResults` has to mean *only* "this is a
  /// leaf," never also "this is a composite hiding its own structure" --
  /// that guarantee is what makes [RuleResult.leaves]/
  /// [RuleResult.failingLeaves] safe to call on any [RuleResult] at all, so
  /// [NotRule] doesn't get to special-case it away just because a failed
  /// [NotRule]'s own `failingLeaves` can otherwise read as misleadingly
  /// empty (the cause is a pass, not a failure). `decidedBy` is the one
  /// inner result unconditionally, in both directions -- correct either way, since
  /// "inner passed" is genuinely why a failing [NotRule] failed, not an
  /// inconsistency.
  @override
  Future<RuleResult> evaluate(TContext context) async {
    final inner = await _rule.evaluate(context);
    return RuleResult(
      ruleName: name,
      passed: !inner.passed,
      subResults: [inner],
      decidedByIndices: [0],
    );
  }

  @override
  String toString() =>
      group == null ? 'NotRule "$name"' : 'NotRule "$name" ($group)';
}
