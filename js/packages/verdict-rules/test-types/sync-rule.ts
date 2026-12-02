/**
 * Type-level proof that the synchronous family accepts only synchronous rules
 * and predicates. Checked by `npm run typecheck` (tsconfig.types.json), never
 * run: every `@ts-expect-error` line must fail to type-check, or tsc reports
 * the directive as unused and the typecheck fails.
 */
import {
  AndRule,
  FunctionRule,
  type Rule,
  type RuleResult,
  type RunResult,
  SequentialEvaluator,
  ShortCircuitEvaluator,
  SyncAndRule,
  SyncFunctionRule,
  SyncNotRule,
  SyncOrRule,
  type SyncRule,
  SyncRulesEngine,
} from "../src/index.js";

const asyncLeaf = new FunctionRule<number>("async", async (n) => ({ passed: n > 0 }));
const syncLeaf = new SyncFunctionRule<number>("sync", (n) => ({ passed: n > 0 }));
const decider = () => undefined;

// Rejected: an asynchronous predicate given to SyncFunctionRule.
// @ts-expect-error Promise<{ passed: boolean }> is not a PredicateOutcome
new SyncFunctionRule<number>("x", async (n) => ({ passed: n > 0 }));

// Rejected: a predicate returning a bare boolean (no shorthand).
// @ts-expect-error boolean is not a PredicateOutcome
new SyncFunctionRule<number>("x", (n) => n > 0);

// Rejected: an asynchronous rule inside a synchronous composite.
// @ts-expect-error FunctionRule has no evaluateSync
new SyncAndRule<number>("x", [syncLeaf, asyncLeaf]);
// @ts-expect-error FunctionRule has no evaluateSync
new SyncOrRule<number>("x", [asyncLeaf]);
// @ts-expect-error FunctionRule has no evaluateSync
new SyncNotRule<number>("x", asyncLeaf);
// @ts-expect-error an AndRule is asynchronous even when its parts are not
new SyncAndRule<number>("x", [new AndRule<number>("y", [syncLeaf])]);

// Rejected: an asynchronous rule passed to an evaluator's synchronous member or the synchronous engine.
// @ts-expect-error FunctionRule has no evaluateSync
new ShortCircuitEvaluator(false).evaluateSync<number>("x", [asyncLeaf], 0);
// @ts-expect-error FunctionRule has no evaluateSync
new SequentialEvaluator(decider, true).evaluateSync<number>("x", [asyncLeaf], 0);
// @ts-expect-error FunctionRule has no evaluateSync
new SyncRulesEngine<number>([asyncLeaf]);

// Rejected: a value typed as an asynchronous rule widened into a synchronous position.
const widened: Rule<number> = syncLeaf;
// @ts-expect-error Rule<number> has no evaluateSync
const narrowed: SyncRule<number> = widened;

// Accepted: synchronous trees return a RuleResult directly.
const direct: RuleResult = new SyncAndRule<number>("x", [syncLeaf, new SyncNotRule<number>("n", syncLeaf)]).evaluateSync(1);
const fromEvaluator: RuleResult = new ShortCircuitEvaluator(false).evaluateSync("x", [syncLeaf], 1);
const fromSequential: RuleResult = new SequentialEvaluator(decider, true).evaluateSync("x", [syncLeaf], 1);
const run: RunResult = new SyncRulesEngine<number>([syncLeaf]).runAllSync(1);

// Accepted: a synchronous rule inside an asynchronous tree.
const mixed: Promise<RuleResult> = new AndRule<number>("x", [syncLeaf, asyncLeaf]).evaluate(1);

export { direct, fromEvaluator, fromSequential, mixed, narrowed, run };
