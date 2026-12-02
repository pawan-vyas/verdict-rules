/**
 * Marketplace eligibility, implemented with verdict-rules.
 *
 * See fixtures/marketplace_eligibility/README.md for the design and the fixture
 * contract.
 */
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

import { AndRule, FunctionRule, RulesEngine, SyncAndRule, SyncFunctionRule, SyncRulesEngine } from "verdict-rules";

const __dirname = dirname(fileURLToPath(import.meta.url));
// Fixture data lives at the repo root, shared by every language's own port of
// this example -- see fixtures/marketplace_eligibility/README.md for the contract.
const FIXTURES = join(__dirname, "..", "..", "..", "fixtures", "marketplace_eligibility");

/**
 * Read the shared policy numbers this example evaluates against.
 *
 * Read from the fixture rather than written as literals here, so the four
 * ports cannot drift from each other or from the data their suites assert
 * against -- changing a number in one place changes every port at once.
 *
 * @param {string} path
 */
export function loadThresholds(path) {
  return JSON.parse(readFileSync(path, "utf8"));
}

const THRESHOLDS = loadThresholds(join(FIXTURES, "thresholds.json"));

export const PRICE_FLOOR_CENTS = THRESHOLDS.price_floor_cents;
export const ALLOWED_CATEGORIES = THRESHOLDS.allowed_categories;
export const PURCHASE_LIMIT_CENTS = THRESHOLDS.purchase_limit_cents;
export const HIGH_VALUE_THRESHOLD_CENTS = THRESHOLDS.high_value_threshold_cents;
export const BLOCKED_COUNTRIES = THRESHOLDS.blocked_countries;
export const NEW_SELLER_THRESHOLD_DAYS = THRESHOLDS.new_seller_threshold_days;

/** @typedef {{ verified: boolean }} IdentityFlag */
/** @typedef {{ sellerId: string, sellerVerified: boolean, listingPriceCents: number, category: string }} SellerListingContext */
/** @typedef {{ buyerId: string, buyerVerified: boolean, purchaseAmountCents: number, buyerBalanceCents: number }} BuyerPurchaseContext */

/**
 * Adapts a rule built against TInner to run inside a composite built on TOuter.
 *
 * Not part of verdict-rules itself. See
 * docs/extending/reusing-a-rule-across-contexts/js.md.
 */
export class ProjectingRule {
  /**
   * @param {import("verdict-rules").Rule<any>} inner
   * @param {(outer: any) => any} project
   */
  constructor(inner, project) {
    this.name = inner.name;
    this.group = inner.group;
    this.inner = inner;
    this.project = project;
  }

  evaluate(context) {
    return this.inner.evaluate(this.project(context));
  }
}

/** Reused on both sides via ProjectingRule. */
async function isVerifiedIdentity(context) {
  return { passed: context.verified };
}

function sellerIdentityRule() {
  const inner = new FunctionRule("is_verified_identity", isVerifiedIdentity);
  return new ProjectingRule(inner, (ctx) => ({ verified: ctx.sellerVerified }));
}

function buyerIdentityRule() {
  const inner = new FunctionRule("is_verified_identity", isVerifiedIdentity);
  return new ProjectingRule(inner, (ctx) => ({ verified: ctx.buyerVerified }));
}

async function priceFloorMet(context) {
  return {
    passed: context.listingPriceCents >= PRICE_FLOOR_CENTS,
    detail: `${context.listingPriceCents} vs ${PRICE_FLOOR_CENTS}`,
  };
}

async function categoryAllowed(context) {
  return { passed: ALLOWED_CATEGORIES.includes(context.category) };
}

async function sufficientBalance(context) {
  return { passed: context.buyerBalanceCents >= context.purchaseAmountCents };
}

async function purchaseLimitNotExceeded(context) {
  return { passed: context.purchaseAmountCents <= PURCHASE_LIMIT_CENTS };
}

/**
 * Build the typed listing-eligibility composite for one seller.
 *
 * @returns {{ listingEligible: AndRule<SellerListingContext>, sellerVerified: ProjectingRule }}
 *   The full composite, and the identity sub-rule alone.
 */
export function buildSellerCheck() {
  const sellerVerified = sellerIdentityRule();
  const listingEligible = new AndRule("listing_eligible", [
    sellerVerified,
    new FunctionRule("price_floor_met", priceFloorMet),
    new FunctionRule("category_allowed", categoryAllowed),
  ]);
  return { listingEligible, sellerVerified };
}

/**
 * Build the typed purchase-eligibility composite for one buyer.
 *
 * @returns {{ purchaseEligible: AndRule<BuyerPurchaseContext>, buyerVerified: ProjectingRule }}
 */
export function buildBuyerCheck() {
  const buyerVerified = buyerIdentityRule();
  const purchaseEligible = new AndRule("purchase_eligible", [
    buyerVerified,
    new FunctionRule("sufficient_balance", sufficientBalance),
    new FunctionRule("purchase_limit_not_exceeded", purchaseLimitNotExceeded),
  ]);
  return { purchaseEligible, buyerVerified };
}

async function highValueFlag(context) {
  return { passed: context.amount_cents > HIGH_VALUE_THRESHOLD_CENTS };
}

async function blockedCountryFlag(context) {
  return { passed: BLOCKED_COUNTRIES.includes(context.country) };
}

async function newSellerFlag(context) {
  return { passed: context.seller_age_days < NEW_SELLER_THRESHOLD_DAYS };
}

/**
 * Build the dict-context compliance catalog.
 *
 * Unlike the seller/buyer sides, this is deliberately untyped. See
 * docs/architecture/README.md#generic-context.
 *
 * @returns {RulesEngine<import("verdict-rules").Context>}
 */
export function buildComplianceCatalog() {
  return new RulesEngine([
    new FunctionRule("high_value_flag", highValueFlag),
    new FunctionRule("blocked_country_flag", blockedCountryFlag),
    new FunctionRule("new_seller_flag", newSellerFlag),
  ]);
}

// --- The same checks, synchronously ---------------------------------------
//
// Every check above only reads its context, so the example also builds from
// the synchronous family -- plain predicates, SyncFunctionRule, SyncAndRule
// and SyncRulesEngine -- evaluated with evaluateSync / run*Sync. The test
// suite runs the shared fixture through both builds and requires identical
// results.

/**
 * The synchronous {@link ProjectingRule}: adapts a synchronous rule to run
 * inside a synchronous composite over another context. Both forms agree, as
 * every synchronous rule's must.
 */
export class SyncProjectingRule {
  constructor(inner, project) {
    this.name = inner.name;
    this.group = inner.group;
    this.inner = inner;
    this.project = project;
  }

  evaluateSync(context) {
    return this.inner.evaluateSync(this.project(context));
  }

  async evaluate(context) {
    return this.evaluateSync(context);
  }
}

const isVerifiedIdentityNow = (context) => ({ passed: context.verified });

/** The synchronous {@link buildSellerCheck}. */
export function buildSellerCheckSync() {
  const sellerVerified = new SyncProjectingRule(new SyncFunctionRule("is_verified_identity", isVerifiedIdentityNow), (ctx) => ({
    verified: ctx.sellerVerified,
  }));
  const listingEligible = new SyncAndRule("listing_eligible", [
    sellerVerified,
    new SyncFunctionRule("price_floor_met", (c) => ({
      passed: c.listingPriceCents >= PRICE_FLOOR_CENTS,
      detail: `${c.listingPriceCents} vs ${PRICE_FLOOR_CENTS}`,
    })),
    new SyncFunctionRule("category_allowed", (c) => ({ passed: ALLOWED_CATEGORIES.includes(c.category) })),
  ]);
  return { listingEligible, sellerVerified };
}

/** The synchronous {@link buildBuyerCheck}. */
export function buildBuyerCheckSync() {
  const buyerVerified = new SyncProjectingRule(new SyncFunctionRule("is_verified_identity", isVerifiedIdentityNow), (ctx) => ({
    verified: ctx.buyerVerified,
  }));
  const purchaseEligible = new SyncAndRule("purchase_eligible", [
    buyerVerified,
    new SyncFunctionRule("sufficient_balance", (c) => ({ passed: c.buyerBalanceCents >= c.purchaseAmountCents })),
    new SyncFunctionRule("purchase_limit_not_exceeded", (c) => ({ passed: c.purchaseAmountCents <= PURCHASE_LIMIT_CENTS })),
  ]);
  return { purchaseEligible, buyerVerified };
}

/** The synchronous {@link buildComplianceCatalog}. */
export function buildComplianceCatalogSync() {
  return new SyncRulesEngine([
    new SyncFunctionRule("high_value_flag", (c) => ({ passed: c.amount_cents > HIGH_VALUE_THRESHOLD_CENTS })),
    new SyncFunctionRule("blocked_country_flag", (c) => ({ passed: BLOCKED_COUNTRIES.includes(c.country) })),
    new SyncFunctionRule("new_seller_flag", (c) => ({ passed: c.seller_age_days < NEW_SELLER_THRESHOLD_DAYS })),
  ]);
}

export function loadSellers(path) {
  return JSON.parse(readFileSync(path, "utf8"));
}

export function loadBuyers(path) {
  return JSON.parse(readFileSync(path, "utf8"));
}

export function loadComplianceEvents(path) {
  return JSON.parse(readFileSync(path, "utf8"));
}

/** @returns {SellerListingContext} */
export function sellerContext(sellerId, row) {
  return {
    sellerId,
    sellerVerified: row.seller_verified,
    listingPriceCents: row.listing_price_cents,
    category: row.category,
  };
}

/** @returns {BuyerPurchaseContext} */
export function buyerContext(buyerId, row) {
  return {
    buyerId,
    buyerVerified: row.buyer_verified,
    purchaseAmountCents: row.purchase_amount_cents,
    buyerBalanceCents: row.buyer_balance_cents,
  };
}

async function demo() {
  const sellers = loadSellers(join(FIXTURES, "sellers.json"));
  const buyers = loadBuyers(join(FIXTURES, "buyers.json"));
  const events = loadComplianceEvents(join(FIXTURES, "compliance_events.json"));
  const catalog = buildComplianceCatalog();

  console.log("=== Marketplace Eligibility -- Demo ===\n");
  console.log("--- Sellers ---");
  for (const [sellerId, row] of Object.entries(sellers)) {
    const { listingEligible } = buildSellerCheck();
    const result = await listingEligible.evaluate(sellerContext(sellerId, row));
    console.log(`${sellerId.padEnd(14)}: ${result.passed ? "ELIGIBLE" : "NOT ELIGIBLE"}`);
  }

  console.log("\n--- Buyers ---");
  for (const [buyerId, row] of Object.entries(buyers)) {
    const { purchaseEligible } = buildBuyerCheck();
    const result = await purchaseEligible.evaluate(buyerContext(buyerId, row));
    console.log(`${buyerId.padEnd(14)}: ${result.passed ? "ELIGIBLE" : "NOT ELIGIBLE"}`);
  }

  console.log("\n--- Compliance events (one shared, untyped engine) ---");
  for (const [eventId, row] of Object.entries(events)) {
    const fired = [];
    for (const name of catalog.ruleNames) {
      if ((await catalog.runNamed(name, row)).passed) fired.push(name);
    }
    console.log(`${eventId.padEnd(22)}: ${fired.length ? JSON.stringify(fired) : "clean"}`);
  }
}

if (import.meta.url === `file://${process.argv[1]}`) {
  await demo();
}
