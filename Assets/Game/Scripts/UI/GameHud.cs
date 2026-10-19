using JuegoTI.Combat;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Portal;
using JuegoTI.Waves;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.UI;

namespace JuegoTI.UI
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class GameHud : MonoBehaviour
    {
        // ---- Tactical palette -------------------------------------------------------
        private static readonly Color PanelColor = new Color(.024f, .031f, .043f, .88f);
        private static readonly Color TrackColor = new Color(.07f, .082f, .105f, .95f);
        private static readonly Color AccentColor = new Color(1f, .55f, .22f, .95f);
        private static readonly Color MutedColor = new Color(.62f, .71f, .78f);
        private static readonly Color HealthyColor = new Color(.36f, .85f, .44f);
        private static readonly Color CautionColor = new Color(.95f, .72f, .22f);
        private static readonly Color CriticalColor = new Color(.94f, .28f, .26f);

        // ---- Tuning -----------------------------------------------------------------
        private const float HealthBarWidth = 292f;
        private const float CountdownWindow = 10f;
        private const float CountdownFadeSeconds = .22f;
        private const float CountdownPulseSeconds = .24f;
        private const float CountdownPulseScale = .16f;
        private const float FillDamageSeconds = .16f;
        private const float FillHealSeconds = .12f;
        private const float GhostSeconds = .42f;
        private const float GhostHoldSeconds = .22f;
        private const float DamageFlashSeconds = .34f;
        private const float CriticalFraction = .3f;

        // ---- Boss bar ---------------------------------------------------------------
        private static readonly Color BossAccentColor = new Color(.86f, .20f, .30f, .96f);
        private static readonly Color BossLowColor = new Color(1f, .38f, .18f, 1f);
        private const float BossBarWidth = 560f;
        private const float BossBarHeight = 16f;
        private const float BossPanelWidth = 640f;
        private const float BossFillSeconds = .22f;
        private const float BossGhostSeconds = .5f;
        private const float BossGhostHoldSeconds = .25f;
        private const float BossFadeSeconds = .3f;
        private const float BossDismissDelay = .45f;

        // ---- Ammunition panel geometry -----------------------------------------------
        private const float AmmoPanelWidth = 240f;
        private const float AmmoTrackWidth = 202f;
        private const float AmmoLowFraction = .25f;
        private const float AmmoFillSeconds = .10f;
        private const float RefillFeedbackSeconds = 1.2f;

        [SerializeField] private PlayerHealth health;
        [SerializeField] private DayNightCycle clock;
        [SerializeField] private WaveManager waveManager;
        [SerializeField] private LevelPortal portal;
        [Tooltip("Ammunition source of truth. Resolved from this GameObject when left empty.")]
        [SerializeField] private HitscanWeapon weapon;
        [Tooltip("True only in the final MVP scene; shows the restrained end-of-demo banner once every wave is cleared.")]
        [SerializeField] private bool finalLevel;
        [SerializeField] private Font font;

        private Text healthText, clockText, stateText, waveTitleText, waveDetailText, portalText, completionTitleText, completionDetailText;
        private GameObject deathOverlay, crosshair, wavePanel, portalPanel, completionBanner;
        private float nextRefresh;

        // ---- Ammunition runtime state -------------------------------------------------
        private GameObject ammoPanel;
        private Text ammoText, ammoStateText;
        private RectTransform ammoFill;
        private Image ammoFillImage, ammoAccentImage;
        private Image[] ammoRounds;
        private Color ammoTierColor = AccentColor;
        private bool ammoTierIsWarning;
        private float ammoFillFraction = 1f, ammoPulse, refillFlash;
        private int refillAmount, lastReserve = -1;

        // ---- Health bar runtime state ------------------------------------------------
        private RectTransform barFill, barGhost;
        private Image barFillImage, barOverlayImage, accentImage, iconCrossA, iconCrossB;
        private float healthMax = 100f, healthTargetFraction = 1f, healthFillFraction = 1f, barGhostFraction = 1f;
        private float ghostHold, damageFlash, criticalPhase;

        // ---- Wave countdown runtime state -------------------------------------------
        private GameObject countdownRoot;
        private CanvasGroup countdownGroup;
        private Text countdownNumberText;
        private float countdownAlpha, countdownPulse;
        private int countdownSeconds = -1;

        // ---- Boss bar runtime state -------------------------------------------------
        private GameObject bossPanel;
        private CanvasGroup bossGroup;
        private Text bossNameText, bossPercentText;
        private RectTransform bossFill, bossGhost;
        private Image bossFillImage, bossAccentImage, bossFlashImage;
        private EnemyBoss boundBoss;
        private EnemyHealth boundBossHealth;
        private float bossMax = 1f, bossTargetFraction, bossFillFraction, bossGhostFraction;
        private float bossGhostHold, bossFlash, bossAlpha, bossDismissAt;
        private int bossPercentShown = -1;

        public string DisplayedHealth => healthText != null ? healthText.text : "";
        public string DisplayedClock => clockText != null ? clockText.text : "";
        public string DisplayedDayState => stateText != null ? stateText.text : "";
        public string DisplayedWaveTitle => waveTitleText != null ? waveTitleText.text : "";
        public string DisplayedWaveDetail => waveDetailText != null ? waveDetailText.text : "";
        public string DisplayedWaveStatus => wavePanel != null && wavePanel.activeSelf
            ? (string.IsNullOrEmpty(DisplayedWaveDetail) ? DisplayedWaveTitle : $"{DisplayedWaveTitle}\n{DisplayedWaveDetail}")
            : "";
        public bool DeathVisible => deathOverlay != null && deathOverlay.activeSelf;
        public string DisplayedPortalState => portalPanel != null && portalPanel.activeSelf && portalText != null ? portalText.text : "";
        public bool PortalPanelVisible => portalPanel != null && portalPanel.activeSelf;
        public LevelPortal Portal => portal;
        public bool FinalLevel => finalLevel;
        public bool CompletionVisible => completionBanner != null && completionBanner.activeSelf;
        public string DisplayedCompletionTitle => completionTitleText != null ? completionTitleText.text : "";
        public string DisplayedCompletionDetail => completionDetailText != null ? completionDetailText.text : "";

        // ---- New presentation evidence surface --------------------------------------
        public bool CountdownVisible => countdownRoot != null && countdownRoot.activeSelf && countdownAlpha > .02f;
        public string DisplayedCountdown => countdownNumberText != null ? countdownNumberText.text : "";
        public int CountdownSeconds => countdownSeconds;
        public float CountdownAlpha => countdownAlpha;
        public float HealthTargetFraction => healthTargetFraction;
        public float HealthBarFraction => barFill != null ? Mathf.Clamp01(barFill.sizeDelta.x / HealthBarWidth) : 0f;
        public Color HealthBarColor => barFillImage != null ? barFillImage.color : Color.clear;
        public float HealthOverlayAlpha => barOverlayImage != null ? barOverlayImage.color.a : 0f;
        public bool CrosshairVisible => crosshair != null && crosshair.activeSelf;

        // ---- Boss presentation surface -----------------------------------------------
        public bool BossBarVisible => bossPanel != null && bossPanel.activeSelf && bossAlpha > .02f;
        public string DisplayedBossName => bossNameText != null ? bossNameText.text : "";
        public string DisplayedBossPercent => bossPercentText != null ? bossPercentText.text : "";
        public float BossBarFraction => bossFill != null ? Mathf.Clamp01(bossFill.sizeDelta.x / BossBarWidth) : 0f;
        public float BossTargetFraction => bossTargetFraction;
        public Color BossBarColor => bossFillImage != null ? bossFillImage.color : Color.clear;
        public EnemyBoss TrackedBoss => boundBoss;
        public EnemyHealth TrackedBossHealth => boundBossHealth;

        // ---- Ammunition presentation --------------------------------------------------
        public string DisplayedAmmo => ammoText != null ? ammoText.text : "";
        public string DisplayedAmmoState => ammoStateText != null ? ammoStateText.text : "";
        public bool AmmoPanelVisible => ammoPanel != null && ammoPanel.activeSelf;
        public float AmmoFillFraction => ammoFill != null ? Mathf.Clamp01(ammoFill.sizeDelta.x / AmmoTrackWidth) : 0f;
        public Color AmmoFillColor => ammoFillImage != null ? ammoFillImage.color : Color.clear;
        public bool AmmoLowWarningActive => ammoPulse > 0f;
        public HitscanWeapon Weapon => weapon;
        public RectTransform AmmoPanelRect => ammoPanel != null ? ammoPanel.GetComponent<RectTransform>() : null;

        private void Awake()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            if (weapon == null) weapon = GetComponent<HitscanWeapon>();
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasObject = new GameObject("GameHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false); canvasObject.layer = 5;
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280,720); scaler.matchWidthOrHeight = .5f;
            RectTransform root = canvasObject.GetComponent<RectTransform>();

            BuildHealthPanel(root);
            BuildAmmoPanel(root);
            BuildWavePanel(root);
            BuildPortalPanel(root);
            BuildClockPanel(root);
            BuildTimeHint(root);
            BuildCompletionBanner(root);
            BuildCrosshair(root);
            BuildWaveCountdown(root);
            BuildBossBar(root);
            BuildDeathOverlay(root);

            float current = health != null ? health.CurrentHealth : healthMax;
            float maximum = health != null ? health.MaxHealth : healthMax;
            healthMax = Mathf.Max(1f, maximum);
            RefreshHealth(current, maximum);
            // Boot with a full bar instead of animating up from zero on the first frame.
            healthFillFraction = healthTargetFraction;
            barGhostFraction = healthTargetFraction;
            ApplyBarWidths();

            // Boot the ammunition readout from the weapon itself, never from a placeholder value.
            RefreshAmmo(weapon != null ? weapon.Magazine : 0, weapon != null ? weapon.Reserve : 0);
            ammoFillFraction = weapon != null ? weapon.MagazineFraction : 0f;
            if (ammoFill != null) ammoFill.sizeDelta = new Vector2(AmmoTrackWidth * ammoFillFraction, ammoFill.sizeDelta.y);
        }

        private void BuildHealthPanel(RectTransform root)
        {
            RectTransform panel = Panel("HealthPanel", root, Vector2.zero, Vector2.zero, new Vector2(30,30), new Vector2(330,108), PanelColor);
            Panel("TopRule", panel, Vector2.zero, Vector2.zero, new Vector2(3,106), new Vector2(327,1), new Color(1f,1f,1f,.07f));
            accentImage = Panel("AccentBar", panel, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(3,108), AccentColor).GetComponent<Image>();

            // Medical cross icon aligned with the numeric readout; every label is anchored to the panel's
            // top-left with a negative Y so it renders inside the panel background.
            RectTransform iconFrame = Panel("IconFrame", panel, Vector2.zero, Vector2.zero, new Vector2(18,46), new Vector2(26,26), new Color(.10f,.12f,.15f,.95f));
            iconCrossA = Panel("IconCrossH", iconFrame, Vector2.zero, Vector2.zero, new Vector2(6,11), new Vector2(14,4), HealthyColor).GetComponent<Image>();
            iconCrossB = Panel("IconCrossV", iconFrame, Vector2.zero, Vector2.zero, new Vector2(11,6), new Vector2(4,14), HealthyColor).GetComponent<Image>();

            Text title = Label("HealthTitle", panel, "SALUD", 13, new Vector2(54,-12), new Vector2(200,18), MutedColor);
            title.fontStyle = FontStyle.Bold;
            healthText = Label("HealthValue", panel, "100 / 100", 27, new Vector2(54,-32), new Vector2(220,34), Color.white);
            healthText.fontStyle = FontStyle.Bold;

            RectTransform track = Panel("HealthTrack", panel, Vector2.zero, Vector2.zero, new Vector2(18,20), new Vector2(HealthBarWidth,10), TrackColor);
            // Ghost (damage trail) is built first so the live fill always draws over it.
            barGhost = Panel("HealthGhost", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(HealthBarWidth,10), new Color(.55f,.16f,.14f,.75f));
            barFill = Panel("HealthFill", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(HealthBarWidth,10), HealthyColor);
            barFillImage = barFill.GetComponent<Image>();
            barOverlayImage = Panel("HealthOverlay", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(HealthBarWidth,10), new Color(1f,.32f,.28f,0f)).GetComponent<Image>();
            for (int i = 1; i <= 3; i++)
                Panel("Tick" + i, track, Vector2.zero, Vector2.zero, new Vector2(HealthBarWidth * i / 4f,0), new Vector2(1,10), new Color(0f,0f,0f,.5f));
        }

        private void BuildWavePanel(RectTransform root)
        {
            RectTransform waveRect = Panel("WavePanel", root, new Vector2(0,1), new Vector2(0,1), new Vector2(24,-24), new Vector2(230,76), PanelColor);
            wavePanel = waveRect.gameObject;
            Panel("WaveRule", waveRect, Vector2.zero, Vector2.zero, new Vector2(0,74), new Vector2(230,1), new Color(1f,1f,1f,.07f));
            waveTitleText = Label("WaveTitle", waveRect, "WAVE 1/3", 18, new Vector2(16,-10), new Vector2(200,26), MutedColor);
            waveDetailText = Label("WaveDetail", waveRect, "ENEMIES: 0", 22, new Vector2(16,-38), new Vector2(200,30), Color.white);
        }

        private void BuildPortalPanel(RectTransform root)
        {
            RectTransform portalRect = Panel("PortalPanel", root, new Vector2(0,1), new Vector2(0,1), new Vector2(24,-108), new Vector2(230,54), PanelColor);
            portalPanel = portalRect.gameObject;
            Panel("PortalRule", portalRect, Vector2.zero, Vector2.zero, new Vector2(0,52), new Vector2(230,1), new Color(1f,1f,1f,.07f));
            portalText = Label("PortalState", portalRect, "PORTAL LOCKED", 18, new Vector2(16,-13), new Vector2(200,30), new Color(.95f,.62f,.5f));
        }

        private void BuildClockPanel(RectTransform root)
        {
            RectTransform right = Panel("ClockPanel", root, new Vector2(1,1), new Vector2(1,1), new Vector2(-24,-24), new Vector2(220,82), PanelColor);
            Panel("ClockRule", right, Vector2.zero, Vector2.zero, new Vector2(0,80), new Vector2(220,1), new Color(1f,1f,1f,.07f));
            clockText = Label("GlobalTime", right, "09:00", 30, new Vector2(16,-7), new Vector2(190,42), Color.white);
            stateText = Label("DayState", right, "Day", 16, new Vector2(16,-50), new Vector2(190,24), MutedColor);
        }

        private void BuildTimeHint(RectTransform root)
        {
            RectTransform hint = Panel("TimeHint", root, new Vector2(.5f,0), new Vector2(.5f,0), new Vector2(0,22), new Vector2(370,38), PanelColor);
            Text instructions = Label("Instruction", hint, "Mantén T para acelerar el tiempo", 18, new Vector2(10,-4), new Vector2(350,30), Color.white);
            instructions.alignment = TextAnchor.MiddleCenter;
        }

        private void BuildCompletionBanner(RectTransform root)
        {
            RectTransform banner = Panel("CompletionBanner", root, new Vector2(.5f,1), new Vector2(.5f,1), new Vector2(0,-24), new Vector2(420,84), new Color(.03f,.05f,.045f,.92f));
            completionBanner = banner.gameObject;
            Panel("CompletionRule", banner, Vector2.zero, Vector2.zero, new Vector2(0,82), new Vector2(420,1), new Color(.6f,1f,.7f,.35f));
            completionTitleText = Label("CompletionTitle", banner, "DEMO COMPLETE", 28, new Vector2(20,-8), new Vector2(380,38), new Color(.6f,1f,.7f));
            completionTitleText.alignment = TextAnchor.MiddleCenter;
            completionDetailText = Label("CompletionDetail", banner, "MVP COMPLETADO", 18, new Vector2(20,-46), new Vector2(380,28), MutedColor);
            completionDetailText.alignment = TextAnchor.MiddleCenter;
            completionBanner.SetActive(false);
        }

        // Bottom-right ammunition readout. It mirrors the health panel's frame, typography and accent rule so
        // the two corners read as one HUD, and every value is read straight off HitscanWeapon.
        private void BuildAmmoPanel(RectTransform root)
        {
            RectTransform panel = Panel("AmmoPanel", root, new Vector2(1,0), new Vector2(1,0), new Vector2(-30,30), new Vector2(AmmoPanelWidth,108), PanelColor);
            ammoPanel = panel.gameObject;
            Panel("AmmoRule", panel, Vector2.zero, Vector2.zero, new Vector2(0,106), new Vector2(AmmoPanelWidth,1), new Color(1f,1f,1f,.07f));
            ammoAccentImage = Panel("AmmoAccent", panel, Vector2.zero, Vector2.zero, new Vector2(AmmoPanelWidth - 3,0), new Vector2(3,108), AccentColor).GetComponent<Image>();

            // Three stacked rounds read as ammunition at a glance and match the medical cross's icon slot.
            RectTransform iconFrame = Panel("AmmoIconFrame", panel, Vector2.zero, Vector2.zero, new Vector2(18,46), new Vector2(26,26), new Color(.10f,.12f,.15f,.95f));
            ammoRounds = new Image[3];
            for (int i = 0; i < ammoRounds.Length; i++)
                ammoRounds[i] = Panel("Round" + i, iconFrame, Vector2.zero, Vector2.zero, new Vector2(6 + i * 5, 6), new Vector2(3,14), AccentColor).GetComponent<Image>();

            Text title = Label("AmmoTitle", panel, "MUNICIÓN", 13, new Vector2(54,-12), new Vector2(110,18), MutedColor);
            title.fontStyle = FontStyle.Bold;
            ammoStateText = Label("AmmoState", panel, string.Empty, 13, new Vector2(120,-12), new Vector2(100,18), CautionColor);
            ammoStateText.alignment = TextAnchor.MiddleRight;
            ammoStateText.horizontalOverflow = HorizontalWrapMode.Overflow;
            ammoText = Label("AmmoValue", panel, "30 / 90", 27, new Vector2(54,-32), new Vector2(170,34), Color.white);
            ammoText.fontStyle = FontStyle.Bold;

            RectTransform track = Panel("AmmoTrack", panel, Vector2.zero, Vector2.zero, new Vector2(18,20), new Vector2(AmmoTrackWidth,10), TrackColor);
            ammoFill = Panel("AmmoFill", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(AmmoTrackWidth,10), AccentColor);
            ammoFillImage = ammoFill.GetComponent<Image>();
            for (int i = 1; i <= 2; i++)
                Panel("AmmoTick" + i, track, Vector2.zero, Vector2.zero, new Vector2(AmmoTrackWidth * i / 3f,0), new Vector2(1,10), new Color(0f,0f,0f,.5f));
        }

        private void BuildCrosshair(RectTransform root)
        {
            var cross = new GameObject("Crosshair", typeof(RectTransform)); cross.transform.SetParent(root, false); cross.layer = 5;
            var cr = cross.GetComponent<RectTransform>(); cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(.5f,.5f); cr.anchoredPosition = Vector2.zero; cr.sizeDelta = Vector2.zero;
            crosshair = cross;
            CrossLine(cr, new Vector2(-7,0), new Vector2(5,2)); CrossLine(cr, new Vector2(7,0), new Vector2(5,2));
            CrossLine(cr, new Vector2(0,-7), new Vector2(2,5)); CrossLine(cr, new Vector2(0,7), new Vector2(2,5));
        }

        // Center-screen wave countdown. Sits above the crosshair so the aim point stays clear,
        // and is driven entirely by WaveManager.NextWaveStartTime (the authoritative schedule).
        private void BuildWaveCountdown(RectTransform root)
        {
            // Raised so the bottom rule clears the reticle: the aim point stays unobstructed.
            RectTransform panel = Panel("WaveCountdown", root, new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(0,140), new Vector2(520,250), new Color(.02f,.03f,.05f,.55f));
            countdownRoot = panel.gameObject;
            countdownGroup = countdownRoot.AddComponent<CanvasGroup>();
            countdownGroup.alpha = 0f; countdownGroup.interactable = false; countdownGroup.blocksRaycasts = false;

            Panel("CountdownTopRule", panel, new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(0,112), new Vector2(300,2), new Color(1f,.55f,.22f,.55f));
            Text title = CenteredLabel("CountdownTitle", panel, "NEXT WAVE", 26, new Vector2(0,66), new Vector2(480,32), Color.white);
            title.fontStyle = FontStyle.Bold;
            countdownNumberText = CenteredLabel("CountdownNumber", panel, "10", 96, new Vector2(0,2), new Vector2(480,132), new Color(1f,.62f,.24f));
            countdownNumberText.fontStyle = FontStyle.Bold;
            CenteredLabel("CountdownSubtitle", panel, "PREPARE FOR COMBAT", 17, new Vector2(0,-66), new Vector2(480,26), MutedColor);
            Panel("CountdownBottomRule", panel, new Vector2(.5f,.5f), new Vector2(.5f,.5f), new Vector2(0,-100), new Vector2(300,2), new Color(1f,.55f,.22f,.55f));

            countdownRoot.SetActive(false);
        }

        // Top-centre boss bar. Same primitives, palette family and tick language as the player health panel, but
        // wider, centred, dark-backed and red-accented so it can never be mistaken for the player's own vitals.
        // It is built once and simply shown or hidden; no bar is ever created for a second boss.
        private void BuildBossBar(RectTransform root)
        {
            RectTransform panel = Panel("BossPanel", root, new Vector2(.5f,1), new Vector2(.5f,1),
                new Vector2(0,-22), new Vector2(BossPanelWidth, 78), new Color(.018f,.012f,.020f,.92f));
            bossPanel = panel.gameObject;
            bossGroup = bossPanel.AddComponent<CanvasGroup>();
            bossGroup.alpha = 0f; bossGroup.interactable = false; bossGroup.blocksRaycasts = false;

            bossAccentImage = Panel("BossAccent", panel, new Vector2(.5f,1), new Vector2(.5f,1),
                new Vector2(0,0), new Vector2(BossPanelWidth, 2), BossAccentColor).GetComponent<Image>();

            bossNameText = Label("BossName", panel, "BOSS", 21, new Vector2(40,-8), new Vector2(400,28), Color.white);
            bossNameText.fontStyle = FontStyle.Bold;
            bossNameText.horizontalOverflow = HorizontalWrapMode.Overflow;

            bossPercentText = Label("BossPercent", panel, "100%", 18, new Vector2(-40,-9), new Vector2(90,26), BossAccentColor);
            RectTransform percentRect = bossPercentText.rectTransform;
            percentRect.anchorMin = percentRect.anchorMax = percentRect.pivot = new Vector2(1,1);
            percentRect.anchoredPosition = new Vector2(-40,-9);
            bossPercentText.alignment = TextAnchor.MiddleRight;
            bossPercentText.fontStyle = FontStyle.Bold;

            RectTransform track = Panel("BossTrack", panel, new Vector2(.5f,1), new Vector2(.5f,1),
                new Vector2(0,-44), new Vector2(BossBarWidth, BossBarHeight), TrackColor);
            // Ghost first, so the live fill always draws over the damage trail.
            bossGhost = Panel("BossGhost", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(BossBarWidth, BossBarHeight), new Color(.5f,.14f,.12f,.8f));
            bossFill = Panel("BossFill", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(BossBarWidth, BossBarHeight), BossAccentColor);
            bossFillImage = bossFill.GetComponent<Image>();
            bossFlashImage = Panel("BossFlash", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(BossBarWidth, BossBarHeight), new Color(1f,.55f,.45f,0f)).GetComponent<Image>();
            for (int i = 1; i <= 7; i++)
                Panel("BossTick" + i, track, Vector2.zero, Vector2.zero,
                    new Vector2(BossBarWidth * i / 8f, 0), new Vector2(1, BossBarHeight), new Color(0f,0f,0f,.45f));

            bossPanel.SetActive(false);
        }

        private void BuildDeathOverlay(RectTransform root)
        {
            RectTransform overlay = Panel("DeathOverlay", root, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(.025f,.018f,.03f,.88f));
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one; overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            deathOverlay = overlay.gameObject;
            RectTransform card = Panel("DeathMessage", overlay, new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, new Vector2(620,180), new Color(.05f,.035f,.045f,.98f));
            Panel("DeathRule", card, Vector2.zero, Vector2.zero, new Vector2(0,178), new Vector2(620,2), new Color(1f,.65f,.59f,.35f));
            Text title = Label("DeathTitle", card, "HAS MUERTO", 42, new Vector2(20,-25), new Vector2(580,65), new Color(1,.65f,.59f)); title.alignment = TextAnchor.MiddleCenter;
            Text retry = Label("RetryInstruction", card, "Presiona R para reiniciar", 24, new Vector2(20,-103), new Vector2(580,40), Color.white); retry.alignment = TextAnchor.MiddleCenter;
            deathOverlay.SetActive(false);
        }

        private void OnEnable()
        {
            if (health != null)
            {
                health.HealthChanged -= RefreshHealth;
                health.HealthChanged += RefreshHealth;
                health.Died -= ShowDeath;
                health.Died += ShowDeath;
            }
            if (waveManager != null) { waveManager.StateChanged -= RefreshWave; waveManager.StateChanged += RefreshWave; }
            if (portal != null) { portal.StateChanged -= RefreshPortal; portal.StateChanged += RefreshPortal; }
            if (weapon != null) { weapon.AmmoChanged -= RefreshAmmo; weapon.AmmoChanged += RefreshAmmo; }
            // Event-driven, so a boss spawning or dying updates the bar on the same frame instead of on a poll.
            EnemyBoss.RegistryChanged -= RefreshBoss;
            EnemyBoss.RegistryChanged += RefreshBoss;
        }

        private void Start()
        {
            if (clock == null) clock = GetComponent<FpsInput>().Clock;
            BindWeapon();
            BindWaveManager();
            BindPortal();
            RefreshClock();
            RefreshWave();
            RefreshPortal();
            RefreshBoss();
        }

        private void Update()
        {
            AnimateHealthBar();
            AnimateAmmo();
            AnimateCountdown();
            AnimateBossBar();
            if (Time.unscaledTime >= nextRefresh)
            {
                RefreshClock();
                RefreshWave();
                RefreshPortal();
                RefreshBoss();
                nextRefresh = Time.unscaledTime + .1f;
            }
        }

        private void BindWaveManager()
        {
            if (waveManager == null)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    waveManager = root.GetComponentInChildren<WaveManager>(true);
                    if (waveManager != null) break;
                }
            }
            if (waveManager != null)
            {
                waveManager.StateChanged -= RefreshWave;
                waveManager.StateChanged += RefreshWave;
            }
        }

        private void BindPortal()
        {
            if (portal == null)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    portal = root.GetComponentInChildren<LevelPortal>(true);
                    if (portal != null) break;
                }
            }
            if (portal != null)
            {
                portal.StateChanged -= RefreshPortal;
                portal.StateChanged += RefreshPortal;
            }
        }

        public void RefreshClock()
        {
            if (GameSession.Instance == null || clock == null) return;
            // Local 24-hour presentation of a monotonic absolute clock: 1440 -> 00:00, 1980 -> 09:00.
            clockText.text = GameSession.FormatClock(GameSession.Instance.CurrentTime);
            stateText.text = clock.VisualStateName;
        }

        public void RefreshWave()
        {
            if (wavePanel == null) return;
            if (waveManager == null) BindWaveManager();
            if (waveManager == null)
            {
                wavePanel.SetActive(false);
                return;
            }
            wavePanel.SetActive(true);
            if (waveManager.AllWavesCompleted)
            {
                waveTitleText.text = $"WAVE {waveManager.TotalWaveCount}/{waveManager.TotalWaveCount}";
                waveDetailText.text = "AREA CLEARED";
            }
            else if (waveManager.IsWaitingBetweenWaves)
            {
                int nextWave = Mathf.Min(waveManager.TotalWaveCount, waveManager.CurrentWaveNumber + 1);
                waveTitleText.text = $"WAVE {nextWave}/{waveManager.TotalWaveCount}";
                waveDetailText.text = "NEXT WAVE...";
            }
            else
            {
                int waveNum = Mathf.Max(1, waveManager.CurrentWaveNumber);
                waveTitleText.text = $"WAVE {waveNum}/{waveManager.TotalWaveCount}";
                waveDetailText.text = $"ENEMIES: {waveManager.EnemiesAlive}";
            }
            RefreshCompletion();
        }

        public void RefreshPortal()
        {
            if (portalPanel == null) return;
            if (portal == null) BindPortal();
            if (portal == null)
            {
                portalPanel.SetActive(false);
                RefreshCompletion();
                return;
            }
            portalPanel.SetActive(true);
            bool unlocked = portal.IsUnlocked;
            string value = portal.HasConsumedEntry ? "PORTAL ENTERED" : unlocked ? "PORTAL OPEN" : "PORTAL LOCKED";
            if (portalText.text != value)
            {
                portalText.text = value;
                portalText.color = unlocked ? new Color(.62f,1f,.72f) : new Color(.95f,.62f,.5f);
            }
            RefreshCompletion();
        }

        private void RefreshCompletion()
        {
            if (completionBanner == null) return;
            bool visible = finalLevel && waveManager != null && waveManager.AllWavesCompleted;
            if (completionBanner.activeSelf != visible) completionBanner.SetActive(visible);
        }

        // Authoritative health only: PlayerHealth raises this on every change (damage, heal, death, retry).
        private void RefreshHealth(float value, float maximum)
        {
            if (healthText != null) healthText.text = $"{Mathf.CeilToInt(value)} / {Mathf.CeilToInt(maximum)}";

            float previous = healthTargetFraction;
            healthMax = Mathf.Max(1f, maximum);
            float current = Mathf.Clamp(value, 0f, healthMax);
            healthTargetFraction = Mathf.Clamp01(current / healthMax);

            if (healthTargetFraction < previous)
            {
                damageFlash = 1f;
                ghostHold = GhostHoldSeconds;
                if (barGhostFraction < previous) barGhostFraction = previous;
            }
            RefreshHealthColour();
        }

        private void RefreshHealthColour()
        {
            Color tier = healthTargetFraction > .6f ? HealthyColor
                : healthTargetFraction > CriticalFraction ? CautionColor
                : CriticalColor;
            if (barFillImage != null) barFillImage.color = tier;
            if (iconCrossA != null) iconCrossA.color = tier;
            if (iconCrossB != null) iconCrossB.color = tier;
        }

        // Resolved from the same GameObject when the serialized reference is empty, so the panel can never
        // display a placeholder: it either reads the weapon or shows nothing meaningful.
        private void BindWeapon()
        {
            if (weapon == null) weapon = GetComponent<HitscanWeapon>();
            if (weapon == null) return;
            weapon.AmmoChanged -= RefreshAmmo;
            weapon.AmmoChanged += RefreshAmmo;
            RefreshAmmo(weapon.Magazine, weapon.Reserve);
            ammoFillFraction = weapon.MagazineFraction;
            if (ammoFill != null) ammoFill.sizeDelta = new Vector2(AmmoTrackWidth * ammoFillFraction, ammoFill.sizeDelta.y);
        }

        // Authoritative ammunition only: HitscanWeapon raises this on every shot, reload and reserve refill.
        private void RefreshAmmo(int magazine, int reserve)
        {
            if (ammoText == null) return;
            ammoText.text = $"{magazine} / {reserve}";

            if (lastReserve >= 0 && reserve > lastReserve)
            {
                refillAmount = reserve - lastReserve;
                refillFlash = 1f;
            }

            lastReserve = reserve;
            RefreshAmmoColour();
        }

        private void RefreshAmmoColour()
        {
            if (weapon == null) return;
            if (weapon.IsReloading) { ammoTierColor = CautionColor; ammoTierIsWarning = true; }
            else if (weapon.Magazine <= 0) { ammoTierColor = CriticalColor; ammoTierIsWarning = true; }
            else if (weapon.MagazineFraction <= AmmoLowFraction) { ammoTierColor = CautionColor; ammoTierIsWarning = true; }
            else { ammoTierColor = AccentColor; ammoTierIsWarning = false; }
        }

        // Per-frame polish only: the fill sweeps to the live magazine fraction (or to the reload progress), the
        // low-ammunition warning pulses subtly, and a collected pickup flashes its accepted amount. No value is
        // invented here - every number comes from the weapon.
        private void AnimateAmmo()
        {
            if (ammoFill == null || weapon == null) return;
            float dt = Time.unscaledDeltaTime;

            float target = weapon.IsReloading ? weapon.ReloadProgress : weapon.MagazineFraction;
            ammoFillFraction = Mathf.MoveTowards(ammoFillFraction, target, dt / AmmoFillSeconds);
            ammoFill.sizeDelta = new Vector2(AmmoTrackWidth * ammoFillFraction, ammoFill.sizeDelta.y);

            bool low = !weapon.IsReloading && weapon.Magazine > 0 && weapon.MagazineFraction <= AmmoLowFraction;
            ammoPulse = low ? Mathf.Repeat(ammoPulse + dt * 1.5f, 1f) : 0f;
            float alpha = low ? .70f + .30f * (.5f + .5f * Mathf.Sin(ammoPulse * Mathf.PI * 2f)) : 1f;
            Color tier = new Color(ammoTierColor.r, ammoTierColor.g, ammoTierColor.b, alpha);

            if (ammoFillImage != null) ammoFillImage.color = tier;
            if (ammoAccentImage != null) ammoAccentImage.color = new Color(tier.r, tier.g, tier.b, low ? alpha : .95f);
            if (ammoRounds != null)
            {
                for (int i = 0; i < ammoRounds.Length; i++)
                    if (ammoRounds[i] != null) ammoRounds[i].color = tier;
            }
            if (ammoText != null) ammoText.color = ammoTierIsWarning ? new Color(tier.r, tier.g, tier.b, alpha) : Color.white;

            refillFlash = Mathf.MoveTowards(refillFlash, 0f, dt / RefillFeedbackSeconds);
            string state = refillFlash > .01f ? "+" + refillAmount
                : weapon.IsReloading ? "RECARGANDO"
                : weapon.Magazine <= 0 && weapon.Reserve <= 0 ? "SIN MUNICIÓN"
                : weapon.Magazine <= 0 ? "VACÍO"
                : string.Empty;
            if (ammoStateText != null)
            {
                if (ammoStateText.text != state) ammoStateText.text = state;
                ammoStateText.color = refillFlash > .01f ? HealthyColor : weapon.IsReloading ? CautionColor : CriticalColor;
            }
        }

        private void AnimateHealthBar()
        {
            if (barFill == null) return;
            float dt = Time.unscaledDeltaTime;

            float rate = healthFillFraction < healthTargetFraction ? dt / FillHealSeconds : dt / FillDamageSeconds;
            healthFillFraction = Mathf.MoveTowards(healthFillFraction, healthTargetFraction, rate);

            if (barGhostFraction > healthTargetFraction + .0001f)
            {
                if (ghostHold > 0f) ghostHold -= dt;
                else barGhostFraction = Mathf.MoveTowards(barGhostFraction, healthTargetFraction, dt / GhostSeconds);
            }
            else
            {
                barGhostFraction = Mathf.Max(barGhostFraction, healthFillFraction);
            }

            if (healthFillFraction > healthTargetFraction) barGhostFraction = Mathf.Max(barGhostFraction, healthFillFraction);
            ApplyBarWidths();

            // Critical glow: slow, low-amplitude pulse; damage flash: single restrained spike.
            bool critical = healthTargetFraction > 0f && healthTargetFraction <= CriticalFraction;
            if (critical) criticalPhase = Mathf.Repeat(criticalPhase + dt * 1.6f, 1f);
            else criticalPhase = 0f;
            damageFlash = Mathf.MoveTowards(damageFlash, 0f, dt / DamageFlashSeconds);

            float pulse = critical ? .10f + .16f * (.5f + .5f * Mathf.Sin(criticalPhase * Mathf.PI * 2f)) : 0f;
            if (barOverlayImage != null)
                barOverlayImage.color = new Color(1f, .32f, .28f, Mathf.Max(pulse, damageFlash * .45f));
            if (accentImage != null)
                accentImage.color = critical ? new Color(1f, .38f, .32f, .6f + .4f * pulse) : AccentColor;
        }

        private void ApplyBarWidths()
        {
            if (barFill != null) barFill.sizeDelta = new Vector2(HealthBarWidth * healthFillFraction, barFill.sizeDelta.y);
            if (barGhost != null) barGhost.sizeDelta = new Vector2(HealthBarWidth * barGhostFraction, barGhost.sizeDelta.y);
        }

        // ==================================== boss bar ====================================

        /// <summary>
        /// Resolves which boss the bar presents. A regular enemy can never reach this path: only
        /// <see cref="EnemyBoss"/> instances register, and a boss unregisters itself the instant it dies, so the
        /// worst case here is an empty bar rather than a stale one. There is one panel, bound to one boss, and
        /// rebinding always releases the previous health subscription first.
        /// </summary>
        public void RefreshBoss()
        {
            if (bossPanel == null) return;

            EnemyBoss candidate = EnemyBoss.Current;
            if (candidate != null && candidate.gameObject.scene != gameObject.scene) candidate = null;

            if (candidate != null)
            {
                if (!ReferenceEquals(candidate, boundBoss)) BindBoss(candidate);
                else SyncBossFraction();
                return;
            }

            if (boundBoss == null) return;

            // The boss is gone (dead, destroyed, or its scene unloaded). Keep the bar up long enough for the
            // fill to drain to zero, then release the binding so the panel can fade out.
            if (bossDismissAt <= 0f) bossDismissAt = Time.unscaledTime + BossDismissDelay;
            if (Time.unscaledTime >= bossDismissAt) DetachBoss();
        }

        private void BindBoss(EnemyBoss boss)
        {
            DetachBoss();
            boundBoss = boss;
            boundBossHealth = boss != null ? boss.Health : null;
            bossFlash = 0f;
            bossGhostHold = 0f;

            if (boundBossHealth != null)
            {
                boundBossHealth.HealthChanged -= RefreshBossHealth;
                boundBossHealth.HealthChanged += RefreshBossHealth;
            }

            bossNameText.text = boss != null ? boss.DisplayName : "BOSS";
            bossMax = boundBossHealth != null ? Mathf.Max(1f, boundBossHealth.MaxHealth) : 1f;
            float current = boundBossHealth != null ? boundBossHealth.CurrentHealth : bossMax;
            bossTargetFraction = Mathf.Clamp01(current / bossMax);
            // No sweep on appear: the bar starts exactly where the boss's health is.
            bossFillFraction = bossTargetFraction;
            bossGhostFraction = bossTargetFraction;
            bossPercentShown = -1;

            bossAlpha = 0f;
            if (bossGroup != null) bossGroup.alpha = 0f;
            bossPanel.SetActive(true);
            ApplyBossWidths();
            RefreshBossPercent();
        }

        private void DetachBoss()
        {
            if (boundBossHealth != null) boundBossHealth.HealthChanged -= RefreshBossHealth;
            boundBoss = null;
            boundBossHealth = null;
            bossDismissAt = 0f;
        }

        private void SyncBossFraction()
        {
            if (boundBossHealth == null) return;
            bossMax = Mathf.Max(1f, boundBossHealth.MaxHealth);
            bossTargetFraction = Mathf.Clamp01(boundBossHealth.CurrentHealth / bossMax);
        }

        // Authoritative boss health only: EnemyHealth raises this on every hit that changes it.
        private void RefreshBossHealth(float current, float maximum)
        {
            bossMax = Mathf.Max(1f, maximum);
            bossTargetFraction = Mathf.Clamp01(current / bossMax);
            bossFlash = 1f;
            bossGhostHold = BossGhostHoldSeconds;
            if (bossGhostFraction < bossTargetFraction) bossGhostFraction = bossTargetFraction;
            RefreshBossPercent();
        }

        private void RefreshBossPercent()
        {
            if (bossPercentText == null) return;
            int percent = Mathf.Clamp(Mathf.CeilToInt(bossTargetFraction * 100f), 0, 100);
            if (percent == bossPercentShown) return;
            bossPercentShown = percent;
            bossPercentText.text = percent + "%";
        }

        private void AnimateBossBar()
        {
            if (bossPanel == null) return;
            float dt = Time.unscaledDeltaTime;

            // Re-read every frame while alive so the fill can never lag behind the health component.
            if (boundBoss != null && boundBoss.IsAlive) SyncBossFraction();
            // The percentage label is re-derived from the same authoritative fraction, so it can never drift
            // from the bar even if the target changed without a HealthChanged event.
            RefreshBossPercent();

            bossFillFraction = Mathf.MoveTowards(bossFillFraction, bossTargetFraction, dt / BossFillSeconds);

            if (bossGhostFraction > bossTargetFraction + .0001f)
            {
                if (bossGhostHold > 0f) bossGhostHold -= dt;
                else bossGhostFraction = Mathf.MoveTowards(bossGhostFraction, bossTargetFraction, dt / BossGhostSeconds);
            }
            else bossGhostFraction = Mathf.Max(bossGhostFraction, bossFillFraction);

            if (bossFillFraction > bossTargetFraction) bossGhostFraction = Mathf.Max(bossGhostFraction, bossFillFraction);
            ApplyBossWidths();

            bossFlash = Mathf.MoveTowards(bossFlash, 0f, dt / DamageFlashSeconds);
            Color tier = bossTargetFraction > CriticalFraction ? BossAccentColor : BossLowColor;
            if (bossFillImage != null) bossFillImage.color = tier;
            if (bossAccentImage != null) bossAccentImage.color = new Color(tier.r, tier.g, tier.b, .96f);
            if (bossPercentText != null) bossPercentText.color = tier;
            if (bossFlashImage != null) bossFlashImage.color = new Color(1f, .55f, .45f, bossFlash * .4f);

            // Stays up while a boss is bound or while a killed boss's fill is still draining.
            bool shouldShow = boundBoss != null || bossFillFraction > .002f;
            bossAlpha = Mathf.MoveTowards(bossAlpha, shouldShow ? 1f : 0f, dt / BossFadeSeconds);
            if (bossGroup != null) bossGroup.alpha = bossAlpha;
            bool visible = bossAlpha > .002f;
            if (bossPanel.activeSelf != visible) bossPanel.SetActive(visible);
        }

        private void ApplyBossWidths()
        {
            if (bossFill != null) bossFill.sizeDelta = new Vector2(BossBarWidth * bossFillFraction, BossBarHeight);
            if (bossGhost != null) bossGhost.sizeDelta = new Vector2(BossBarWidth * bossGhostFraction, BossBarHeight);
        }

        // Returns true while the authoritative schedule is inside the countdown window.
        private bool ResolveCountdown(out int seconds)
        {
            seconds = 0;
            if (waveManager == null || countdownRoot == null) return false;
            if (health != null && health.IsDead) return false;
            if (SceneTransitionService.IsTransitioning) return false;
            if (waveManager.StartupFailed || waveManager.AllWavesCompleted) return false;
            if (!waveManager.IsWaitingBetweenWaves) return false;
            if (waveManager.CurrentWaveNumber + 1 > waveManager.TotalWaveCount) return false;

            double remaining = waveManager.NextWaveStartTime - Time.timeAsDouble;
            if (remaining > CountdownWindow + .5) return false;
            seconds = Mathf.Clamp(Mathf.RoundToInt((float)remaining), 0, (int)CountdownWindow);
            return true;
        }

        // No coroutines and no independent timer: every frame re-reads the same schedule the
        // spawner uses, so a death, retry or scene load can never leave a stale countdown running.
        private void AnimateCountdown()
        {
            if (countdownGroup == null) return;
            float dt = Time.unscaledDeltaTime;

            bool active = ResolveCountdown(out int seconds);
            if (active && seconds != countdownSeconds)
            {
                countdownSeconds = seconds;
                countdownNumberText.text = seconds.ToString("0");
                countdownNumberText.color = seconds <= 3 ? new Color(1f,.44f,.34f) : new Color(1f,.62f,.24f);
                countdownPulse = 1f;
            }
            else if (!active)
            {
                countdownSeconds = -1;
            }

            countdownAlpha = Mathf.MoveTowards(countdownAlpha, active ? 1f : 0f, dt / CountdownFadeSeconds);
            countdownGroup.alpha = countdownAlpha;

            bool visible = countdownAlpha > .002f;
            if (countdownRoot.activeSelf != visible) countdownRoot.SetActive(visible);

            countdownPulse = Mathf.MoveTowards(countdownPulse, 0f, dt / CountdownPulseSeconds);
            float eased = countdownPulse * countdownPulse;
            countdownNumberText.rectTransform.localScale = Vector3.one * (1f + CountdownPulseScale * eased);
        }

        private void ShowDeath()
        {
            deathOverlay.SetActive(true);
            crosshair.SetActive(false);
            // Kill the countdown instantly rather than fading it: a death must never leave a live timer on screen.
            countdownAlpha = 0f; countdownSeconds = -1;
            if (countdownGroup != null) countdownGroup.alpha = 0f;
            if (countdownRoot != null) countdownRoot.SetActive(false);
        }

        private void OnDisable()
        {
            if (health != null) { health.HealthChanged -= RefreshHealth; health.Died -= ShowDeath; }
            if (weapon != null) weapon.AmmoChanged -= RefreshAmmo;
            if (waveManager != null) waveManager.StateChanged -= RefreshWave;
            if (portal != null) portal.StateChanged -= RefreshPortal;
            EnemyBoss.RegistryChanged -= RefreshBoss;
            DetachBoss();
        }

        private RectTransform Panel(string name, RectTransform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.layer = 5; go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = position; rt.sizeDelta = size;
            var image = go.GetComponent<Image>(); image.color = color; image.raycastTarget = false;
            return rt;
        }

        private Text Label(string name, RectTransform parent, string value, int size, Vector2 position, Vector2 dimensions, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.layer = 5; go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0,1); rt.anchoredPosition = position; rt.sizeDelta = dimensions;
            var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size; text.text = value; text.color = color; text.raycastTarget = false;
            text.alignment = TextAnchor.MiddleLeft; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private Text CenteredLabel(string name, RectTransform parent, string value, int size, Vector2 position, Vector2 dimensions, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.layer = 5; go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f,.5f); rt.anchoredPosition = position; rt.sizeDelta = dimensions;
            var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size; text.text = value; text.color = color; text.raycastTarget = false;
            text.alignment = TextAnchor.MiddleCenter; text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private void CrossLine(RectTransform parent, Vector2 position, Vector2 size)
        {
            var line = Panel("Line", parent, new Vector2(.5f,.5f), new Vector2(.5f,.5f), position, size, new Color(1,1,1,.85f));
            var outline = line.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0,0,0,.8f); outline.effectDistance = Vector2.one;
        }
    }
}
