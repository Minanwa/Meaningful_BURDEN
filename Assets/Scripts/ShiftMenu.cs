using TMPro;
using System;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using static WashHud;

public sealed class ShiftMenu : MonoBehaviour
{
    [Serializable]
    public sealed class ReportRow
    {
        public TMP_Text count;
        public TMP_Text average;
        public TMP_Text amount;

        public void Show(int quantity, decimal subtotal)
        {
            count.text = Compact(quantity);
            amount.text = Dollars(subtotal);
            if (average != null)
                average.text = quantity > 0 ? Dollars(subtotal / quantity) : string.Empty;
        }
    }

    [Serializable]
    public sealed class UpgradeRow
    {
        public UpgradeType type;
        public Button button;
        public Readout title;
        public Readout price;
        public string maxLabel;
    }

    [Header("Shift summary")]
    [SerializeField] private GameObject summary;
    [SerializeField] private GameObject completed;
    [SerializeField] private Readout shiftHeading;
    [SerializeField] private Readout shiftEarnings;
    [SerializeField] private Readout summaryDeadline;
    [SerializeField] private GameObject extendedHeading;
    [SerializeField] private GameObject continueHint;
    [SerializeField] private Readout extensionHint;
    [SerializeField] private ReportRow regular;
    [SerializeField] private ReportRow gold;
    [SerializeField] private ReportRow forks;
    [SerializeField] private ReportRow spoons;
    [SerializeField] private ReportRow orders;
    [SerializeField] private ReportRow total;

    [Header("End of run")]
    [SerializeField] private GameObject victory;
    [SerializeField] private Readout victoryDetails;
    [SerializeField] private GameObject defeat;
    [SerializeField] private Readout defeatDetails;
    [SerializeField] private GameObject replay;

    [Header("Payment")]
    [SerializeField] private GameObject payment;
    [SerializeField] private GameObject paymentHeading;
    [SerializeField] private GameObject paymentDueHeading;
    [SerializeField] private Readout paymentDay;
    [SerializeField] private Readout paymentDeadline;
    [SerializeField] private Readout balance;
    [SerializeField] private Readout stats;
    [SerializeField] private Readout debtTarget;
    [SerializeField] private Readout targetAmount;
    [SerializeField] private Readout finalDebt;
    [SerializeField] private Readout finalAmount;
    [SerializeField] private Readout paid;
    [SerializeField] private Readout outstanding;
    [SerializeField] private DebtButton payDebt;
    [SerializeField] private Readout extensionNote;
    [SerializeField] private Readout nextTarget;
    [SerializeField] private Readout nextTargetAmount;
    [SerializeField] private GameObject finalPeriod;
    [SerializeField] private GameObject nextShift;
    [SerializeField] private GameObject paymentRequiredHint;
    [SerializeField] private GameObject finalPaymentHint;

    [Header("Upgrades")]
    [SerializeField] private UpgradeRow[] upgrades;
    [SerializeField] private GameObject upgradePanel;
    [SerializeField] private GameObject detailsPanel;
    [SerializeField] private TMP_Text levels;
    [SerializeField, Range(0f, 1f)] private float disabledTextGray = 0.4f;
    private readonly Dictionary<TMP_Text, Color> activeColors = new Dictionary<TMP_Text, Color>();

    [Header("Menu background")]
    [SerializeField] private Camera sceneCamera;
    [SerializeField] private Shader blurShader;
    private RawImage backdrop;
    private RenderTexture background;

    private void LateUpdate()
    {
        if (!payment.activeSelf && !summary.activeSelf)
            return;

        int width = Mathf.Max(1, Screen.width / 5);
        int height = Mathf.Max(1, Screen.height / 5);
        if (background != null && background.IsCreated() && background.width == width && background.height == height)
            return;

        if (backdrop == null)
        {
            backdrop = new GameObject("Menu backdrop", typeof(RawImage)).GetComponent<RawImage>();
            RectTransform rect = backdrop.rectTransform;
            rect.SetParent(transform, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            backdrop.raycastTarget = false;
            backdrop.material = new Material(blurShader);
        }
        ReleaseBackground();
        background = new RenderTexture(width, height, 24)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        // Capture the world once, without the screen-space menus.
        RenderPipeline.SubmitRenderRequest(sceneCamera,
            new UniversalRenderPipeline.SingleCameraRequest { destination = background });
        backdrop.texture = background;
        backdrop.enabled = true;
    }

    private void ReleaseBackground()
    {
        if (background == null)
            return;
        if (backdrop != null)
        {
            backdrop.enabled = false;
            backdrop.texture = null;
        }
        Destroy(background);
        background = null;
    }

    private void OnDisable() => ReleaseBackground();

    private void OnDestroy()
    {
        if (backdrop != null)
            Destroy(backdrop.material);
    }

    private void Awake()
    {
        // The menu screens sit beside gameplay in the scene for editing.
        foreach (var screen in new[] { summary, payment })
        {
            RectTransform rect = (RectTransform)screen.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
        }
        Hide();
    }

    public void Hide()
    {
        ReleaseBackground();
        summary.SetActive(false);
        payment.SetActive(false);
    }

    public void ShowSummary(WashRun run, WashRound round)
    {
        payment.SetActive(false);
        summary.SetActive(true);
        regular.Show(round.Count(DishKind.Plate), round.Earnings(DishKind.Plate));
        gold.Show(round.Count(DishKind.GoldenPlate), round.Earnings(DishKind.GoldenPlate));
        forks.Show(round.Count(DishKind.Fork), round.Earnings(DishKind.Fork));
        spoons.Show(round.Count(DishKind.Spoon), round.Earnings(DishKind.Spoon));
        orders.Show(round.BatchesOrdered, -round.OrderCosts);
        total.Show(round.Washed, round.NetEarnings);
        shiftEarnings.Set(Dollars(round.NetEarnings));

        completed.SetActive(!run.Finished);
        victory.SetActive(run.Won);
        defeat.SetActive(run.MissedPayment);
        replay.SetActive(run.Finished);
        if (run.Won)
            victoryDetails.Set(run.CompletedShifts, Dollars(run.Paid), Dollars(run.Balance));
        else if (run.MissedPayment)
            defeatDetails.Set(run.DueDay, Dollars(run.Target), Dollars(run.Outstanding - run.Balance));
        else
        {
            summaryDeadline.Set(run.CompletedShifts, run.ShiftCount, Dollars(run.Outstanding), run.DueDay);
            shiftHeading.label.enabled = !run.Deferred;
            shiftHeading.Set(run.CompletedShifts);
            extendedHeading.SetActive(run.Deferred);
            continueHint.SetActive(!run.Deferred);
            ShowExtension(extensionHint, run);
        }
    }

    private static void ShowExtension(Readout note, WashRun run)
    {
        note.label.enabled = run.Deferred;
        if (run.Deferred)
            note.Set(WashRun.ExtensionDays, WashRun.LateFeeRate * 100, Dollars(run.LateFee), run.DueDay);
    }

    public void ShowPayment(WashRun run, WashUpgrades shop, decimal goldenPrice)
    {
        summary.SetActive(false);
        detailsPanel.SetActive(false);
        upgradePanel.SetActive(true);
        payment.SetActive(true);
        paymentHeading.SetActive(!run.PaymentRequired);
        paymentDueHeading.SetActive(run.PaymentRequired);
        string due = run.PaymentRequired ? "today" : $"in {run.DaysLeft} {(run.DaysLeft == 1 ? "day" : "days")}";
        paymentDay.Set(run.CompletedShifts);
        paymentDeadline.Set(Compact(run.Outstanding), due);
        balance.Set(Compact(run.Balance));
        debtTarget.Set(run.DueDay);
        targetAmount.Set(Dollars(run.Target));
        finalDebt.Set(run.ShiftCount);
        finalAmount.Set(Dollars(run.FinalDebt));
        paid.Set(Dollars(run.Paid));
        outstanding.Set(Dollars(run.Outstanding));
        payDebt.Show(run.PaymentAmount, Compact(run.PaymentAmount));
        SetTextAvailability(payDebt.caption, payDebt.button.interactable);
        SetTextAvailability(payDebt.amount.label, payDebt.button.interactable);
        SetTextAvailability(payDebt.empty, false);
        ShowExtension(extensionNote, run);
        nextTarget.label.enabled = !run.Deferred && run.NextTarget.HasValue;
        nextTargetAmount.label.enabled = nextTarget.label.enabled;
        if (nextTarget.label.enabled)
        {
            nextTarget.Set(run.NextDueDay);
            nextTargetAmount.Set(Dollars(run.NextTarget.Value));
        }
        finalPeriod.SetActive(!run.Deferred && !run.NextTarget.HasValue);
        nextShift.SetActive(!run.PaymentRequired);
        paymentRequiredHint.SetActive(run.PaymentRequired && run.CompletedShifts < run.ShiftCount);
        finalPaymentHint.SetActive(run.PaymentRequired && run.CompletedShifts == run.ShiftCount);
        stats.Set(Dollars(shop.RegularPlatePrice), Dollars(goldenPrice), shop.GoldenChance * 100f,
            shop.EraseStrength, shop.BrushRadius, shop.ShiftDuration);

        var descriptions = new System.Text.StringBuilder();
        foreach (var row in upgrades)
        {
            ShowUpgrade(row, run, shop);
            var type = row.type;
            if (descriptions.Length > 0)
                descriptions.Append(type == UpgradeType.GoldenPlate ? "\n" : "    ");
            descriptions.Append($"{shop.GetLabel(type)} {shop.GetLevel(type)}/{shop.GetMaxLevel(type)}");
            if (type == UpgradeType.Restaurant && !shop.IsMaxed(type))
                descriptions.Append($" (next {Dollars(shop.RestaurantRate(shop.GetLevel(type) + 1))})");
            if (type == UpgradeType.AutoWash)
                descriptions.Append($" ({WashRound.AutoWashSeconds:0.0}s)");
        }
        levels.text = descriptions.ToString();
    }

    private void ShowUpgrade(UpgradeRow row, WashRun run, WashUpgrades shop)
    {
        UpgradeType type = row.type;
        string name = shop.GetLabel(type);
        bool maxed = shop.IsMaxed(type);
        decimal cost = shop.GetCost(type);
        float increment = shop.GetIncrement(type);
        row.title.Set(name, type == UpgradeType.GoldenPlate ? increment * 100f : increment);
        row.price.Set(maxed ? row.maxLabel : Compact(cost) + "$");
        row.button.interactable = run.CanUpgrade && !maxed && run.Balance >= cost;
        SetTextAvailability(row.title.label, row.button.interactable);
        SetTextAvailability(row.price.label, row.button.interactable);
    }

    private void SetTextAvailability(TMP_Text label, bool available)
    {
        if (!activeColors.TryGetValue(label, out Color original))
            activeColors.Add(label, original = label.color);

        Color gray = new Color(0.5f, 0.5f, 0.5f, original.a);
        label.color = available ? original : Color.Lerp(original, gray, disabledTextGray);
    }
}
