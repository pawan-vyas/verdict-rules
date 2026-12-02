import { RuleIndex } from "./engine.js";
import { UnknownLookupError } from "./errors.js";
import { RuleResult, RunResult } from "./result.js";
import {
  assertPredicateOutcome,
  assertSyncRules,
  type CompositeRule,
  type PredicateOutcome,
  type Rule,
  ShortCircuitEvaluator,
} from "./rule.js";

/**
 * Signature of the predicate {@link SyncFunctionRule} wraps: decides at once.
 *
 * A function returning a promise does not satisfy this type, so an
 * asynchronous predicate cannot reach a synchronous rule.
 */
export type SyncRulePredicate<TContext> = (context: TContext) => PredicateOutcome;

/**
 * A rule that evaluates without waiting. Also a {@link Rule}, so it sits
 * inside any asynchronous composite, evaluator or engine unchanged.
 *
 * The two forms agree: `evaluateSync` and `evaluate` return equal results for
 * the same context, and `evaluate` never throws at the call -- an exception
 * surfaces as a rejected promise, as {@link FunctionRule}'s does.
 *
 * The synchronous composites, the evaluators' `evaluateSync` members and
 * {@link SyncRulesEngine} accept only this type, so a tree that could be
 * pending does not type-check. A plain object with `name`, `evaluate` and
 * `evaluateSync` satisfies it, as with {@link Rule}.
 */
export interface SyncRule<TContext> extends Rule<TContext> {
  /** Evaluate this rule against `context`, returning at once. An exception propagates from this call. */
  evaluateSync(context: TContext): RuleResult;
}

/**
 * Wraps a plain synchronous predicate as a {@link SyncRule}.
 *
 * The synchronous sibling of {@link FunctionRule}. `TContext` is inferred
 * from the wrapped predicate's own parameter type.
 */
export class SyncFunctionRule<TContext> implements SyncRule<TContext> {
  readonly name: string;
  readonly group: string | undefined;
  readonly #predicate: SyncRulePredicate<TContext>;

  constructor(name: string, predicate: SyncRulePredicate<TContext>, group?: string) {
    this.name = name;
    this.group = group;
    this.#predicate = predicate;
  }

  /**
   * Runs the wrapped predicate and builds the {@link RuleResult} from what it
   * reports -- the one place that owns `name`.
   *
   * @throws TypeError - The predicate returned something other than a
   *   `PredicateOutcome` (a promise included), with the same message
   *   {@link FunctionRule} uses.
   */
  evaluateSync(context: TContext): RuleResult {
    const outcome = assertPredicateOutcome(this.#predicate(context), this.name);
    return new RuleResult(this.name, outcome.passed, { detail: outcome.detail, data: outcome.data });
  }

  /** {@link SyncFunctionRule.evaluateSync} as a promise; a throw becomes a rejection. */
  async evaluate(context: TContext): Promise<RuleResult> {
    return this.evaluateSync(context);
  }

  /** @returns A one-line summary -- the name, and the group when set. */
  toString(): string {
    return `SyncFunctionRule "${this.name}"` + (this.group ? ` (${this.group})` : "");
  }

  /** So `console.log`/the Node REPL show the same summary as {@link toString}. */
  [Symbol.for("nodejs.util.inspect.custom")](): string {
    return this.toString();
  }
}

// One shared instance each, for the same reason as AndRule/OrRule's: an
// evaluator's own methods are generic per call, not per instance.
const AND_EVALUATOR = new ShortCircuitEvaluator(false);
const OR_EVALUATOR = new ShortCircuitEvaluator(true);

/**
 * Composite that passes only if every sub-rule passes, evaluated
 * synchronously.
 *
 * The synchronous sibling of {@link AndRule}: the same result, order,
 * short-circuit and vacuous result. Accepts only {@link SyncRule} sub-rules.
 */
export class SyncAndRule<TContext> implements SyncRule<TContext>, CompositeRule<TContext> {
  /** Pinned fact: an empty `SyncAndRule` always passes, as an empty {@link AndRule} does. */
  static readonly VACUOUS_RESULT = true;

  readonly name: string;
  readonly group: string | undefined;
  readonly #rules: readonly SyncRule<TContext>[];

  /** @throws TypeError - A rule in `rules` has no `evaluateSync` method. */
  constructor(name: string, rules: readonly SyncRule<TContext>[], group?: string) {
    assertSyncRules(rules, `SyncAndRule "${name}"`);
    this.name = name;
    this.group = group;
    this.#rules = [...rules];
  }

  /** The sub-rules this composite evaluates, in order -- a copy taken at construction. */
  get subRules(): readonly SyncRule<TContext>[] {
    return this.#rules;
  }

  /** Evaluate sub-rules in order, stopping at the first failure, and return at once. */
  evaluateSync(context: TContext): RuleResult {
    return AND_EVALUATOR.evaluateSync(this.name, this.#rules, context);
  }

  /** {@link SyncAndRule.evaluateSync} as a promise that settles once; a throw becomes a rejection. */
  async evaluate(context: TContext): Promise<RuleResult> {
    return this.evaluateSync(context);
  }

  /** @returns A one-line summary -- the name, group, and sub-rule count. */
  toString(): string {
    return `SyncAndRule "${this.name}"` + (this.group ? ` (${this.group})` : "") + ` — ${this.#rules.length} sub-rule(s)`;
  }

  /** So `console.log`/the Node REPL show the same summary as {@link toString}. */
  [Symbol.for("nodejs.util.inspect.custom")](): string {
    return this.toString();
  }
}

/**
 * Composite that passes as soon as any sub-rule passes, evaluated
 * synchronously.
 *
 * The synchronous sibling of {@link OrRule}: the same result, order,
 * short-circuit and vacuous result. Accepts only {@link SyncRule} sub-rules.
 */
export class SyncOrRule<TContext> implements SyncRule<TContext>, CompositeRule<TContext> {
  /** Pinned fact: an empty `SyncOrRule` always fails, as an empty {@link OrRule} does. */
  static readonly VACUOUS_RESULT = false;

  readonly name: string;
  readonly group: string | undefined;
  readonly #rules: readonly SyncRule<TContext>[];

  /** @throws TypeError - A rule in `rules` has no `evaluateSync` method. */
  constructor(name: string, rules: readonly SyncRule<TContext>[], group?: string) {
    assertSyncRules(rules, `SyncOrRule "${name}"`);
    this.name = name;
    this.group = group;
    this.#rules = [...rules];
  }

  /** The sub-rules this composite evaluates, in order -- a copy taken at construction. */
  get subRules(): readonly SyncRule<TContext>[] {
    return this.#rules;
  }

  /** Evaluate sub-rules in order, stopping at the first pass, and return at once. */
  evaluateSync(context: TContext): RuleResult {
    return OR_EVALUATOR.evaluateSync(this.name, this.#rules, context);
  }

  /** {@link SyncOrRule.evaluateSync} as a promise that settles once; a throw becomes a rejection. */
  async evaluate(context: TContext): Promise<RuleResult> {
    return this.evaluateSync(context);
  }

  /** @returns A one-line summary -- the name, group, and sub-rule count. */
  toString(): string {
    return `SyncOrRule "${this.name}"` + (this.group ? ` (${this.group})` : "") + ` — ${this.#rules.length} sub-rule(s)`;
  }

  /** So `console.log`/the Node REPL show the same summary as {@link toString}. */
  [Symbol.for("nodejs.util.inspect.custom")](): string {
    return this.toString();
  }
}

/**
 * Composite that passes exactly when its one wrapped synchronous rule fails,
 * evaluated synchronously.
 *
 * The synchronous sibling of {@link NotRule}, with the same result.
 */
export class SyncNotRule<TContext> implements SyncRule<TContext>, CompositeRule<TContext> {
  readonly name: string;
  readonly group: string | undefined;
  readonly #rule: SyncRule<TContext>;
  readonly #subRules: readonly SyncRule<TContext>[];

  /** @throws TypeError - `rule` has no `evaluateSync` method. */
  constructor(name: string, rule: SyncRule<TContext>, group?: string) {
    assertSyncRules([rule], `SyncNotRule "${name}"`);
    this.name = name;
    this.group = group;
    this.#rule = rule;
    this.#subRules = [rule];
  }

  /** The one negated rule, as an array, built once at construction. */
  get subRules(): readonly SyncRule<TContext>[] {
    return this.#subRules;
  }

  /** Evaluate the wrapped rule and invert its verdict; `decidedBy` is the one inner result. */
  evaluateSync(context: TContext): RuleResult {
    const inner = this.#rule.evaluateSync(context);
    return new RuleResult(this.name, !inner.passed, { subResults: [inner], decidedByIndices: [0] });
  }

  /** {@link SyncNotRule.evaluateSync} as a promise that settles once; a throw becomes a rejection. */
  async evaluate(context: TContext): Promise<RuleResult> {
    return this.evaluateSync(context);
  }

  /** @returns A one-line summary -- the name, and the group when set. */
  toString(): string {
    return `SyncNotRule "${this.name}"` + (this.group ? ` (${this.group})` : "");
  }

  /** So `console.log`/the Node REPL show the same summary as {@link toString}. */
  [Symbol.for("nodejs.util.inspect.custom")](): string {
    return this.toString();
  }
}

/**
 * Holds a set of synchronous rules and answers questions about them at once.
 *
 * The synchronous sibling of {@link RulesEngine}: the same three run modes,
 * lookups and results, over {@link SyncRule} only, so no run can meet a
 * pending rule. The run modes never short-circuit, and a rule's exception
 * propagates from the call. The same rules also fit a {@link RulesEngine},
 * for an asynchronous run.
 */
export class SyncRulesEngine<TContext> {
  readonly #index: RuleIndex<SyncRule<TContext>>;

  /** @throws TypeError - A rule in `rules` has no `evaluateSync` method. */
  constructor(rules: readonly SyncRule<TContext>[]) {
    assertSyncRules(rules, "SyncRulesEngine");
    this.#index = new RuleIndex(rules);
  }

  /** Every rule name registered here, in registration order. */
  get ruleNames(): readonly string[] {
    return this.#index.ruleNames;
  }

  /** Every group label carried by at least one rule, in first-seen order. */
  get groupNames(): readonly string[] {
    return this.#index.groupNames;
  }

  /** Evaluate every registered rule. Never short-circuits. */
  runAllSync(context: TContext): RunResult {
    return run(this.#index.rules, context);
  }

  /**
   * Evaluate one rule by name, or return `undefined` if no such rule exists.
   *
   * `undefined` means absent, never failed.
   */
  tryRunNamedSync(name: string, context: TContext): RuleResult | undefined {
    return this.#index.named(name)?.evaluateSync(context);
  }

  /**
   * Evaluate exactly one rule, looked up by name.
   *
   * @throws {@link UnknownLookupError} if no rule has this name.
   */
  runNamedSync(name: string, context: TContext): RuleResult {
    const result = this.tryRunNamedSync(name, context);
    if (result === undefined) throw new UnknownLookupError("rule", name);
    return result;
  }

  /**
   * Evaluate a group, or return `undefined` if no such group exists.
   *
   * `undefined` means absent, never vacuously passed.
   */
  tryRunGroupSync(group: string, context: TContext): RunResult | undefined {
    const rules = this.#index.group(group);
    return rules === undefined ? undefined : run(rules, context);
  }

  /**
   * Evaluate every rule sharing a group label. Never short-circuits.
   *
   * @throws {@link UnknownLookupError} if no rule carries this label.
   */
  runGroupSync(group: string, context: TContext): RunResult {
    const result = this.tryRunGroupSync(group, context);
    if (result === undefined) throw new UnknownLookupError("group", group);
    return result;
  }

  /** @returns A one-line summary -- the rule and group counts. */
  toString(): string {
    return `SyncRulesEngine — ${this.#index.rules.length} rule(s), ${this.#index.groupCount} group(s)`;
  }

  /** So `console.log`/the Node REPL show the same summary as {@link toString}. */
  [Symbol.for("nodejs.util.inspect.custom")](): string {
    return this.toString();
  }
}

/** Evaluate every rule in `rules`, in order, never stopping early. */
function run<TContext>(rules: readonly SyncRule<TContext>[], context: TContext): RunResult {
  const results: RuleResult[] = [];
  for (const rule of rules) results.push(rule.evaluateSync(context));
  return new RunResult(results);
}
