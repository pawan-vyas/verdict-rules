/// The same graduation verdict as `buildGraduationCheck`, built from the
/// synchronous rule family.
///
/// Every check in this example only reads its context, so the whole decision
/// also builds from [SyncFunctionRule], [SyncAndRule]/[SyncOrRule],
/// [SyncAtLeastNRule] and [SyncRulesEngine], evaluated with `evaluateSync`
/// and the engine's synchronous run modes. The test suite runs the shared
/// fixture through both builds and requires identical results.
library;

import 'package:verdict_rules/verdict_rules.dart';

import 'subject_policy.dart';
import 'sync_at_least_n_rule.dart';

Map<String, Object?> _subject(Context context, SubjectPolicy policy) =>
    (context['scores'] as Map<String, Object?>)[policy.subjectId]
        as Map<String, Object?>;

SyncRulePredicate<Context> _written(SubjectPolicy policy) => (context) {
      final pct = _subject(context, policy)['written_pct'] as double;
      return PredicateOutcome(pct >= policy.writtenMinPct,
          detail: '$pct vs ${policy.writtenMinPct}');
    };

SyncRulePredicate<Context> _practical(SubjectPolicy policy) => (context) {
      final pct = _subject(context, policy)['practical_pct'] as double;
      return PredicateOutcome(pct >= policy.practicalMinPct!,
          detail: '$pct vs ${policy.practicalMinPct}');
    };

SyncRulePredicate<Context> _exemption(SubjectPolicy policy) =>
    (context) => PredicateOutcome(
        _subject(context, policy)['has_exemption'] as bool? ?? false);

/// One builder per subject type, keyed by the value itself.
final _syncSubjectRuleBuilders =
    <String, SyncRule<Context> Function(SubjectPolicy, String, String)>{
  'vocational': (policy, sid, group) => SyncAndRule(
        sid,
        [
          SyncFunctionRule('$sid:written', _written(policy)),
          SyncFunctionRule('$sid:practical', _practical(policy)),
        ],
        group: group,
      ),
  'language': (policy, sid, group) => policy.exemptionAllowed
      ? SyncOrRule(
          sid,
          [
            SyncFunctionRule('$sid:written', _written(policy)),
            SyncFunctionRule('$sid:exemption', _exemption(policy)),
          ],
          group: group,
        )
      : SyncFunctionRule(sid, _written(policy), group: group),
  'academic': (policy, sid, group) =>
      SyncFunctionRule(sid, _written(policy), group: group),
};

/// The synchronous `ruleForSubject`: the same shape per subject type.
///
/// Throws [ArgumentError] for an unknown subject type.
SyncRule<Context> ruleForSubjectSync(SubjectPolicy policy) {
  final builder = _syncSubjectRuleBuilders[policy.subjectType];
  if (builder == null) {
    throw ArgumentError.value(policy.subjectType, 'subjectType',
        "unknown subjectType for subject '${policy.subjectId}'");
  }
  return builder(
      policy, policy.subjectId, policy.isElective ? 'elective' : 'core');
}

/// The synchronous `buildGraduationCheck`: the same engine and composite,
/// from synchronous rules.
(SyncRulesEngine<Context>, SyncAndRule<Context>) buildGraduationCheckSync(
    List<SubjectPolicy> policies, int electiveMinimum) {
  final subjectRules = policies.map(ruleForSubjectSync).toList();
  final graduates = SyncAndRule<Context>('graduates', [
    SyncAndRule('all_core_subjects_pass',
        subjectRules.where((r) => r.group == 'core').toList()),
    SyncAtLeastNRule(
        'elective_requirement',
        subjectRules.where((r) => r.group == 'elective').toList(),
        electiveMinimum),
    SyncFunctionRule(
        'cgpa_met',
        (c) => PredicateOutcome(
            (c['cgpa'] as double) >= (c['cgpa_floor'] as double))),
    SyncFunctionRule(
        'attendance_met',
        (c) => PredicateOutcome((c['attendance_pct'] as double) >=
            (c['attendance_floor'] as double))),
  ]);
  return (SyncRulesEngine(subjectRules), graduates);
}
