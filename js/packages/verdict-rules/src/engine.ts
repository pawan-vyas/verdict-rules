import { UnknownLookupError } from "./errors.js";
import { RunResult, type RuleResult } from "./result.js";
import type { Rule } from "./rule.js";

/**
 * The rules an engine holds, in registration order, indexed by name and by
 * group once at construction -- the one lookup path {@link RulesEngine} and
 * `SyncRulesEngine` share. A later rule replaces an earlier one of the same
 * name; a rule with no group, or an empty one, is in no group.
 *
 * Internal: exported for `sync-rule.ts`, not from the package entry point.
 */
export class RuleIndex<TRule extends { readonly name: string; readonly group?: string | undefined }> {
  /** Every held rule, in registration order -- a copy of the list passed. */
  readonly rules: readonly TRule[];
  readonly #byName: Map<string, TRule>;
  readonly #byGroup: Map<string, TRule[]>;

  constructor(rules: readonly TRule[]) {
    this.rules = [...rules];
    this.#byName = new Map(rules.map((r) => [r.name, r]));
    this.#byGroup = new Map();
    for (const rule of rules) {
      if (rule.group === undefined || rule.group === "") continue;
      const existing = this.#byGroup.get(rule.group);
      if (existing === undefined) this.#byGroup.set(rule.group, [rule]);
      else existing.push(rule);
    }
  }

  /** Every rule name, in registration order. */
  get ruleNames(): readonly string[] {
    return [...this.#byName.keys()];
  }

  /** Every group label carried by at least one rule, in first-seen order. */
  get groupNames(): readonly string[] {
    return [...this.#byGroup.keys()];
  }

  /** How many groups there are. */
  get groupCount(): number {
    return this.#byGroup.size;
  }

  /** The rule with this name, or `undefined`. */
  named(name: string): TRule | undefined {
    return this.#byName.get(name);
  }

  /** The rules carrying this label, in registration order -- never empty -- or `undefined`. */
  group(group: string): readonly TRule[] | undefined {
    return this.#byGroup.get(group);
  }
}

/**
 * Holds a set of rules and answers questions about them.
 *
 * The engine's run modes never short-circuit; a composite reaches one
 * verdict and stops.
 *
 * Generic over `TContext`, the same way {@link Rule} is, with no default
 * type parameter — dict-context is `RulesEngine<Context>`.
 */
export class RulesEngine<TContext> {
  readonly #index: RuleIndex<Rule<TContext>>;

  constructor(rules: readonly Rule<TContext>[]) {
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
  async runAll(context: TContext): Promise<RunResult> {
    const results: RuleResult[] = [];
    for (const rule of this.#index.rules) {
      results.push(await rule.evaluate(context));
    }
    return new RunResult(results);
  }

  /**
   * Evaluate one rule by name, or return `undefined` if no such rule exists.
   *
   * `undefined` means absent, never failed.
   */
  async tryRunNamed(
    name: string,
    context: TContext,
  ): Promise<RuleResult | undefined> {
    const rule = this.#index.named(name);
    if (rule === undefined) return undefined;
    return rule.evaluate(context);
  }

  /**
   * Evaluate exactly one rule, looked up by name.
   *
   * @throws {@link UnknownLookupError} if no rule has this name.
   */
  async runNamed(name: string, context: TContext): Promise<RuleResult> {
    const result = await this.tryRunNamed(name, context);
    if (result === undefined) {
      throw new UnknownLookupError("rule", name);
    }
    return result;
  }

  /**
   * Evaluate a group, or return `undefined` if no such group exists.
   *
   * `undefined` means absent, never vacuously passed.
   */
  async tryRunGroup(
    group: string,
    context: TContext,
  ): Promise<RunResult | undefined> {
    const rules = this.#index.group(group);
    if (rules === undefined) return undefined;
    const results: RuleResult[] = [];
    for (const rule of rules) {
      results.push(await rule.evaluate(context));
    }
    return new RunResult(results);
  }

  /**
   * Evaluate every rule sharing a group label. Never short-circuits.
   *
   * @throws {@link UnknownLookupError} if no rule carries this label.
   */
  async runGroup(group: string, context: TContext): Promise<RunResult> {
    const result = await this.tryRunGroup(group, context);
    if (result === undefined) {
      throw new UnknownLookupError("group", group);
    }
    return result;
  }

  /** @returns A one-line summary -- the rule and group counts. */
  toString(): string {
    return `RulesEngine — ${this.#index.rules.length} rule(s), ${this.#index.groupCount} group(s)`;
  }

  /** So `console.log`/the Node REPL show the same summary as {@link toString}. */
  [Symbol.for("nodejs.util.inspect.custom")](): string {
    return this.toString();
  }
}
