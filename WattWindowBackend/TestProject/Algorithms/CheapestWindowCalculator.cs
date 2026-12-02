using Core;
using Domain.model;
using Xunit;

namespace Tests.Algorithms;

public class CheapestWindowCalculatorTests
{
    private readonly CheapestWindowCalculator _calculator = new();

    private static readonly DateTime BaseDate =
        new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);

    private static PriceSlot CreatePriceSlot(
        int startMinutes,
        int endMinutes,
        decimal price,
        string market = "AT",
        DateTime? origin = null)
    {
        var date = origin ?? BaseDate;

        return new PriceSlot
        {
            Market = market,
            StartUtc = date.AddMinutes(startMinutes),
            EndUtc = date.AddMinutes(endMinutes),
            PriceEurPerMWh = price,
            FetchedAtUtc = date
        };
    }

    private static void AssertRecommendation(
        WindowRecommendation? result,
        DateTime expectedStart,
        DateTime expectedEnd,
        decimal expectedCost,
        decimal expectedEnergy)
    {
        Assert.NotNull(result);

        Assert.Equal<DateTime>(
            expectedStart, result!.StartUtc);

        Assert.Equal<DateTime>(
            expectedEnd, result.EndUtc);

        Assert.Equal(
            expectedCost, result.EstimatedCostEur, 10);

        Assert.Equal(
            expectedEnergy, result.EnergyKWh, 10);
    }

    [Fact]
    public void Calculate_ReturnsCheapestWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 90),
            CreatePriceSlot(60, 120, 70),
            CreatePriceSlot(120, 180, 25),
            CreatePriceSlot(180, 240, 10),
            CreatePriceSlot(240, 300, 35),
            CreatePriceSlot(300, 360, 85)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1500,
            BaseDate,
            BaseDate.AddHours(6));

        AssertRecommendation(
            result,
            BaseDate.AddHours(2),
            BaseDate.AddHours(4),
            0.0525m,
            3m);
    }

    [Fact]
    public void Calculate_WithSinglePriceSlot_ReturnsWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(1));

        AssertRecommendation(
            result,
            BaseDate,
            BaseDate.AddHours(1),
            0.10m,
            1m);
    }

    [Fact]
    public void Calculate_WithNegativePrices_ReturnsNegativeCost()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, -50),
            CreatePriceSlot(120, 180, 20)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        AssertRecommendation(
            result,
            BaseDate.AddHours(1),
            BaseDate.AddHours(2),
            -0.05m,
            1m);
    }

    [Fact]
    public void Calculate_WithZeroPrice_ReturnsZeroCost()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 0),
            CreatePriceSlot(120, 180, 50)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        AssertRecommendation(
            result,
            BaseDate.AddHours(1),
            BaseDate.AddHours(2),
            0m,
            1m);
    }

    [Fact]
    public void Calculate_WithEqualPrices_ReturnsEarliestWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 50),
            CreatePriceSlot(60, 120, 50),
            CreatePriceSlot(120, 180, 50)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        AssertRecommendation(
            result,
            BaseDate,
            BaseDate.AddHours(1),
            0.05m,
            1m);
    }

    [Fact]
    public void Calculate_WithFifteenMinuteSlots_ReturnsCheapestWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 15, 100),
            CreatePriceSlot(15, 30, 20),
            CreatePriceSlot(30, 45, 10),
            CreatePriceSlot(45, 60, 80)
        };

        var result = _calculator.Calculate(
            prices,
            30,
            1000,
            BaseDate,
            BaseDate.AddHours(1));

        AssertRecommendation(
            result,
            BaseDate.AddMinutes(15),
            BaseDate.AddMinutes(45),
            0.0075m,
            0.5m);
    }

    [Fact]
    public void Calculate_WithMixedIntervalLengths_ReturnsCheapestWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 15, 100),
            CreatePriceSlot(15, 45, 20),
            CreatePriceSlot(45, 60, 40)
        };

        var result = _calculator.Calculate(
            prices,
            45,
            1000,
            BaseDate,
            BaseDate.AddHours(1));

        AssertRecommendation(
            result,
            BaseDate.AddMinutes(15),
            BaseDate.AddHours(1),
            0.02m,
            0.75m);
    }

    [Fact]
    public void Calculate_WithRuntimeShorterThanSlot_ReturnsPartialWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 20)
        };

        var result = _calculator.Calculate(
            prices,
            15,
            1000,
            BaseDate,
            BaseDate.AddHours(2));

        AssertRecommendation(
            result,
            BaseDate.AddHours(1),
            BaseDate.AddMinutes(75),
            0.005m,
            0.25m);
    }

    [Fact]
    public void Calculate_WithNinetyMinuteRuntime_UsesPartialIntervals()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 20),
            CreatePriceSlot(120, 180, 80)
        };

        var result = _calculator.Calculate(
            prices,
            90,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        AssertRecommendation(
            result,
            BaseDate.AddHours(1),
            BaseDate.AddMinutes(150),
            0.06m,
            1.5m);
    }

    [Fact]
    public void Calculate_CanStartBetweenPriceBoundaries()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 80),
            CreatePriceSlot(60, 120, 20),
            CreatePriceSlot(120, 180, 100)
        };

        var result = _calculator.Calculate(
            prices,
            90,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        AssertRecommendation(
            result,
            BaseDate.AddMinutes(30),
            BaseDate.AddHours(2),
            0.06m,
            1.5m);
    }

    [Fact]
    public void Calculate_RespectsEarliestStart()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 10),
            CreatePriceSlot(60, 120, 100)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate.AddMinutes(30),
            BaseDate.AddHours(2));

        AssertRecommendation(
            result,
            BaseDate.AddMinutes(30),
            BaseDate.AddMinutes(90),
            0.055m,
            1m);
    }

    [Fact]
    public void Calculate_RespectsLatestEnd()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 10)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddMinutes(90));

        AssertRecommendation(
            result,
            BaseDate.AddMinutes(30),
            BaseDate.AddMinutes(90),
            0.055m,
            1m);
    }

    [Fact]
    public void Calculate_WithEmptyPrices_ReturnsNull()
    {
        var prices = new List<PriceSlot>();

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(2));

        Assert.Null(result);
    }

    [Fact]
    public void Calculate_WithInsufficientPriceCoverage_ReturnsNull()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        Assert.Null(result);
    }

    [Fact]
    public void Calculate_WithRuntimeLongerThanAllowedWindow_ReturnsNull()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 50)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            BaseDate,
            BaseDate.AddHours(1));

        Assert.Null(result);
    }

    [Fact]
    public void Calculate_WithGapInPrices_ReturnsNull()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(120, 180, 20)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        Assert.Null(result);
    }

    [Fact]
    public void Calculate_WithGap_SkipsInvalidWindows()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 10),
            CreatePriceSlot(120, 180, 60),
            CreatePriceSlot(180, 240, 70)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            BaseDate,
            BaseDate.AddHours(4));

        AssertRecommendation(
            result,
            BaseDate.AddHours(2),
            BaseDate.AddHours(4),
            0.13m,
            2m);
    }

    [Fact]
    public void Calculate_WithPricesOutsideRequestedRange_ReturnsNull()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100)
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate.AddHours(2),
            BaseDate.AddHours(3));

        Assert.Null(result);
    }

    [Fact]
    public void Calculate_WithUnsortedPrices_SortsThemCorrectly()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(120, 180, 10),
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 50)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            BaseDate,
            BaseDate.AddHours(3));

        AssertRecommendation(
            result,
            BaseDate.AddHours(1),
            BaseDate.AddHours(3),
            0.06m,
            2m);
    }

    [Fact]
    public void Calculate_IgnoresOtherMarkets()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, -100, "DE"),
            CreatePriceSlot(0, 60, 100, "AT"),
            CreatePriceSlot(60, 120, 50, "AT")
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(2));

        AssertRecommendation(
            result,
            BaseDate.AddHours(1),
            BaseDate.AddHours(2),
            0.05m,
            1m);
    }

    [Fact]
    public void Calculate_WithNoAustrianPrices_ReturnsNull()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 10, "DE")
        };

        var result = _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(1));

        Assert.Null(result);
    }

    [Fact]
    public void Calculate_WithOverlappingPrices_ThrowsException()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 90, 100),
            CreatePriceSlot(60, 120, 50)
        };

        Assert.Throws<InvalidOperationException>(() =>
            _calculator.Calculate(
                prices,
                60,
                1000,
                BaseDate,
                BaseDate.AddHours(2)));
    }

    [Fact]
    public void Calculate_WithInvalidInterval_ThrowsException()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(60, 30, 100)
        };

        Assert.Throws<InvalidOperationException>(() =>
            _calculator.Calculate(
                prices,
                30,
                1000,
                BaseDate,
                BaseDate.AddHours(2)));
    }

    [Fact]
    public void Calculate_WithZeroLengthInterval_ThrowsException()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(60, 60, 100)
        };

        Assert.Throws<InvalidOperationException>(() =>
            _calculator.Calculate(
                prices,
                30,
                1000,
                BaseDate,
                BaseDate.AddHours(2)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-60)]
    public void Calculate_WithInvalidRuntime_ThrowsException(
        int runtimeMinutes)
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100)
        };

        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _calculator.Calculate(
                    prices,
                    runtimeMinutes,
                    1000,
                    BaseDate,
                    BaseDate.AddHours(1)));

        Assert.Equal("runtimeMinutes", exception.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-1000)]
    public void Calculate_WithInvalidPower_ThrowsException(
        int powerWatts)
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100)
        };

        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                _calculator.Calculate(
                    prices,
                    60,
                    powerWatts,
                    BaseDate,
                    BaseDate.AddHours(1)));

        Assert.Equal("powerWatts", exception.ParamName);
    }

    [Theory]
    [InlineData(1000, 60, 1.0, 0.1)]
    [InlineData(1500, 120, 3.0, 0.3)]
    [InlineData(2000, 30, 1.0, 0.1)]
    [InlineData(500, 60, 0.5, 0.05)]
    [InlineData(1500, 90, 2.25, 0.225)]
    [InlineData(1500, 20, 0.5, 0.05)]
    public void Calculate_ComputesEnergyAndCostCorrectly(
        int powerWatts,
        int runtimeMinutes,
        double expectedEnergy,
        double expectedCost)
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 100),
            CreatePriceSlot(60, 120, 100),
            CreatePriceSlot(120, 180, 100)
        };

        var result = _calculator.Calculate(
            prices,
            runtimeMinutes,
            powerWatts,
            BaseDate,
            BaseDate.AddHours(3));

        Assert.NotNull(result);

        Assert.Equal(
            (decimal)expectedEnergy,
            result!.EnergyKWh,
            10);

        Assert.Equal(
            (decimal)expectedCost,
            result.EstimatedCostEur,
            10);
    }

    [Fact]
    public void Calculate_WithOvernightWindow_ReturnsCorrectDate()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(1380, 1440, 40),
            CreatePriceSlot(1440, 1500, 10)
        };

        var result = _calculator.Calculate(
            prices,
            90,
            1000,
            BaseDate.AddHours(23),
            BaseDate.AddHours(25));

        AssertRecommendation(
            result,
            BaseDate.AddHours(23).AddMinutes(30),
            BaseDate.AddHours(25),
            0.03m,
            1.5m);
    }

    [Fact]
    public void Calculate_DuringAutumnDstTransition_UsesUtcDuration()
    {
        var transitionDate = new DateTime(
            2026, 10, 25, 0, 0, 0, DateTimeKind.Utc);

        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 20, origin: transitionDate),
            CreatePriceSlot(60, 120, 30, origin: transitionDate)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            transitionDate,
            transitionDate.AddHours(2));

        AssertRecommendation(
            result,
            transitionDate,
            transitionDate.AddHours(2),
            0.05m,
            2m);
    }

    [Fact]
    public void Calculate_DuringSpringDstTransition_UsesUtcDuration()
    {
        var transitionDate = new DateTime(
            2026, 3, 29, 0, 0, 0, DateTimeKind.Utc);

        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 20, origin: transitionDate),
            CreatePriceSlot(60, 120, 30, origin: transitionDate)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            transitionDate,
            transitionDate.AddHours(2));

        AssertRecommendation(
            result,
            transitionDate,
            transitionDate.AddHours(2),
            0.05m,
            2m);
    }

    [Fact]
    public void Calculate_WithExactWindowLength_ReturnsWindow()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(0, 60, 40),
            CreatePriceSlot(60, 120, 60)
        };

        var result = _calculator.Calculate(
            prices,
            120,
            1000,
            BaseDate,
            BaseDate.AddHours(2));

        AssertRecommendation(
            result,
            BaseDate,
            BaseDate.AddHours(2),
            0.10m,
            2m);
    }

    [Fact]
    public void Calculate_DoesNotModifyOriginalPrices()
    {
        var prices = new List<PriceSlot>
        {
            CreatePriceSlot(60, 120, 20),
            CreatePriceSlot(0, 60, 100)
        };

        var originalOrder = prices.ToArray();

        _calculator.Calculate(
            prices,
            60,
            1000,
            BaseDate,
            BaseDate.AddHours(2));

        Assert.Equal(originalOrder, prices.ToArray());

        Assert.Equal(20m, prices[0].PriceEurPerMWh);
        Assert.Equal(100m, prices[1].PriceEurPerMWh);
    }
}