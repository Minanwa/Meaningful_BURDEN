using System.Collections.Generic;
using TMPro;
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public sealed class WashHud : MonoBehaviour
{
    [Serializable]
    public sealed class Readout
    {
        public TMP_Text label;
        [Tooltip("Default format. A template with {0} in the TMP Text Input takes priority.")]
        [TextArea] public string format;
        private string template;

        public void CaptureTemplate()
        {
            template = label.text?.Contains("{0") == true ? label.text : format;
        }

        public void Set(params object[] values)
        {
            if (template == null)
                CaptureTemplate();
            try
            {
                label.text = string.Format(CultureInfo.InvariantCulture, template, values);
            }
            catch (FormatException)
            {
                Debug.LogWarning($"Invalid text format on {label.name}: {template}", label);
                template = "{0}";
                label.text = values[0].ToString();
            }
        }
    }

    [Serializable]
    public sealed class DebtButton
    {
        public Button button;
        public Readout amount;
        public TMP_Text caption;
        public TMP_Text empty;

        public void Show(decimal payment, string displayAmount)
        {
            button.interactable = payment > 0m;
            amount.label.enabled = button.interactable;
            caption.enabled = button.interactable;
            empty.enabled = !button.interactable;
            if (button.interactable)
                amount.Set(displayAmount);
        }
    }

    [Serializable]
    public sealed class RestaurantRow
    {
        public int level;
        public Button button;
        public Image icon;
        public TMP_Text caption;
        public TMP_Text lockedLabel;
        public Readout price;

        private ColorBlock originalColors;

        public void Initialize()
        {
            originalColors = button.colors;
            price.CaptureTemplate();
        }

        public void Show(WashRound round)
        {
            bool unlocked = round.IsUnlocked(level);
            bool affordable = round.CanAfford(level);
            ColorBlock colors = originalColors;
            if (unlocked)
                colors.disabledColor = Color.Lerp(colors.normalColor, Color.black, 0.4f);
            button.colors = colors;
            button.interactable = affordable;
            lockedLabel.enabled = !unlocked;
            icon.enabled = caption.enabled = price.label.enabled = unlocked;
            if (!unlocked)
                return;

            decimal cost = round.OrderCost(level);
            price.Set(cost == 0m ? "Free" : Dollars(cost), level);
            Color tint = unlocked && !affordable ? new Color(0.6f, 0.6f, 0.6f, 1f) : Color.white;
            icon.canvasRenderer.SetColor(tint);
            caption.canvasRenderer.SetColor(tint);
            price.label.canvasRenderer.SetColor(tint);
        }
    }

    [Header("Shift")]
    [SerializeField] private GameObject gameplay;
    [SerializeField] private Readout count;
    [SerializeField] private Readout clock;
    [SerializeField] private Readout deadline;
    [SerializeField] private string day;
    [SerializeField] private string days;
    [SerializeField] private Readout pay;

    [Header("Restaurants")]
    [SerializeField] private RectTransform orderPanel;
    [SerializeField] private RestaurantRow[] restaurants;

    [Header("Dish feedback")]
    [SerializeField] private Readout reward;
    [SerializeField] private RawImage glow;
    [SerializeField] private float glowScale;

    [Header("Cursor")]
    [SerializeField] private Image cursor;
    [SerializeField] private Sprite greenSponge;
    [SerializeField] private Sprite scrubDaddy;
    [SerializeField] private Sprite bioBrush;
    [SerializeField] private Sprite goldenLoofah;
    [SerializeField] private Vector2 washingSize;

    private RectTransform ScreenRect => (RectTransform)transform;
    private Vector2 cursorSize;
    private bool cursorWasVisible;
    private Vector2 rewardOffset;
    private Vector3 rewardScale;
    private readonly Dictionary<Sprite, Texture2D> outlines = new Dictionary<Sprite, Texture2D>();
    private Vector2 glowOffset;
    private int lastSeconds = -1;
    private int lastWashed = -1;
    private decimal lastBalance;
    private int lastRemaining;
    private int lastBatches;

    private void Awake()
    {
        foreach (var row in restaurants)
            row.Initialize();

        rewardOffset = reward.label.rectTransform.anchoredPosition;
        rewardScale = reward.label.rectTransform.localScale;
        glowOffset = glow.rectTransform.anchoredPosition;
        cursorSize = cursor.rectTransform.sizeDelta;
        cursor.enabled = false;
        glow.enabled = false;
        HideReward();
    }

    public void BeginShift()
    {
        lastWashed = -1;
        gameplay.SetActive(true);
    }

    public void EndShift() => gameplay.SetActive(false);

    public void Show(WashRun run, int seconds)
    {
        WashRound round = run.ActiveRound;
        if (lastSeconds != seconds)
        {
            lastSeconds = seconds;
            clock.Set(seconds / 60, seconds % 60);
        }
        if (lastBatches == round.BatchesOrdered && lastWashed == round.Washed &&
            lastRemaining == round.RemainingItems && lastBalance == round.Balance)
            return;

        lastBatches = round.BatchesOrdered;
        lastWashed = round.Washed;
        lastRemaining = round.RemainingItems;
        lastBalance = round.Balance;
        count.Set(Compact(lastRemaining), Compact(lastWashed));
        pay.Set(Compact(round.Balance));
        deadline.Set(run.CompletedShifts + 1, run.DaysLeft, run.DaysLeft == 1 ? day : days);

        foreach (var row in restaurants)
            row.Show(round);
    }

    public void SetSponge(int level) =>
        cursor.sprite = level <= 3 ? greenSponge : level <= 6 ? scrubDaddy : level <= 8 ? bioBrush : goldenLoofah;

    public void MoveCursor(Vector2 position, bool washing)
    {
        if (cursor.sprite == null || !RectTransformUtility.RectangleContainsScreenPoint(ScreenRect, position))
        {
            HideCursor();
            return;
        }
        if (!cursor.enabled)
        {
            cursorWasVisible = Cursor.visible;
            Cursor.visible = false;
            cursor.enabled = true;
        }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(ScreenRect, position, null, out Vector2 local);
        cursor.rectTransform.anchoredPosition = local;
        bool overDishArea = washing && !RectTransformUtility.RectangleContainsScreenPoint(orderPanel, position);
        cursor.rectTransform.sizeDelta = overDishArea ? washingSize : cursorSize;
    }

    private void OnDisable() => HideCursor();

    public void HideCursor()
    {
        if (cursor != null && cursor.enabled)
        {
            cursor.enabled = false;
            Cursor.visible = cursorWasVisible;
        }
    }

    internal static string Compact(decimal value, string smallFormat = "0.##")
    {
        if (Math.Abs(value) < 1000m)
            return value.ToString(smallFormat, CultureInfo.InvariantCulture);

        const string suffixes = "KMB";
        int unit = 0;
        value /= 1000m;
        while (unit < suffixes.Length - 1 && Math.Abs(Math.Round(value, 2)) >= 1000m)
        {
            value /= 1000m;
            unit++;
        }
        return Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture) + suffixes[unit];
    }

    internal static string Dollars(decimal amount) =>
        (amount < 0 ? "-$" : "$") + Compact(Math.Abs(amount), "0.00");

    private Vector2 CanvasOffset(Vector2 viewportPoint) =>
        Vector2.Scale(viewportPoint - Vector2.one * 0.5f, ScreenRect.rect.size);

    public void SetReward(decimal amount) => reward.Set(Dollars(amount));

    public void AnimateReward(float progress, Vector2 plateCenter)
    {
        float t = Mathf.Clamp01(progress);
        TMP_Text label = reward.label;
        label.enabled = true;
        label.rectTransform.anchoredPosition = rewardOffset + CanvasOffset(plateCenter)
            + Vector2.up * (ScreenRect.rect.height * t * (0.68f - 0.93f * t));
        label.rectTransform.localScale = rewardScale * (1f + 0.22f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 3f)));
        label.canvasRenderer.SetAlpha(1f - Mathf.SmoothStep(0, 1, (t - 0.55f) / 0.45f));
    }

    public void HideReward() => reward.label.enabled = false;

    public void SetGlow(SpriteRenderer dish, float intensity, float cameraSize, Vector2 center)
    {
        Sprite sprite = dish.sprite;
        glow.enabled = intensity > 0 && sprite != null && sprite.texture.isReadable;
        if (!glow.enabled)
            return;

        float padding = Mathf.Max(1.25f, glowScale);
        if (!outlines.TryGetValue(sprite, out Texture2D outline))
        {
            outline = CreateOutline(sprite, padding);
            outlines.Add(sprite, outline);
        }
        glow.texture = outline;
        glow.rectTransform.anchoredPosition = glowOffset + CanvasOffset(center);
        float side = Mathf.Max(sprite.rect.width, sprite.rect.height) / sprite.pixelsPerUnit;
        Vector2 scale = dish.transform.lossyScale;
        glow.rectTransform.sizeDelta = scale * (ScreenRect.rect.height * side * padding / (2f * cameraSize));
        glow.rectTransform.localRotation = dish.transform.rotation;
        glow.canvasRenderer.SetAlpha(intensity);
    }

    private static Texture2D CreateOutline(Sprite sprite, float padding)
    {
        const int size = 256;
        Rect rect = sprite.rect;
        Texture2D source = sprite.texture;
        float step = Mathf.Max(rect.width, rect.height) * padding / size;
        var mask = new float[size * size];
        for (int i = 0; i < mask.Length; i++)
        {
            Vector2 point = rect.center + new Vector2(i % size + 0.5f - size / 2, i / size + 0.5f - size / 2) * step;
            if (rect.Contains(point))
                mask[i] = source.GetPixelBilinear(point.x / source.width, point.y / source.height).a;
        }

        // Blur in two passes, then remove the interior so the dish stays visible.
        var horizontal = new float[mask.Length];
        var pixels = new Color32[mask.Length];
        const int radius = 12;
        var weights = new float[radius + 1];
        float total = 0;
        for (int k = 0; k <= radius; k++)
        {
            weights[k] = Mathf.Exp(-k * k / 72f);
            total += weights[k] * (k == 0 ? 1 : 2);
        }

        float Blur(float[] values, int index, int stride)
        {
            float sum = values[index];
            for (int k = 1; k <= radius; k++)
                sum += weights[k] * (values[index - k * stride] + values[index + k * stride]);
            return sum / total;
        }

        for (int y = 0; y < size; y++)
            for (int x = radius; x < size - radius; x++)
                horizontal[y * size + x] = Blur(mask, y * size + x, 1);

        for (int i = radius * size; i < mask.Length - radius * size; i++)
        {
            float alpha = Mathf.Clamp01(Blur(horizontal, i, size) * 3f) * (1f - mask[i]);
            pixels[i] = new Color32(255, 255, 255, (byte)(alpha * 255));
        }

        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDestroy()
    {
        foreach (Texture2D texture in outlines.Values)
            Destroy(texture);
    }
}
