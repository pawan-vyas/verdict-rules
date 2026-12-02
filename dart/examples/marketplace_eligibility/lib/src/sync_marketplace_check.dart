/// The same checks as `buildSellerCheck`, `buildBuyerCheck` and
/// `buildComplianceCatalog`, built from the synchronous rule family.
///
/// Every check here only reads its context, so the example also builds from
/// [SyncFunctionRule], [SyncAndRule], [SyncProjectingRule] and
/// [SyncRulesEngine]. The test suite runs the shared fixture through both
/// builds and requires identical results.
library;

import 'package:verdict_rules/verdict_rules.dart';

import 'contexts.dart';
import 'marketplace_check.dart';
import 'sync_projecting_rule.dart';

PredicateOutcome _isVerifiedIdentity(IdentityFlag context) =>
    PredicateOutcome(context.verified);

/// The synchronous `buildSellerCheck`.
(SyncAndRule<SellerListingContext>, SyncRule<SellerListingContext>)
    buildSellerCheckSync() {
  final sellerVerified = SyncProjectingRule<SellerListingContext, IdentityFlag>(
    SyncFunctionRule('is_verified_identity', _isVerifiedIdentity),
    (ctx) => IdentityFlag(verified: ctx.sellerVerified),
  );
  final listingEligible =
      SyncAndRule<SellerListingContext>('listing_eligible', [
    sellerVerified,
    SyncFunctionRule('price_floor_met',
        (c) => PredicateOutcome(c.listingPriceCents >= priceFloorCents)),
    SyncFunctionRule('category_allowed',
        (c) => PredicateOutcome(allowedCategories.contains(c.category))),
  ]);
  return (listingEligible, sellerVerified);
}

/// The synchronous `buildBuyerCheck`.
(SyncAndRule<BuyerPurchaseContext>, SyncRule<BuyerPurchaseContext>)
    buildBuyerCheckSync() {
  final buyerVerified = SyncProjectingRule<BuyerPurchaseContext, IdentityFlag>(
    SyncFunctionRule('is_verified_identity', _isVerifiedIdentity),
    (ctx) => IdentityFlag(verified: ctx.buyerVerified),
  );
  final purchaseEligible =
      SyncAndRule<BuyerPurchaseContext>('purchase_eligible', [
    buyerVerified,
    SyncFunctionRule('sufficient_balance',
        (c) => PredicateOutcome(c.buyerBalanceCents >= c.purchaseAmountCents)),
    SyncFunctionRule('purchase_limit_not_exceeded',
        (c) => PredicateOutcome(c.purchaseAmountCents <= purchaseLimitCents)),
  ]);
  return (purchaseEligible, buyerVerified);
}

/// The synchronous `buildComplianceCatalog`.
SyncRulesEngine<Context> buildComplianceCatalogSync() =>
    SyncRulesEngine<Context>([
      SyncFunctionRule(
          'high_value_flag',
          (c) => PredicateOutcome(
              (c['amount_cents'] as int) > highValueThresholdCents)),
      SyncFunctionRule(
          'blocked_country_flag',
          (c) => PredicateOutcome(
              blockedCountries.contains(c['country'] as String))),
      SyncFunctionRule(
          'new_seller_flag',
          (c) => PredicateOutcome(
              (c['seller_age_days'] as int) < newSellerThresholdDays)),
    ]);
