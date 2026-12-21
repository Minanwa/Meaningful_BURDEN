using System;
using System.Collections.Generic;

public enum DishKind
{
    Plate,
    GoldenPlate,
    Fork,
    Spoon
}

public sealed class WashRound
{
    public const double AutoWashSeconds = 0.3;
    public const int BatchSize = 10;
    public const decimal DefaultGoldenMultiplier = 5m;
    private const double CutleryChance = 0.03;
    private const decimal CutleryMultiplier = 2.5m;
    private const decimal PriceVariation = 0.02m;

    private readonly Queue<(DishKind Kind, decimal Payout, int Restaurant)> dishes = new();
    private readonly (int Count, decimal Earnings)[] totals = new (int, decimal)[Enum.GetValues(typeof(DishKind)).Length];
    private readonly Random random = new Random();
    private readonly decimal[] rates;
    private readonly decimal[] batchPrices;
    private readonly decimal goldenMultiplier;
    private readonly float goldenChance;
    private readonly double duration;
    private readonly bool autoOrder;
    private readonly bool autoWash;
    private double washStart;
    private int washedSinceStart;
    private double? deadline;
    private bool awaitingDish;

    public bool Started => deadline.HasValue;
    public int RemainingItems => dishes.Count;
    public DishKind CurrentDish => dishes.Peek().Kind;
    public int CurrentRestaurant => dishes.Peek().Restaurant;
    public int Washed { get; private set; }
    public int Count(DishKind kind) => totals[(int)kind].Count;
    public decimal Earnings(DishKind kind) => totals[(int)kind].Earnings;
    public decimal OrderCosts { get; private set; }
    public int BatchesOrdered { get; private set; }
    public event Action BatchOrdered;
    public decimal NetEarnings { get; private set; }
    public decimal Balance { get; private set; }
    public decimal LastPayment { get; private set; }

    internal void CreditBalance(decimal amount) => Balance += amount;

    public WashRound(WashUpgrades upgrades, decimal goldenMultiplier, decimal openingBalance)
    {
        Balance = openingBalance;
        autoOrder = upgrades.AutoOrder;
        autoWash = upgrades.AutoWash;
        duration = upgrades.ShiftDuration;
        this.goldenMultiplier = Math.Max(1m, goldenMultiplier);
        goldenChance = upgrades.GoldenChance;
        rates = new decimal[upgrades.GetLevel(UpgradeType.Restaurant)];
        for (int i = 0; i < rates.Length; i++)
            rates[i] = upgrades.RestaurantRate(i + 1);

        // Locked restaurants still display the price of the next batch.
        batchPrices = new decimal[upgrades.GetMaxLevel(UpgradeType.Restaurant)];
        for (int i = 0; i < batchPrices.Length; i++)
            batchPrices[i] = upgrades.BatchPrice(i + 1);
    }

    public double Remaining(double now) => deadline.HasValue ? Math.Max(0, deadline.Value - now) : duration;

    public decimal OrderCost(int restaurant) =>
        BatchesOrdered == 0 ? 0m : batchPrices[restaurant - 1];

    public bool IsUnlocked(int restaurant) => restaurant >= 1 && restaurant <= rates.Length;

    public bool CanAfford(int restaurant) =>
        IsUnlocked(restaurant) && Balance >= OrderCost(restaurant);

    public bool TryOrder(int restaurant, double now)
    {
        if (!CanAfford(restaurant) || Remaining(now) <= 0)
            return false;

        // Automatic refills continue the same clock across batch boundaries.
        if (RemainingItems == 0 && (!Started || !autoOrder))
        {
            washStart = now;
            washedSinceStart = 0;
        }
        decimal cost = OrderCost(restaurant);
        OrderCosts += cost;
        NetEarnings -= cost;
        Balance -= cost;
        deadline ??= now + duration;
        AddBatch(restaurant);
        BatchesOrdered++;
        BatchOrdered?.Invoke();
        return true;
    }

    private void AddBatch(int restaurant)
    {
        decimal rate = rates[restaurant - 1];
        decimal cutleryPrice = Math.Round(rate * CutleryMultiplier, 2, MidpointRounding.AwayFromZero);
        for (int i = 0; i < BatchSize; i++)
        {
            if (random.NextDouble() < CutleryChance)
            {
                dishes.Enqueue((random.Next(2) == 0 ? DishKind.Fork : DishKind.Spoon, cutleryPrice, restaurant));
                continue;
            }

            bool golden = random.NextDouble() < goldenChance;
            decimal price = golden ? rate * goldenMultiplier : rate;
            int spreadCents = (int)(price * PriceVariation * 100m);
            decimal payout = price + random.Next(-spreadCents, spreadCents + 1) / 100m;
            DishKind kind = golden ? DishKind.GoldenPlate : DishKind.Plate;
            dishes.Enqueue((kind, Math.Round(payout, 2, MidpointRounding.AwayFromZero), restaurant));
        }
    }

    public bool TryAutoOrder(double now)
    {
        if (!autoOrder || RemainingItems != 0 || (autoWash && Remaining(now) < AutoWashSeconds))
            return false;

        for (int level = rates.Length; level > 0; level--)
            if (TryOrder(level, now))
                return true;
        return false;
    }

    public float WashProgress(double now) =>
        (float)((now - washStart) / AutoWashSeconds - washedSinceStart);

    public bool TryAutoWash(double now)
    {
        // Use scheduled completion times so slower frames don't reduce throughput.
        double due = washStart + (washedSinceStart + 1) * AutoWashSeconds;
        if (!autoWash || !Started || due > now || due > deadline.Value || RemainingItems == 0)
            return false;

        washedSinceStart++;
        CreditDish(due);
        return true;
    }

    public bool TryCompleteDish(double now)
    {
        if (autoWash || awaitingDish || RemainingItems == 0 || Remaining(now) <= 0)
            return false;

        CreditDish(now);
        awaitingDish = true;
        return true;
    }

    private void CreditDish(double now)
    {
        var dish = dishes.Dequeue();
        LastPayment = dish.Payout;
        totals[(int)dish.Kind].Count++;
        totals[(int)dish.Kind].Earnings += dish.Payout;
        Washed++;
        NetEarnings += dish.Payout;
        Balance += dish.Payout;
        TryAutoOrder(now);
    }

    public void BeginNextDish() => awaitingDish = false;
}
