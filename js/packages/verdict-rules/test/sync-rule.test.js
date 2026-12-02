import assert from "node:assert/strict";
import { describe, it } from "node:test";

import {
  AndRule,
  FunctionRule,
  NotRule,
  OrRule,
  RulesEngine,
  SequentialEvaluator,
  ShortCircuitEvaluator,
  SyncAndRule,
  SyncFunctionRule,
  SyncNotRule,
  SyncOrRule,
  SyncRulesEngine,
  UnknownLookupError,
} from "../dist/index.js";

/** A synchronous rule that records every evaluation in `log`. */
function counting(name, passes, log, group) {
  return new SyncFunctionRule(
    name,
    () => {
      log.push(name);
      return { passed: passes, detail: `${name} detail` };
    },
    group,
  );
}

/** A synchronous rule whose predicate records itself, then throws `error`. */
function throwing(name, error, log) {
  return new SyncFunctionRule(name, () => {
    log.push(name);
    throw error;
  });
}

/** Everything a result carries, recursively, as one comparable string. */
function shape(result) {
  return (
    `${result.ruleName}:${result.passed}:${result.detail}:${String(result.data)}:[${result.decidedByIndices.join(",")}]` +
    `(${result.subResults.map(shape).join(";")})`
  );
}

const inspect = Symbol.for("nodejs.util.inspect.custom");

describe("SyncFunctionRule", () => {
  it("builds the result from the predicate's outcome", () => {
    const payload = { id: 1 };
    const rule = new SyncFunctionRule("adult", (age) => ({ passed: age >= 18, detail: "age check", data: payload }), "eligibility");

    const result = rule.evaluateSync(21);

    assert.equal(result.ruleName, "adult");
    assert.equal(result.passed, true);
    assert.equal(result.detail, "age check");
    assert.equal(result.data, payload);
    assert.deepEqual(result.subResults, []);
    assert.equal(rule.group, "eligibility");
    assert.equal(rule.evaluateSync(17).passed, false);
  });

  it("evaluate returns the same result as a promise", async () => {
    const rule = new SyncFunctionRule("adult", (age) => ({ passed: age >= 18 }));

    assert.equal(shape(await rule.evaluate(21)), shape(rule.evaluateSync(21)));
  });

  it("evaluateSync throws the predicate's error as-is", () => {
    const error = new Error("boom");

    assert.throws(() => throwing("broken", error, []).evaluateSync(0), (thrown) => thrown === error);
  });

  it("evaluate never throws at the call and rejects instead", async () => {
    const error = new Error("boom");
    let promise;

    assert.doesNotThrow(() => {
      promise = throwing("broken", error, []).evaluate(0);
    });
    await assert.rejects(promise, (thrown) => thrown === error);
  });

  it("rejects a predicate that returns a promise with the existing shape error", async () => {
    const rule = new SyncFunctionRule("async-by-mistake", async () => ({ passed: true }));
    const message = /FunctionRule "async-by-mistake": predicate must return a PredicateOutcome/;

    assert.throws(() => rule.evaluateSync(0), (thrown) => thrown instanceof TypeError && message.test(thrown.message));
    await assert.rejects(rule.evaluate(0), TypeError);
  });

  it("rejects a predicate that returns a RuleResult-shaped object", () => {
    const rule = new SyncFunctionRule("stale", () => ({ ruleName: "stale", passed: true }));

    assert.throws(() => rule.evaluateSync(0), TypeError);
  });

  it("prints its name and group", () => {
    assert.equal(String(new SyncFunctionRule("leaf", () => ({ passed: true }))), 'SyncFunctionRule "leaf"');
    const grouped = new SyncFunctionRule("leaf", () => ({ passed: true }), "core");
    assert.equal(String(grouped), 'SyncFunctionRule "leaf" (core)');
    assert.equal(grouped[inspect](), grouped.toString());
  });
});

describe("SyncAndRule", () => {
  it("stops at the first failure and runs nothing after it", () => {
    const log = [];
    const result = new SyncAndRule("all", [counting("a", true, log), counting("b", false, log), counting("c", true, log)]).evaluateSync(0);

    assert.equal(result.passed, false);
    assert.deepEqual(log, ["a", "b"]);
    assert.deepEqual(result.decidedByIndices, [1]);
  });

  it("runs every sub-rule when all pass, and every one decides", () => {
    const log = [];
    const result = new SyncAndRule("all", [counting("a", true, log), counting("b", true, log)]).evaluateSync(0);

    assert.equal(result.passed, true);
    assert.deepEqual(log, ["a", "b"]);
    assert.deepEqual(result.decidedByIndices, [0, 1]);
  });

  it("a failure on the last sub-rule is the one that decides", () => {
    const result = new SyncAndRule("all", [counting("a", true, []), counting("b", false, [])]).evaluateSync(0);

    assert.deepEqual(result.decidedByIndices, [1]);
  });

  it("an empty list passes vacuously without evaluating anything", () => {
    const result = new SyncAndRule("all", []).evaluateSync(0);

    assert.equal(result.passed, true);
    assert.deepEqual(result.subResults, []);
    assert.equal(SyncAndRule.VACUOUS_RESULT, AndRule.VACUOUS_RESULT);
    assert.equal(SyncAndRule.VACUOUS_RESULT, true);
  });

  for (const position of [0, 1, 2]) {
    it(`a throw at sub-rule ${position} stops evaluation in both forms`, async () => {
      const error = new Error("boom");
      const build = (log) =>
        new SyncAndRule("all", [0, 1, 2].map((i) => (i === position ? throwing(`r${i}`, error, log) : counting(`r${i}`, true, log))));
      const syncLog = [];
      const asyncLog = [];

      assert.throws(() => build(syncLog).evaluateSync(0), (thrown) => thrown === error);
      await assert.rejects(build(asyncLog).evaluate(0), (thrown) => thrown === error);

      const expected = [0, 1, 2].slice(0, position + 1).map((i) => `r${i}`);
      assert.deepEqual(syncLog, expected);
      assert.deepEqual(asyncLog, expected);
    });
  }

  it("copies its sub-rules at construction", () => {
    const a = counting("a", true, []);
    const passed = [a];
    const rule = new SyncAndRule("all", passed);

    passed.push(counting("b", false, []));

    assert.deepEqual(rule.subRules, [a]);
    assert.equal(rule.evaluateSync(0).passed, true);
  });

  it("refuses an asynchronous sub-rule at construction, before anything runs", () => {
    const log = [];
    const asyncRule = new FunctionRule("async", async () => ({ passed: true }));

    assert.throws(
      () => new SyncAndRule("all", [counting("a", true, log), asyncRule]),
      (thrown) => thrown instanceof TypeError && /SyncAndRule "all": accepts only synchronous rules.*"async" has no evaluateSync/.test(thrown.message),
    );
    assert.deepEqual(log, []);
  });

  it("prints its name, group and size", () => {
    const rule = new SyncAndRule("all", [counting("a", true, [])], "core");

    assert.equal(String(rule), 'SyncAndRule "all" (core) — 1 sub-rule(s)');
    assert.equal(String(new SyncAndRule("all", [])), 'SyncAndRule "all" — 0 sub-rule(s)');
    assert.equal(rule[inspect](), rule.toString());
  });
});

describe("SyncOrRule", () => {
  it("stops at the first pass and runs nothing after it", () => {
    const log = [];
    const result = new SyncOrRule("any", [counting("a", false, log), counting("b", true, log), counting("c", false, log)]).evaluateSync(0);

    assert.equal(result.passed, true);
    assert.deepEqual(log, ["a", "b"]);
    assert.deepEqual(result.decidedByIndices, [1]);
  });

  it("runs every sub-rule when all fail, and every one decides", () => {
    const log = [];
    const result = new SyncOrRule("any", [counting("a", false, log), counting("b", false, log)]).evaluateSync(0);

    assert.equal(result.passed, false);
    assert.deepEqual(log, ["a", "b"]);
    assert.deepEqual(result.decidedByIndices, [0, 1]);
  });

  it("an empty list fails vacuously", () => {
    assert.equal(new SyncOrRule("any", []).evaluateSync(0).passed, false);
    assert.equal(SyncOrRule.VACUOUS_RESULT, OrRule.VACUOUS_RESULT);
    assert.equal(SyncOrRule.VACUOUS_RESULT, false);
  });

  it("both forms agree, and an asynchronous sub-rule is refused", async () => {
    const rule = new SyncOrRule("any", [counting("a", false, []), counting("b", true, [])], "core");

    assert.equal(shape(await rule.evaluate(0)), shape(rule.evaluateSync(0)));
    assert.equal(rule.subRules.length, 2);
    assert.throws(() => new SyncOrRule("any", [new FunctionRule("async", async () => ({ passed: true }))]), /SyncOrRule "any"/);
    assert.equal(String(rule), 'SyncOrRule "any" (core) — 2 sub-rule(s)');
    assert.equal(String(new SyncOrRule("any", [])), 'SyncOrRule "any" — 0 sub-rule(s)');
    assert.equal(rule[inspect](), rule.toString());
  });
});

describe("SyncNotRule", () => {
  for (const innerPasses of [true, false]) {
    it(`inverts an inner ${innerPasses ? "pass" : "failure"} and keeps it as the deciding child`, async () => {
      const log = [];
      const rule = new SyncNotRule("not", counting("inner", innerPasses, log));

      const result = rule.evaluateSync(0);

      assert.equal(result.passed, !innerPasses);
      assert.deepEqual(log, ["inner"]);
      assert.equal(result.subResults.length, 1);
      assert.deepEqual(result.decidedByIndices, [0]);
      assert.equal(shape(await rule.evaluate(0)), shape(result));
    });
  }

  it("a throwing inner rule throws synchronously and rejects asynchronously", async () => {
    const error = new Error("boom");
    const rule = new SyncNotRule("not", throwing("inner", error, []));

    assert.throws(() => rule.evaluateSync(0), (thrown) => thrown === error);
    await assert.rejects(rule.evaluate(0), (thrown) => thrown === error);
  });

  it("refuses an asynchronous rule, exposes its part and prints itself", () => {
    const inner = counting("inner", true, []);
    const rule = new SyncNotRule("not", inner, "core");

    assert.throws(() => new SyncNotRule("not", new FunctionRule("async", async () => ({ passed: true }))), /SyncNotRule "not"/);
    assert.deepEqual(rule.subRules, [inner]);
    assert.equal(String(rule), 'SyncNotRule "not" (core)');
    assert.equal(String(new SyncNotRule("not", inner)), 'SyncNotRule "not"');
    assert.equal(rule[inspect](), rule.toString());
  });
});

describe("evaluateSync on the evaluators", () => {
  const twoPasses = (_latest, soFar) => (soFar.filter((r) => r.passed).length >= 2 ? true : undefined);

  it("SequentialEvaluator stops where the decider stops and names the one that flipped it", () => {
    const log = [];
    const result = new SequentialEvaluator(twoPasses, false).evaluateSync(
      "two",
      [counting("a", true, log), counting("b", false, log), counting("c", true, log), counting("d", true, log)],
      0,
    );

    assert.equal(result.passed, true);
    assert.equal(result.ruleName, "two");
    assert.deepEqual(log, ["a", "b", "c"]);
    assert.deepEqual(result.decidedByIndices, [2]);
  });

  it("SequentialEvaluator falls back to the vacuous result when the decider never decides", () => {
    const result = new SequentialEvaluator(twoPasses, false).evaluateSync("two", [counting("a", true, []), counting("b", false, [])], 0);

    assert.equal(result.passed, false);
    assert.deepEqual(result.decidedByIndices, [0, 1]);
  });

  it("SequentialEvaluator takes the decider's verdict once everything ran", () => {
    const allSeen = (_latest, soFar, total) => (soFar.length === total ? true : undefined);
    const result = new SequentialEvaluator(allSeen, false).evaluateSync("x", [counting("a", false, []), counting("b", false, [])], 0);

    assert.equal(result.passed, true);
  });

  it("SequentialEvaluator calls the decider once more after exhaustion, with the real arguments", () => {
    const calls = [];
    const result = new SequentialEvaluator((latest, soFar, total) => {
      calls.push([latest.ruleName, soFar.map((r) => r.ruleName), total]);
      return undefined;
    }, false).evaluateSync("e", [counting("a", true, []), counting("b", true, []), counting("c", true, [])], 0);

    assert.equal(calls.length, 4);
    assert.deepEqual(calls[3], ["c", ["a", "b", "c"], 3]);
    assert.equal(result.ruleName, "e");
    assert.equal(result.passed, false);
    assert.deepEqual(result.decidedByIndices, [0, 1, 2]);
  });

  it("SequentialEvaluator honours a verdict reached only on the final decider call", () => {
    let seen = 0;
    const result = new SequentialEvaluator((_latest, _soFar, total) => (++seen <= total ? undefined : true), false).evaluateSync(
      "e",
      [counting("a", true, []), counting("b", true, [])],
      0,
    );

    assert.equal(result.passed, true);
  });

  for (const vacuous of [true, false]) {
    it(`SequentialEvaluator returns ${vacuous} for no rules without calling the decider`, () => {
      let calls = 0;
      const result = new SequentialEvaluator(() => {
        calls++;
        return undefined;
      }, vacuous).evaluateSync("none", [], 0);

      assert.equal(result.passed, vacuous);
      assert.equal(calls, 0);
    });
  }

  const cases = [
    { stopOn: false, outcomes: [true, false, true], passed: false, ran: 2, decidedBy: [1] },
    { stopOn: false, outcomes: [true, true], passed: true, ran: 2, decidedBy: [0, 1] },
    { stopOn: true, outcomes: [false, true, false], passed: true, ran: 2, decidedBy: [1] },
    { stopOn: true, outcomes: [false, false], passed: false, ran: 2, decidedBy: [0, 1] },
    { stopOn: true, outcomes: [], passed: false, ran: 0, decidedBy: [] },
    { stopOn: false, outcomes: [], passed: true, ran: 0, decidedBy: [] },
  ];
  for (const { stopOn, outcomes, passed, ran, decidedBy } of cases) {
    it(`ShortCircuitEvaluator(stopOn ${stopOn}) over [${outcomes}] matches its async form`, async () => {
      const syncLog = [];
      const asyncLog = [];
      const evaluator = new ShortCircuitEvaluator(stopOn);

      const result = evaluator.evaluateSync("x", outcomes.map((o, i) => counting(`r${i}`, o, syncLog)), 0);
      const asyncResult = await evaluator.evaluate("x", outcomes.map((o, i) => counting(`r${i}`, o, asyncLog)), 0);

      assert.equal(result.passed, passed);
      assert.equal(syncLog.length, ran);
      assert.deepEqual(result.decidedByIndices, decidedBy);
      assert.equal(shape(result), shape(asyncResult));
      assert.deepEqual(syncLog, asyncLog);
    });
  }

  it("both evaluators refuse an asynchronous rule before anything runs", () => {
    const log = [];
    const rules = [counting("a", true, log), new FunctionRule("async", async () => ({ passed: true }))];

    assert.throws(() => new ShortCircuitEvaluator(false).evaluateSync("x", rules, 0), /ShortCircuitEvaluator\.evaluateSync: accepts only synchronous rules/);
    assert.throws(() => new SequentialEvaluator(twoPasses, false).evaluateSync("x", rules, 0), /SequentialEvaluator\.evaluateSync: accepts only synchronous rules/);
    assert.deepEqual(log, []);
  });

  it("a plain object with evaluateSync is accepted, as Rule's structural typing promises", () => {
    const plain = {
      name: "plain",
      evaluateSync: () => ({ ruleName: "plain", passed: true, detail: "", data: undefined, subResults: [], decidedByIndices: [] }),
      evaluate: async () => plain.evaluateSync(),
    };

    assert.equal(new ShortCircuitEvaluator(false).evaluateSync("x", [plain], 0).passed, true);
  });
});

describe("a synchronous rule inside an asynchronous tree", () => {
  it("an AndRule evaluates it and short-circuits past it", async () => {
    const log = [];
    const tree = new AndRule("mixed", [
      counting("sync-pass", true, log),
      new FunctionRule("async-fail", async () => {
        log.push("async-fail");
        return { passed: false };
      }),
      counting("sync-never", true, log),
    ]);

    assert.equal((await tree.evaluate(0)).passed, false);
    assert.deepEqual(log, ["sync-pass", "async-fail"]);
  });

  it("a synchronous composite nests inside asynchronous ones and the engine", async () => {
    const log = [];
    const inner = new SyncOrRule("inner", [counting("a", false, log), counting("b", true, log)], "g");
    const outer = new AndRule("outer", [inner, new NotRule("not", counting("c", false, log))]);

    const result = await outer.evaluate(0);

    assert.equal(result.passed, true);
    assert.deepEqual(log, ["a", "b", "c"]);
    assert.equal(shape(result.subResults[0]), shape(inner.evaluateSync(0)));
    assert.equal((await new RulesEngine([inner]).runGroup("g", 0)).passed, true);
  });

  it("a throw inside it rejects the asynchronous composite", async () => {
    const error = new Error("boom");

    await assert.rejects(new OrRule("mixed", [throwing("broken", error, [])]).evaluate(0), (thrown) => thrown === error);
  });
});

describe("SyncRulesEngine", () => {
  const engine = (log) =>
    new SyncRulesEngine([counting("a", true, log, "core"), counting("b", false, log, "core"), counting("c", true, log, "elective"), counting("d", true, log)]);

  it("runAllSync evaluates every rule in order and never short-circuits", () => {
    const log = [];
    const run = engine(log).runAllSync(0);

    assert.equal(run.passed, false);
    assert.deepEqual(log, ["a", "b", "c", "d"]);
    assert.deepEqual(run.results.map((r) => r.ruleName), ["a", "b", "c", "d"]);
  });

  it("runAllSync over no rules passes vacuously", () => {
    const run = new SyncRulesEngine([]).runAllSync(0);

    assert.equal(run.passed, true);
    assert.deepEqual(run.results, []);
  });

  it("tryRunNamedSync reports a present but failing rule, and undefined for an absent one", () => {
    const log = [];
    const e = engine(log);

    assert.equal(e.tryRunNamedSync("b", 0)?.passed, false);
    assert.equal(e.tryRunNamedSync("missing", 0), undefined);
    assert.deepEqual(log, ["b"]);
  });

  it("runNamedSync returns the result or throws UnknownLookupError", () => {
    const e = engine([]);

    assert.equal(e.runNamedSync("a", 0).passed, true);
    assert.throws(() => e.runNamedSync("missing", 0), (thrown) => thrown instanceof UnknownLookupError && thrown.kind === "rule" && thrown.key === "missing");
  });

  it("tryRunGroupSync runs the group, and undefined for an absent or empty label", () => {
    const log = [];
    const e = engine(log);

    assert.equal(e.tryRunGroupSync("core", 0)?.passed, false);
    assert.deepEqual(log, ["a", "b"]);
    assert.equal(e.tryRunGroupSync("missing", 0), undefined);
    assert.equal(e.tryRunGroupSync("", 0), undefined);
  });

  it("runGroupSync returns the result or throws UnknownLookupError", () => {
    const e = engine([]);

    assert.equal(e.runGroupSync("elective", 0).passed, true);
    assert.throws(() => e.runGroupSync("missing", 0), (thrown) => thrown instanceof UnknownLookupError && thrown.kind === "group");
  });

  it("an empty composite in a group still passes vacuously", () => {
    assert.equal(new SyncRulesEngine([new SyncAndRule("empty", [], "g")]).runGroupSync("g", 0).passed, true);
  });

  it("a rule's throw propagates from every run mode", () => {
    const error = new Error("boom");
    const e = new SyncRulesEngine([new SyncAndRule("all", [throwing("broken", error, [])], "g")]);

    assert.throws(() => e.runAllSync(0), (thrown) => thrown === error);
    assert.throws(() => e.runNamedSync("all", 0), (thrown) => thrown === error);
    assert.throws(() => e.runGroupSync("g", 0), (thrown) => thrown === error);
  });

  it("names and groups are snapshots taken at construction", () => {
    const rules = [counting("a", true, [], "g")];
    const e = new SyncRulesEngine(rules);

    rules.push(counting("b", false, [], "h"));

    assert.deepEqual(e.ruleNames, ["a"]);
    assert.deepEqual(e.groupNames, ["g"]);
    assert.equal(e.runAllSync(0).passed, true);
  });

  it("refuses an asynchronous rule and prints its counts", () => {
    assert.throws(() => new SyncRulesEngine([new FunctionRule("async", async () => ({ passed: true }))]), /SyncRulesEngine: accepts only synchronous rules/);
    const e = engine([]);
    assert.equal(String(e), "SyncRulesEngine — 4 rule(s), 2 group(s)");
    assert.equal(e[inspect](), e.toString());
  });
});

describe("differential: the synchronous family against FunctionRule over the same predicates", () => {
  const LEAVES = 7;
  const bit = (index, log) => (mask) => {
    log.push(`leaf${index}`);
    return { passed: (mask & (1 << index)) !== 0, detail: `bit ${index}`, data: index };
  };
  const atLeastTwo = (_latest, soFar, total) => {
    const passed = soFar.filter((r) => r.passed).length;
    if (passed >= 2) return true;
    return passed + (total - soFar.length) < 2 ? false : undefined;
  };
  const sequential = new SequentialEvaluator(atLeastTwo, false);

  function syncTree(log) {
    const leaf = (i) => new SyncFunctionRule(`leaf${i}`, bit(i, log));
    const two = [leaf(3), leaf(4), leaf(5)];
    const custom = {
      name: "two",
      evaluateSync: (ctx) => sequential.evaluateSync("two", two, ctx),
      evaluate: async (ctx) => sequential.evaluateSync("two", two, ctx),
    };
    return new SyncAndRule("all", [
      new SyncOrRule("any", [leaf(0), leaf(1)]),
      new SyncNotRule("not", leaf(2)),
      custom,
      new SyncOrRule("empty-or", []),
      leaf(6),
    ]);
  }

  function asyncTree(log) {
    const leaf = (i) => {
      const predicate = bit(i, log);
      return new FunctionRule(`leaf${i}`, async (ctx) => predicate(ctx));
    };
    const two = [leaf(3), leaf(4), leaf(5)];
    const custom = { name: "two", evaluate: (ctx) => sequential.evaluate("two", two, ctx) };
    return new AndRule("all", [new OrRule("any", [leaf(0), leaf(1)]), new NotRule("not", leaf(2)), custom, new OrRule("empty-or", []), leaf(6)]);
  }

  it("every form returns the same result in the same order for every context", async () => {
    for (let mask = 0; mask < 1 << LEAVES; mask++) {
      const syncLog = [];
      const syncAsyncLog = [];
      const asyncLog = [];

      const sync = syncTree(syncLog).evaluateSync(mask);
      const syncAsync = await syncTree(syncAsyncLog).evaluate(mask);
      const asyncResult = await asyncTree(asyncLog).evaluate(mask);

      assert.equal(shape(sync), shape(asyncResult), `mask ${mask}`);
      assert.equal(shape(syncAsync), shape(asyncResult), `mask ${mask}`);
      assert.deepEqual(syncLog, asyncLog, `mask ${mask}`);
      assert.deepEqual(syncAsyncLog, asyncLog, `mask ${mask}`);
    }
  });

  it("the engines return the same run results for every context", async () => {
    const runShape = (run) => `${run.passed}|${run.results.map(shape).join("|")}`;
    for (let mask = 0; mask < 8; mask++) {
      const syncEngine = new SyncRulesEngine([
        new SyncFunctionRule("a", bit(0, []), "g"),
        new SyncNotRule("b", new SyncFunctionRule("b-inner", bit(1, [])), "g"),
        new SyncFunctionRule("c", bit(2, [])),
      ]);
      const asyncEngine = new RulesEngine([
        new FunctionRule("a", async (m) => bit(0, [])(m), "g"),
        new NotRule("b", new FunctionRule("b-inner", async (m) => bit(1, [])(m)), "g"),
        new FunctionRule("c", async (m) => bit(2, [])(m)),
      ]);

      assert.equal(runShape(syncEngine.runAllSync(mask)), runShape(await asyncEngine.runAll(mask)));
      assert.equal(runShape(syncEngine.runGroupSync("g", mask)), runShape(await asyncEngine.runGroup("g", mask)));
      assert.equal(shape(syncEngine.runNamedSync("b", mask)), shape(await asyncEngine.runNamed("b", mask)));
    }
  });
});
