import assert from "node:assert/strict";
import { describe, it } from "node:test";

import { AndRule, FunctionRule, NotRule, OrRule, SequentialEvaluator, ShortCircuitEvaluator } from "../dist/index.js";

/**
 * Pins that each evaluator builds its result once, from one sequential loop,
 * with nothing observable changed: the same results whether a predicate
 * resolves at once or only after other work runs, and a rejected promise --
 * never a synchronous throw -- when a predicate throws.
 */

/** A rule whose predicate resolves on the next turn of the event loop. */
function deferred(name, passes) {
  return new FunctionRule(name, () => new Promise((resolve) => setImmediate(() => resolve({ passed: passes, detail: `${name} detail` }))));
}

/** A rule whose predicate resolves at once. */
function immediate(name, passes) {
  return new FunctionRule(name, async () => ({ passed: passes, detail: `${name} detail` }));
}

/** The same tree of every shipped composite over leaves built by `leaf`. */
function tree(leaf) {
  return new AndRule("all", [
    new OrRule("any", [leaf("a", false), leaf("b", true)]),
    new NotRule("not", leaf("c", false)),
    new AndRule("inner", [leaf("d", true), leaf("e", false), leaf("f", true)]),
  ]);
}

/** Everything a result carries, recursively, as one comparable string. */
function shape(result) {
  return (
    `${result.ruleName}:${result.passed}:${result.detail}:[${result.decidedByIndices.join(",")}]` +
    `(${result.subResults.map(shape).join(";")})`
  );
}

/** A predicate that throws before returning anything. */
function throwing() {
  throw new Error("boom");
}

describe("evaluation path", () => {
  it("deferred and immediate predicates produce the same result", async () => {
    const now = await tree(immediate).evaluate({});
    const later = await tree(deferred).evaluate({});

    assert.equal(shape(later), shape(now));
    assert.equal(now.passed, false);
    assert.deepEqual(
      now.failingLeaves.map((leaf) => leaf.ruleName),
      ["e"],
    );
  });

  it("every evaluator rejects, never throws, when a predicate throws synchronously", async () => {
    const thrower = new FunctionRule("throws", throwing);
    const evaluations = [
      () => new SequentialEvaluator(() => undefined, true).evaluate("seq", [thrower], {}),
      () => new ShortCircuitEvaluator(false).evaluate("short", [immediate("first", true), thrower], {}),
      () => new AndRule("all", [thrower]).evaluate({}),
      () => new OrRule("any", [new NotRule("not", thrower)]).evaluate({}),
    ];

    for (const evaluate of evaluations) {
      const pending = evaluate();
      assert.ok(pending instanceof Promise);
      await assert.rejects(pending, { message: "boom" });
    }
  });

  it("the sequential and short-circuit evaluators differ only in the deciding indices", async () => {
    const rules = [immediate("a", true), immediate("b", false)];
    const stopOnFailure = (latest, soFar, total) => (latest.passed ? (soFar.length === total ? true : undefined) : false);

    const generic = await new SequentialEvaluator(stopOnFailure, true).evaluate("x", rules, {});
    const shortCircuit = await new ShortCircuitEvaluator(false).evaluate("x", rules, {});

    // Failing on the last sub-rule: the generic rule cannot tell it from a
    // full pass, so it names every child; the short-circuit evaluator names
    // the trigger.
    assert.deepEqual(generic.decidedByIndices, [0, 1]);
    assert.deepEqual(shortCircuit.decidedByIndices, [1]);
    assert.equal(shortCircuit.passed, generic.passed);
    assert.deepEqual(shortCircuit.subResults.map(shape), generic.subResults.map(shape));
  });
});
