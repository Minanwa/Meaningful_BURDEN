using System;

public sealed class WashRun
{
    public const int ShiftsPerPeriod = 4;
    public const int ExtensionDays = 2;
    public const decimal LateFeeRate = 0.20m;
    // Cumulative payments due every four shifts.
    private static readonly decimal[] Targets =
        { 10m, 35m, 75m, 150m, 400m, 800m, 2000m, 5000m, 15000m, 45000m, 100000m, 200000m };

    private readonly WashUpgrades upgrades;
    private int period;
    private int deferredPeriod = -1;
    private decimal balance;

    public WashRun(WashUpgrades upgrades)
    {
        this.upgrades = upgrades;
    }

    public WashRound ActiveRound { get; private set; }
    public int CompletedShifts { get; private set; }
    public bool Deferred => period == deferredPeriod;
    public decimal LateFee { get; private set; }
    public int DueDay => (period + 1) * ShiftsPerPeriod + (Deferred ? ExtensionDays : 0);
    public int DaysLeft => DueDay - CompletedShifts;
    public int ShiftCount => Targets.Length * ShiftsPerPeriod + (deferredPeriod == Targets.Length - 1 ? ExtensionDays : 0);
    public decimal FinalDebt => Targets[Targets.Length - 1] + LateFee;
    public decimal Target => Targets[period] + LateFee;
    public decimal? NextTarget => period + 1 < Targets.Length ? Targets[period + 1] + LateFee : (decimal?)null;
    public int NextDueDay => (period + 2) * ShiftsPerPeriod;
    public decimal Paid { get; private set; }
    public decimal Outstanding => Target - Paid;
    public decimal Balance => ActiveRound?.Balance ?? balance;
    public bool PaymentRequired => DaysLeft == 0 && Outstanding > 0m;
    public bool MissedPayment => PaymentRequired && Balance < Outstanding;
    public bool Won => Paid == FinalDebt;
    public bool Finished => MissedPayment || Won;
    public bool CanUpgrade => ActiveRound == null && !Finished && !PaymentRequired;
    public decimal PaymentAmount => ActiveRound != null || Finished ? 0m : Math.Min(balance, Outstanding);

    public void AddMoneyCheat()
    {
        const decimal amount = 1_000_000m;
        if (ActiveRound != null)
            ActiveRound.CreditBalance(amount);
        else
            balance += amount;
    }

    public bool TryStartShift(decimal goldenMultiplier)
    {
        if (ActiveRound != null || Finished || PaymentRequired)
            return false;

        ActiveRound = new WashRound(upgrades, goldenMultiplier, balance);
        return true;
    }

    public void FinishShift()
    {
        if (ActiveRound == null)
            return;

        balance = ActiveRound.Balance;
        ActiveRound = null;
        CompletedShifts++;

        // The fee is added once to the unpaid part. Later installments keep their dates and amounts.
        if (MissedPayment && deferredPeriod < 0)
        {
            deferredPeriod = period;
            LateFee = Math.Round(Outstanding * LateFeeRate, 2, MidpointRounding.AwayFromZero);
        }
    }

    public bool TryPayDebt()
    {
        decimal amount = PaymentAmount;
        if (amount <= 0m)
            return false;

        balance -= amount;
        Paid += amount;
        if (Outstanding == 0m && period + 1 < Targets.Length)
            period++;
        return true;
    }

    public bool TryBuyUpgrade(UpgradeType type)
    {
        return CanUpgrade && upgrades.TryBuy(type, ref balance);
    }
}
