using AbpAdmin.Ordering.Quotes;
using Shouldly;
using Xunit;

namespace AbpAdmin.Ordering;

public class QuoteFeeMathTests
{
    [Theory]
    [InlineData("0.971", "0.01", "0", "0.006", true, "160.17")]
    [InlineData("0.971", "0.30", "0", "0.029", true, "23.14")]
    [InlineData("0", "0.30", "0", "0.029", true, null)]
    [InlineData("0.001", "5", "0", "0.029", true, null)]
    [InlineData("0.971", "0.01", "0", "0", false, null)]
    [InlineData("0.971", "0.01", "1", "0.006", false, null)]
    [InlineData("0.971", "0.01", "0.5", "-0.01", false, null)]
    public void TryComputeXMin_Table(string s, string f, string feeRate, string r, bool expectedOk, string? expectedXMin)
    {
        var ok = QuoteFeeMath.TryComputeXMin(
            decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(f, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(feeRate, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(r, System.Globalization.CultureInfo.InvariantCulture),
            out var xMin, out var error);

        ok.ShouldBe(expectedOk);
        if (!expectedOk)
        {
            error.ShouldNotBeNullOrWhiteSpace();
            xMin.ShouldBeNull();
        }
        else if (expectedXMin == null)
        {
            error.ShouldBeNull();
            xMin.ShouldBeNull();
        }
        else
        {
            error.ShouldBeNull();
            xMin.ShouldNotBeNull();
            xMin.Value.ShouldBe(decimal.Parse(expectedXMin, System.Globalization.CultureInfo.InvariantCulture));
            xMin.Value.ShouldBeGreaterThan(0m);
        }
    }

    [Fact]
    public void Wechat_PayAmount_Multiplies_UsdCnyRate_Stripe_Does_Not()
    {
        var usd = 10m;
        var rate = 7.2m;

        var wechat = QuoteFeeMath.ComputePayAmount(usd * rate, 0.006m, 0.01m);
        var stripe = QuoteFeeMath.ComputePayAmount(usd, 0.029m, 0.30m);

        wechat.ShouldBe(72.45m);
        stripe.ShouldBe(10.59m);
    }

    [Fact]
    public void ComputePayAmount_Ceils_To_Cents()
    {
        QuoteFeeMath.ComputePayAmount(10m, 0.029m, 0.30m).ShouldBe(10.59m);
        QuoteFeeMath.ComputePayAmount(10.001m, 0.029m, 0.30m).ShouldBe(10.60m);
        QuoteFeeMath.ComputePayAmount(72m, 0.006m, 0.01m).ShouldBe(72.45m);
    }
}
