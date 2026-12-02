/// The shared fixture a second time, through the synchronous build: every
/// expectation holds, and every result equals the asynchronous build's.
library;

import 'dart:io';

import 'package:marketplace_eligibility/marketplace_eligibility.dart';
import 'package:test/test.dart';
import 'package:verdict_rules/verdict_rules.dart';

final _fixtures = Directory(
        '${Directory.current.path}/../../../fixtures/marketplace_eligibility')
    .absolute
    .path;
final _sellers = loadSellers('$_fixtures/sellers.json');
final _buyers = loadBuyers('$_fixtures/buyers.json');
final _events = loadComplianceEvents('$_fixtures/compliance_events.json');

String _shape(RuleResult r) =>
    '${r.ruleName}:${r.passed}:${r.detail}:${r.decidedByIndices}'
    '(${r.subResults.map(_shape).join(';')})';

void main() {
  for (final MapEntry(key: sellerId, value: raw) in _sellers.entries) {
    test('$sellerId matches', () async {
      final row = raw as Map<String, Object?>;
      final expected = row['expected'] as Map<String, Object?>;
      final context = sellerContext(sellerId, row);
      final (listingEligible, sellerVerified) = buildSellerCheckSync();
      final (asyncListing, asyncVerified) = buildSellerCheck();

      expect(sellerVerified.evaluateSync(context).passed,
          expected['seller_verified']);
      expect(listingEligible.evaluateSync(context).passed,
          expected['listing_eligible']);
      expect(_shape(listingEligible.evaluateSync(context)),
          _shape(await asyncListing.evaluate(context)));
      expect(_shape(await sellerVerified.evaluate(context)),
          _shape(await asyncVerified.evaluate(context)));
    });
  }

  for (final MapEntry(key: buyerId, value: raw) in _buyers.entries) {
    test('$buyerId matches', () async {
      final row = raw as Map<String, Object?>;
      final expected = row['expected'] as Map<String, Object?>;
      final context = buyerContext(buyerId, row);
      final (purchaseEligible, buyerVerified) = buildBuyerCheckSync();
      final (asyncPurchase, _) = buildBuyerCheck();

      expect(buyerVerified.evaluateSync(context).passed,
          expected['buyer_verified']);
      expect(purchaseEligible.evaluateSync(context).passed,
          expected['purchase_eligible']);
      expect(_shape(purchaseEligible.evaluateSync(context)),
          _shape(await asyncPurchase.evaluate(context)));
    });
  }

  for (final MapEntry(key: eventId, value: raw) in _events.entries) {
    test('$eventId matches', () async {
      final row = raw as Map<String, Object?>;
      final expected = row['expected'] as Map<String, Object?>;
      final catalog = buildComplianceCatalogSync();
      final asyncCatalog = buildComplianceCatalog();

      expect(catalog.ruleNames, asyncCatalog.ruleNames);
      for (final flag in catalog.ruleNames) {
        expect(catalog.runNamedSync(flag, row).passed, expected[flag],
            reason: '$eventId/$flag');
        expect(_shape(catalog.runNamedSync(flag, row)),
            _shape(await asyncCatalog.runNamed(flag, row)));
      }
    });
  }
}
