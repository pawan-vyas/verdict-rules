import 'package:verdict_rules/verdict_rules.dart';

/// The synchronous [ProjectingRule]: adapts a [SyncRule] written against
/// `TInner` to run inside a synchronous composite built on `TOuter`.
///
/// Both forms agree, as every synchronous rule's must: [evaluate] returns
/// what [evaluateSync] returns, and never throws at the call.
class SyncProjectingRule<TOuter, TInner> implements SyncRule<TOuter> {
  @override
  final String name;

  @override
  final String? group;

  final SyncRule<TInner> _inner;
  final TInner Function(TOuter) _project;

  SyncProjectingRule(SyncRule<TInner> inner, TInner Function(TOuter) project)
      : name = inner.name,
        group = inner.group,
        _inner = inner,
        _project = project;

  @override
  RuleResult evaluateSync(TOuter context) =>
      _inner.evaluateSync(_project(context));

  @override
  Future<RuleResult> evaluate(TOuter context) async => evaluateSync(context);
}
