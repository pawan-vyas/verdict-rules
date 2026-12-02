using VerdictRules;

namespace MarketplaceEligibility;

/// <summary>
/// The same checks as <see cref="MarketplaceCheck"/>, built from the
/// synchronous rule family.
/// </summary>
/// <remarks>
/// Every check here only reads its context, so the example also builds from
/// <see cref="SyncFunctionRule{TContext}"/>, <see cref="SyncAndRule{TContext}"/>,
/// <see cref="SyncProjectingRule{TOuter, TInner}"/> and <see cref="SyncRulesEngine"/>.
/// The test suite runs the shared fixture through both builds and requires
/// identical results.
/// </remarks>
public static class SyncMarketplaceCheck
{
    private static PredicateOutcome IsVerifiedIdentity(IdentityFlag context) => new(context.Verified);

    /// <summary>The synchronous <see cref="MarketplaceCheck.BuildSellerCheck"/>.</summary>
    public static (SyncAndRule<SellerListingContext> ListingEligible, ISyncRule<SellerListingContext> SellerVerified) BuildSellerCheck()
    {
        var sellerVerified = new SyncProjectingRule<SellerListingContext, IdentityFlag>(
            new SyncFunctionRule<IdentityFlag>("is_verified_identity", IsVerifiedIdentity),
            ctx => new IdentityFlag(ctx.SellerVerified));
        var listingEligible = new SyncAndRule<SellerListingContext>("listing_eligible",
        [
            sellerVerified,
            new SyncFunctionRule<SellerListingContext>("price_floor_met", c => new PredicateOutcome(c.ListingPriceCents >= MarketplaceCheck.PriceFloorCents)),
            new SyncFunctionRule<SellerListingContext>("category_allowed", c => new PredicateOutcome(MarketplaceCheck.AllowedCategories.Contains(c.Category))),
        ]);
        return (listingEligible, sellerVerified);
    }

    /// <summary>The synchronous <see cref="MarketplaceCheck.BuildBuyerCheck"/>.</summary>
    public static (SyncAndRule<BuyerPurchaseContext> PurchaseEligible, ISyncRule<BuyerPurchaseContext> BuyerVerified) BuildBuyerCheck()
    {
        var buyerVerified = new SyncProjectingRule<BuyerPurchaseContext, IdentityFlag>(
            new SyncFunctionRule<IdentityFlag>("is_verified_identity", IsVerifiedIdentity),
            ctx => new IdentityFlag(ctx.BuyerVerified));
        var purchaseEligible = new SyncAndRule<BuyerPurchaseContext>("purchase_eligible",
        [
            buyerVerified,
            new SyncFunctionRule<BuyerPurchaseContext>("sufficient_balance", c => new PredicateOutcome(c.BuyerBalanceCents >= c.PurchaseAmountCents)),
            new SyncFunctionRule<BuyerPurchaseContext>("purchase_limit_not_exceeded", c => new PredicateOutcome(c.PurchaseAmountCents <= MarketplaceCheck.PurchaseLimitCents)),
        ]);
        return (purchaseEligible, buyerVerified);
    }

    /// <summary>The synchronous <see cref="MarketplaceCheck.BuildComplianceCatalog"/>.</summary>
    public static SyncRulesEngine BuildComplianceCatalog() => new(
    [
        new SyncFunctionRule("high_value_flag", c => new PredicateOutcome((int)c["amount_cents"]! > MarketplaceCheck.HighValueThresholdCents)),
        new SyncFunctionRule("blocked_country_flag", c => new PredicateOutcome(MarketplaceCheck.BlockedCountries.Contains((string)c["country"]!))),
        new SyncFunctionRule("new_seller_flag", c => new PredicateOutcome((int)c["seller_age_days"]! < MarketplaceCheck.NewSellerThresholdDays)),
    ]);
}
