/// The shared fixture a second time, through the synchronous build: every
/// verdict the fixture states holds, and every result -- the composite, every
/// run mode, every lookup -- equals the asynchronous build's, field by field.
/// The asynchronous build is pinned to every fixture field in
/// graduation_verdict_test.dart, so equality pins the synchronous one to the
/// same values.
library;

import 'dart:convert';
import 'dart:io';

import 'package:graduation_verdict/graduation_verdict.dart';
import 'package:test/test.dart';
import 'package:verdict_rules/verdict_rules.dart';

final _fixtures =
    Directory('${Directory.current.path}/../../../fixtures/graduation_verdict')
        .absolute
        .path;
final _curriculum = loadCurriculum('$_fixtures/policies.json');
final _students = loadStudents('$_fixtures/students.json');
final _edgeCases =
    jsonDecode(File('$_fixtures/edge_cases.json').readAsStringSync())
        as Map<String, Object?>;

String _shape(RuleResult r) =>
    '${r.ruleName}:${r.passed}:${r.detail}:${r.decidedByIndices}'
    '(${r.subResults.map(_shape).join(';')})';

String _runShape(RunResult run) =>
    '${run.passed}|${run.results.map(_shape).join('|')}';

Future<void> _expectSame(
    List<SubjectPolicy> policies, int minimum, Context student) async {
  final (engine, graduates) = buildGraduationCheck(policies, minimum);
  final (syncEngine, syncGraduates) =
      buildGraduationCheckSync(policies, minimum);

  expect(_shape(syncGraduates.evaluateSync(student)),
      _shape(await graduates.evaluate(student)));
  expect(_shape(await syncGraduates.evaluate(student)),
      _shape(await graduates.evaluate(student)));
  expect(_runShape(syncEngine.runAllSync(student)),
      _runShape(await engine.runAll(student)));
  expect(syncEngine.ruleNames, engine.ruleNames);
  expect(syncEngine.groupNames, engine.groupNames);
  for (final group in engine.groupNames) {
    expect(_runShape(syncEngine.runGroupSync(group, student)),
        _runShape(await engine.runGroup(group, student)));
  }
  for (final name in engine.ruleNames) {
    expect(_shape(syncEngine.runNamedSync(name, student)),
        _shape(await engine.runNamed(name, student)));
  }
  expect(syncEngine.tryRunGroupSync('no_such_group', student), isNull);
  expect(syncEngine.tryRunNamedSync('NO_SUCH_RULE', student), isNull);
  expect(() => syncEngine.runGroupSync('no_such_group', student),
      throwsArgumentError);
  expect(() => syncEngine.runNamedSync('NO_SUCH_RULE', student),
      throwsArgumentError);
}

void main() {
  for (final MapEntry(key: studentId, value: record) in _students.entries) {
    test('$studentId matches the fixture and the asynchronous build', () async {
      final (_, graduates) =
          buildGraduationCheckSync(_curriculum.$1, _curriculum.$2);

      final result = graduates.evaluateSync(record.context);

      expect(result.passed, record.expected['passed']);
      expect(result.subResults, hasLength(record.expected['rules_evaluated']));
      expect(result.leaves.map((l) => l.ruleName), record.expected['leaves']);
      await _expectSame(_curriculum.$1, _curriculum.$2, record.context);
    });
  }

  for (final MapEntry(key: caseName, value: raw) in _edgeCases.entries) {
    test('edge case $caseName matches', () async {
      final testCase = raw as Map<String, Object?>;
      final (policies, minimum) =
          curriculumFromJson(testCase['curriculum'] as Map<String, Object?>);
      final student =
          contextFromJson(testCase['student'] as Map<String, Object?>);
      final expected = testCase['expected'] as Map<String, Object?>;

      expect(
          buildGraduationCheckSync(policies, minimum)
              .$2
              .evaluateSync(student)
              .passed,
          expected['passed']);
      await _expectSame(policies, minimum, student);
    });
  }

  test('an unknown subject type throws', () {
    final math = _curriculum.$1.firstWhere((p) => p.subjectId == 'MATH101');
    expect(
        () => ruleForSubjectSync(SubjectPolicy(
            subjectId: math.subjectId,
            subjectType: 'portfolio',
            writtenMinPct: math.writtenMinPct)),
        throwsArgumentError);
  });
}
