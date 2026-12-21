using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Close input before PlateScrubber.Update on the frame the round expires.
[DefaultExecutionOrder(-100)]
public sealed class WashGame : MonoBehaviour
{
    [SerializeField] private PlateScrubber scrubber;
    [SerializeField] private Transform plate;
    [SerializeField] private Camera gameCamera;
    [SerializeField, Min(0.1f)] private float swapDuration = 0.7f;
    [SerializeField, Min(1f)] private float goldenPlateMultiplier = (float)WashRound.DefaultGoldenMultiplier;

    [Header("Interface")]
    [SerializeField] private WashHud hud;
    [SerializeField] private ShiftMenu menu;

    [Header("Audio")]
    [SerializeField] private AudioClip music;
    [SerializeField] private AudioClip coinDrop;
    [SerializeField] private AudioClip caching;
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.3f;
    [SerializeField, Range(0f, 1f)] private float effectsVolume = 0.65f;
    private AudioSource effects;

    [Header("Artwork")]
    [SerializeField] private RestaurantPlateSet[] restaurantPlates;
    [SerializeField] private Sprite goldenPlate;
    [SerializeField] private GoldenPlateParticles goldenParticles = new();
    [SerializeField] private SpriteRenderer forkView;
    [SerializeField] private SpriteRenderer spoonView;

    [Header("Upgrades")]
    [SerializeField] private UpgradeConfig[] upgradeConfigs = WashUpgrades.CreateDefaultConfigs();

    private WashRound round;
    private WashUpgrades upgrades;
    private Vector3 plateHome;
    private Vector3 overlayHome;
    private Vector3 regularHome;
    private Quaternion regularRotation;
    private Vector3 plateScale;
    private Vector3 dishScale;
    private SpriteRenderer plateRenderer;
    private Renderer foamRenderer;
    private Sprite regularPlate;
    private double? rewardStart;
    private const double RewardDuration = 0.45;
    private const float PulseDuration = 0.5f;
    private double swapStart;
    private bool swapping;
    private bool incoming;
    private enum Phase { Shift, Summary, Payment, Final }
    private Phase phase;
    private WashRun run;

    private decimal CurrentRegularPrice => upgrades.RegularPlatePrice;
    private decimal GoldenMultiplier => (decimal)Mathf.Max(1f, goldenPlateMultiplier);
    private decimal CurrentGoldenPrice => CurrentRegularPrice * GoldenMultiplier;

    private void Start()
    {
        var background = gameObject.AddComponent<AudioSource>();
        background.clip = music;
        background.loop = true;
        background.volume = musicVolume;
        background.spatialBlend = 0f;
        if (music != null)
            background.Play();

        effects = gameObject.AddComponent<AudioSource>();
        effects.playOnAwake = false;
        effects.spatialBlend = 0f;

        plateHome = regularHome = plate.position;
        forkView.enabled = spoonView.enabled = false;
        regularRotation = plate.rotation;
        overlayHome = scrubber.transform.position;
        dishScale = plateScale = plate.localScale;
        plateRenderer = plate.GetComponent<SpriteRenderer>();
        foamRenderer = scrubber.GetComponent<Renderer>();
        regularPlate = plateRenderer.sprite;

        upgrades = new WashUpgrades(upgradeConfigs);
        run = new WashRun(upgrades);
        ApplyBrush();
        scrubber.OnPlateCleaned += CompletePlate;
        BeginRound();
    }

    private void ApplyBrush()
    {
        scrubber.SetBrushStats(upgrades.BrushRadius, upgrades.EraseStrength);
        hud.SetSponge(upgrades.GetLevel(UpgradeType.Sponge));
    }

    private void LateUpdate()
    {
        goldenParticles.Tick();
        var pointer = Pointer.current;
        if (pointer == null || !Application.isFocused)
        {
            hud.HideCursor();
            return;
        }

        hud.MoveCursor(pointer.position.ReadValue(), scrubber.enabled);
    }

    private void OnDisable()
    {
        goldenParticles.Stop();
        if (hud != null)
            hud.HideCursor();
    }

    private void OnDestroy()
    {
        if (round != null)
            round.BatchOrdered -= PlayCoinDrop;
        if (scrubber != null)
            scrubber.OnPlateCleaned -= CompletePlate;
    }

    private void PlayCoinDrop()
    {
        if (coinDrop != null)
            effects.PlayOneShot(coinDrop, effectsVolume);
    }

    private void BeginRound()
    {
        if (!run.TryStartShift(GoldenMultiplier))
            return;

        round = run.ActiveRound;
        round.BatchOrdered += PlayCoinDrop;
        phase = Phase.Shift;
        menu.Hide();
        hud.BeginShift();
        HidePlate();
        double now = Time.timeAsDouble;
        if (round.TryAutoOrder(now))
            ShowFirstPlate(now);
        hud.Show(run, (int)Math.Ceiling(upgrades.ShiftDuration));
    }

    private void HidePlate()
    {
        goldenParticles.Stop();
        SetPulse(0);
        swapping = false;
        scrubber.enabled = false;
        plateRenderer.enabled = foamRenderer.enabled = false;
    }

    public void OrderBatch(int restaurant)
    {
        if (phase != Phase.Shift)
            return;

        double now = Time.timeAsDouble;
        bool needsPlate = round.RemainingItems == 0 && !swapping;
        if (!round.TryOrder(restaurant, now))
            return;

        if (needsPlate)
            ShowFirstPlate(now);
        hud.Show(run, (int)Math.Ceiling(round.Remaining(now)));
    }

    private void ShowFirstPlate(double now)
    {
        plateRenderer.enabled = foamRenderer.enabled = true;
        PrepareDish();
        scrubber.enabled = false;
        if (upgrades.AutoWash)
        {
            MovePlate(Vector3.zero);
            return;
        }
        swapping = incoming = true;
        swapStart = now - PulseDuration - swapDuration * 0.5;
        AnimateSwap(PulseDuration + swapDuration * 0.5f);
    }

    private void Update()
    {
        if (phase != Phase.Final && Keyboard.current?.cKey.wasPressedThisFrame == true)
        {
            run.AddMoneyCheat();
            if (phase == Phase.Shift && run.CompletedShifts == 0)
            {
                EndRound();
                return;
            }
            if (phase == Phase.Payment)
                ShowPayment();
        }

        if (phase != Phase.Shift)
        {
            if (Keyboard.current?.enterKey.wasPressedThisFrame == true)
                Continue();
            return;
        }

        double now = Time.timeAsDouble;
        int seconds = (int)Math.Ceiling(round.Remaining(now));
        if (upgrades.AutoWash && round.RemainingItems > 0)
            UpdateAutoWash(now);

        if (seconds == 0)
        {
            EndRound();
            return;
        }

        hud.Show(run, seconds);
        if (swapping)
            AnimateSwap((float)(now - swapStart));

        if (rewardStart.HasValue)
        {
            float progress = (float)((now - rewardStart.Value) / RewardDuration);
            if (progress < 1f)
                hud.AnimateReward(progress, gameCamera.WorldToViewportPoint(plateHome));
            else
            {
                hud.HideReward();
                rewardStart = null;
            }
        }
    }

    private void EndRound()
    {
        round.BatchOrdered -= PlayCoinDrop;
        goldenParticles.Stop();
        run.FinishShift();
        phase = run.Finished ? Phase.Final : Phase.Summary;
        hud.EndShift();
        menu.ShowSummary(run, round);
        swapping = false;
        scrubber.enabled = false;
        MovePlate(Vector3.zero);
        SetPulse(0);
        rewardStart = null;
        hud.HideReward();
    }

    public void PayDebt()
    {
        if (phase != Phase.Payment || !run.TryPayDebt())
            return;

        PlayCoinDrop();
        if (run.Won)
        {
            phase = Phase.Final;
            menu.ShowSummary(run, round);
            return;
        }

        ShowPayment();
    }

    public void Continue()
    {
        if (phase == Phase.Shift)
            return;

        if (phase == Phase.Summary)
        {
            ShowPayment();
            return;
        }
        if (phase == Phase.Final)
        {
            upgrades.ApplyConfigs(upgradeConfigs);
            upgrades.Reset();
            run = new WashRun(upgrades);
            ApplyBrush();
        }
        BeginRound();
    }

    private void ShowPayment()
    {
        phase = Phase.Payment;
        menu.ShowPayment(run, upgrades, CurrentGoldenPrice);
    }

    public void BuyUpgrade(int upgrade)
    {
        if (phase != Phase.Payment || !run.TryBuyUpgrade((UpgradeType)upgrade))
            return;

        PlayCoinDrop();
        ShowPayment();
        ApplyBrush();
    }

    private void CompletePlate()
    {
        if (phase != Phase.Shift || !round.TryCompleteDish(Time.timeAsDouble))
            return;

        scrubber.enabled = false;
        swapping = true;
        incoming = false;
        swapStart = Time.timeAsDouble;
        ShowReward(swapStart);
    }

    private void UpdateAutoWash(double now)
    {
        while (round.TryAutoWash(now))
        {
            ShowReward(now);
            if (round.RemainingItems == 0)
            {
                HidePlate();
                return;
            }
            PrepareDish();
        }

        float progress = Mathf.Clamp01(round.WashProgress(now));
        scrubber.SetAutoProgress(progress);
        SetPulse(Mathf.InverseLerp(0.65f, 1f, progress));
    }

    private void ShowReward(double now)
    {
        rewardStart = now;
        if (caching != null)
            effects.PlayOneShot(caching, effectsVolume);
        hud.SetReward(round.LastPayment);
        hud.AnimateReward(0f, gameCamera.WorldToViewportPoint(plateHome));
    }

    private void PrepareDish()
    {
        goldenParticles.Stop();
        DishKind kind = round.CurrentDish;
        SpriteRenderer utensil = kind switch
        {
            DishKind.Fork => forkView,
            DishKind.Spoon => spoonView,
            _ => null
        };
        plateRenderer.sprite = utensil != null ? utensil.sprite :
            kind == DishKind.GoldenPlate ? goldenPlate :
            RestaurantPlateSet.Pick(restaurantPlates, round.CurrentRestaurant, regularPlate);
        plateHome = utensil != null ? utensil.transform.position : regularHome;
        dishScale = utensil != null ? utensil.transform.lossyScale : plateScale;
        if (kind == DishKind.Plate && plateRenderer.sprite != regularPlate)
        {
            // Fit the original washing area without stretching non-circular dishes.
            Vector2 original = regularPlate.bounds.size;
            Vector2 variant = plateRenderer.sprite.bounds.size;
            float scale = Mathf.Max(original.x, original.y) / Mathf.Max(variant.x, variant.y);
            dishScale = Vector3.Scale(plateScale, new Vector3(scale, scale, 1f));
        }
        plate.SetPositionAndRotation(plateHome, utensil != null ? utensil.transform.rotation : regularRotation);
        plate.localScale = dishScale;
        scrubber.ResetPlate();
        overlayHome = scrubber.transform.position;
        if (kind == DishKind.GoldenPlate && upgrades.AutoWash)
            goldenParticles.Play(plateRenderer, (float)WashRound.AutoWashSeconds);
    }

    private void AnimateSwap(float elapsed)
    {
        if (!incoming)
        {
            float t = Mathf.Clamp01(elapsed / PulseDuration);
            SetPulse(0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t));
            if (elapsed < PulseDuration)
                return;
        }

        elapsed -= PulseDuration;
        float half = swapDuration * 0.5f;
        float radius = scrubber.transform.lossyScale.x * 0.5f + 0.2f;
        float height = gameCamera.orthographicSize;
        if (elapsed < half && !incoming)
        {
            float exit = elapsed / half;
            MovePlate(Vector3.left * ((height * gameCamera.aspect + radius) * exit * exit));
            return;
        }

        // Reuse the same plate and texture once both layers are outside the view.
        if (!incoming)
        {
            if (round.RemainingItems == 0)
            {
                HidePlate();
                return;
            }
            PrepareDish();
            incoming = true;
        }

        float entry = Mathf.Clamp01((swapDuration - elapsed) / half);
        float entryDistance = plateHome.y - gameCamera.transform.position.y + height + radius;
        MovePlate(Vector3.down * (entryDistance * entry * entry));
        if (elapsed < swapDuration)
            return;

        swapping = false;
        round.BeginNextDish();
        if (round.CurrentDish == DishKind.GoldenPlate)
            goldenParticles.Play(plateRenderer);
        scrubber.enabled = true;
    }

    private void SetPulse(float intensity)
    {
        float scale = 1f + 0.1f * intensity;
        plate.localScale = dishScale * scale;
        Bounds bounds = plateRenderer.bounds;
        hud.SetGlow(plateRenderer, intensity, gameCamera.orthographicSize,
            gameCamera.WorldToViewportPoint(bounds.center));
    }

    private void MovePlate(Vector3 shift)
    {
        plate.position = plateHome + shift;
        scrubber.transform.position = overlayHome + shift;
    }
}
