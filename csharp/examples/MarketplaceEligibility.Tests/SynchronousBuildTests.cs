using VerdictRules;
using Xunit;

namespace MarketplaceEligibility.Tests;

/// <summary>
/// The shared fixture a second time, through the synchronous build: every
/// expectation holds, and every result equals the asynchronous build's.
/// </summary>
public class SynchronousBuildTests
{
    private static string Shape(RuleResult r) =>
        $"{r.RuleName}:{r.Passed}:{r.Detail}:[{string.Join(",", r.DecidedByIndices)}]({string.Join(";", r.SubResults.Select(Shape))})";

    public static IEnumerable<object[]> SellerIds() => SharedFixture.Sellers.Keys.Select(id => new object[] { id });

    public static IEnumerable<object[]> BuyerIds() => SharedFixture.Buyers.Keys.Select(id => new object[] { id });

    public static IEnumerable<object[]> EventIds() => SharedFixture.Events.Keys.Select(id => new object[] { id });

    [Theory]
    [MemberData(nameof(SellerIds))]
    public async Task EverySellerMatches(string sellerId)
    {
        var row = SharedFixture.Sellers[sellerId];
        var expected = row.GetProperty("expected");
        var context = MarketplaceCheck.SellerContext(sellerId, row);
        var (listingEligible, sellerVerified) = SyncMarketplaceCheck.BuildSellerCheck();
        var (asyncListing, asyncVerified) = MarketplaceCheck.BuildSellerCheck();

        Assert.Equal(expected.GetProperty("seller_verified").GetBoolean(), sellerVerified.Evaluate(context).Passed);
        Assert.Equal(expected.GetProperty("listing_eligible").GetBoolean(), listingEligible.Evaluate(context).Passed);
        Assert.Equal(Shape(await asyncListing.EvaluateAsync(context)), Shape(listingEligible.Evaluate(context)));
        Assert.Equal(Shape(await asyncVerified.EvaluateAsync(context)), Shape(await sellerVerified.EvaluateAsync(context)));
    }

    [Theory]
    [MemberData(nameof(BuyerIds))]
    public async Task EveryBuyerMatches(string buyerId)
    {
        var row = SharedFixture.Buyers[buyerId];
        var expected = row.GetProperty("expected");
        var context = MarketplaceCheck.BuyerContext(buyerId, row);
        var (purchaseEligible, buyerVerified) = SyncMarketplaceCheck.BuildBuyerCheck();
        var (asyncPurchase, _) = MarketplaceCheck.BuildBuyerCheck();

        Assert.Equal(expected.GetProperty("buyer_verified").GetBoolean(), buyerVerified.Evaluate(context).Passed);
        Assert.Equal(expected.GetProperty("purchase_eligible").GetBoolean(), purchaseEligible.Evaluate(context).Passed);
        Assert.Equal(Shape(await asyncPurchase.EvaluateAsync(context)), Shape(purchaseEligible.Evaluate(context)));
    }

    [Theory]
    [MemberData(nameof(EventIds))]
    public async Task EveryComplianceEventMatches(string eventId)
    {
        var row = SharedFixture.Events[eventId];
        var context = MarketplaceCheck.ComplianceContext(row);
        var catalog = SyncMarketplaceCheck.BuildComplianceCatalog();
        var asyncCatalog = MarketplaceCheck.BuildComplianceCatalog();

        Assert.Equal(asyncCatalog.RuleNames, catalog.RuleNames);
        foreach (var flag in catalog.RuleNames)
        {
            Assert.Equal(row.GetProperty("expected").GetProperty(flag).GetBoolean(), catalog.RunNamed(flag, context).Passed);
            Assert.Equal(Shape(await asyncCatalog.RunNamedAsync(flag, context)), Shape(catalog.RunNamed(flag, context)));
        }
    }

    [Fact]
    public async Task TheSynchronousProjectionReportsCancellationAndFaultsWithoutThrowing()
    {
        var failing = new SyncProjectingRule<int, int>(new SyncFunctionRule<int>("boom", _ => throw new InvalidOperationException()), n => n);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => failing.EvaluateAsync(0, new CancellationToken(canceled: true)));
        var task = failing.EvaluateAsync(0);
        Assert.True(task.IsFaulted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
    }
}
