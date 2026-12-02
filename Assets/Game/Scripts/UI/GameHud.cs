using JuegoTI.Combat;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Portal;
using JuegoTI.Waves;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.EventSystems;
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

        // ---- Presentation polish runtime state --------------------------------------
        private FpsPlayerController playerController;
        private FpsInput playerInput;
        private RectTransform crossLeft, crossRight, crossTop, crossBottom;
        private Image[] crossImages;
        private float crosshairSpread;
        private Image[] hitMarkerLines;
        private float hitMarkerTimer;
        private Color hitMarkerColor = Color.white;
        private Text hitPopupText;
        private float hitPopupTimer;

        private GameObject dashPanel;
        private RectTransform dashFill;
        private Image dashFillImage;
        private Text dashStateText;
        private const float DashTrackWidth = 178f;

        private GameObject scorePanel;
        private Text scoreValueText, comboText, fpsText;
        private RectTransform comboFill;
        private GameObject fpsPill;
        private float fpsSmooth = 60f;

        private GameObject noticeBanner;
        private CanvasGroup noticeGroup;
        private Text noticeText;
        private Image noticeAccent;
        private float noticeTimer;
        private float noticeAlpha;

        private GameObject portalWaypoint;
        private RectTransform portalWaypointRect;
        private Text portalWaypointText;

        private Text deathStatsText;
        private Button deathRetryButton;
        private GameObject victoryOverlay;
        private Text victoryStatsText;
        private GameObject victoryNewRecordBadge;
        private Button victoryReplayButton;
        private bool victoryCardShown;
        private bool victoryFreeRoam;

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
            playerController = GetComponent<FpsPlayerController>();
            playerInput = GetComponent<FpsInput>();
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            TacticalUiFactory.EnsureEventSystem();

            var canvasObject = new GameObject("GameHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false); canvasObject.layer = 5;
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280,720); scaler.matchWidthOrHeight = .5f;
            RectTransform root = canvasObject.GetComponent<RectTransform>();

            BuildHealthPanel(root);
            BuildDashPanel(root);
            BuildAmmoPanel(root);
            BuildWavePanel(root);
            BuildPortalPanel(root);
            BuildClockPanel(root);
            BuildScorePanel(root);
            BuildTimeHint(root);
            BuildCompletionBanner(root);
            BuildTacticalNotice(root);
            BuildPortalWaypoint(root);
            BuildCrosshair(root);
            BuildWaveCountdown(root);
            BuildBossBar(root);
            BuildDeathOverlay(root);
            BuildVictoryOverlay(root);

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
            waveTitleText = Label("WaveTitle", waveRect, "OLEADA 1/3", 17, new Vector2(16,-10), new Vector2(200,26), MutedColor);
            waveTitleText.fontStyle = FontStyle.Bold;
            waveDetailText = Label("WaveDetail", waveRect, "ENEMIGOS: 0", 21, new Vector2(16,-38), new Vector2(200,30), Color.white);
            waveDetailText.fontStyle = FontStyle.Bold;
        }

        private void BuildPortalPanel(RectTransform root)
        {
            RectTransform portalRect = Panel("PortalPanel", root, new Vector2(0,1), new Vector2(0,1), new Vector2(24,-108), new Vector2(230,54), PanelColor);
            portalPanel = portalRect.gameObject;
            Panel("PortalRule", portalRect, Vector2.zero, Vector2.zero, new Vector2(0,52), new Vector2(230,1), new Color(1f,1f,1f,.07f));
            portalText = Label("PortalState", portalRect, "PORTAL BLOQUEADO", 16, new Vector2(16,-13), new Vector2(204,30), new Color(.95f,.62f,.5f));
            portalText.fontStyle = FontStyle.Bold;
        }

        private void BuildClockPanel(RectTransform root)
        {
            RectTransform right = Panel("ClockPanel", root, new Vector2(1,1), new Vector2(1,1), new Vector2(-24,-24), new Vector2(220,82), PanelColor);
            Panel("ClockRule", right, Vector2.zero, Vector2.zero, new Vector2(0,80), new Vector2(220,1), new Color(1f,1f,1f,.07f));
            clockText = Label("GlobalTime", right, "09:00", 30, new Vector2(16,-7), new Vector2(190,42), Color.white);
            clockText.fontStyle = FontStyle.Bold;
            stateText = Label("DayState", right, "Día", 16, new Vector2(16,-50), new Vector2(190,24), MutedColor);
        }

        private void BuildScorePanel(RectTransform root)
        {
            RectTransform panel = Panel("ScorePanel", root, new Vector2(1,1), new Vector2(1,1), new Vector2(-24,-114), new Vector2(220,76), PanelColor);
            scorePanel = panel.gameObject;
            Panel("ScoreRule", panel, Vector2.zero, Vector2.zero, new Vector2(0,74), new Vector2(220,1), new Color(1f,1f,1f,.07f));
            Panel("ScoreAccent", panel, Vector2.zero, Vector2.zero, new Vector2(217,0), new Vector2(3,76), TacticalUiFactory.AccentCyan);

            Text title = Label("ScoreTitle", panel, "PUNTUACIÓN", 12, new Vector2(14,-8), new Vector2(115,18), MutedColor);
            title.fontStyle = FontStyle.Bold;
            comboText = Label("ComboValue", panel, string.Empty, 13, new Vector2(118,-8), new Vector2(88,18), TacticalUiFactory.AccentGold);
            comboText.alignment = TextAnchor.MiddleRight;
            comboText.fontStyle = FontStyle.Bold;

            scoreValueText = Label("ScoreValue", panel, "0", 26, new Vector2(14,-26), new Vector2(192,32), Color.white);
            scoreValueText.fontStyle = FontStyle.Bold;

            RectTransform comboTrack = Panel("ComboTrack", panel, Vector2.zero, Vector2.zero, new Vector2(14,10), new Vector2(190,5), TrackColor);
            comboFill = Panel("ComboFill", comboTrack, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(0,5), TacticalUiFactory.AccentGold);

            // Optional FPS pill right beneath ScorePanel (controlled by GameSettings.ShowFps)
            RectTransform fpsRect = Panel("FpsPill", root, new Vector2(1,1), new Vector2(1,1), new Vector2(-24,-196), new Vector2(112,26), PanelColor);
            fpsPill = fpsRect.gameObject;
            fpsText = Label("FpsValue", fpsRect, "60 FPS", 13, new Vector2(10,-3), new Vector2(92,20), TacticalUiFactory.AccentGreen);
            fpsText.alignment = TextAnchor.MiddleCenter;
            fpsText.fontStyle = FontStyle.Bold;
            fpsPill.SetActive(GameSettings.ShowFps);
        }

        private void BuildDashPanel(RectTransform root)
        {
            RectTransform panel = Panel("DashPanel", root, Vector2.zero, Vector2.zero, new Vector2(30,146), new Vector2(214,36), PanelColor);
            dashPanel = panel.gameObject;
            Panel("DashAccent", panel, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(3,36), TacticalUiFactory.AccentCyan);
            Text title = Label("DashTitle", panel, "ESQUIVA [Q / LB]", 11, new Vector2(12,-4), new Vector2(128,16), MutedColor);
            title.fontStyle = FontStyle.Bold;
            dashStateText = Label("DashState", panel, "LISTA", 11, new Vector2(138,-4), new Vector2(64,16), TacticalUiFactory.AccentCyan);
            dashStateText.alignment = TextAnchor.MiddleRight;
            dashStateText.fontStyle = FontStyle.Bold;

            RectTransform track = Panel("DashTrack", panel, Vector2.zero, Vector2.zero, new Vector2(12,7), new Vector2(DashTrackWidth,6), TrackColor);
            dashFill = Panel("DashFill", track, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(DashTrackWidth,6), TacticalUiFactory.AccentCyan);
            dashFillImage = dashFill.GetComponent<Image>();
        }

        private void BuildTacticalNotice(RectTransform root)
        {
            RectTransform panel = Panel("TacticalNotice", root, new Vector2(.5f,1), new Vector2(.5f,1), new Vector2(0,-108), new Vector2(560,42), new Color(.022f,.030f,.046f,.92f));
            noticeBanner = panel.gameObject;
            noticeGroup = noticeBanner.AddComponent<CanvasGroup>();
            noticeGroup.alpha = 0f;
            noticeGroup.interactable = false;
            noticeGroup.blocksRaycasts = false;
            noticeAccent = Panel("NoticeAccent", panel, new Vector2(.5f,1), new Vector2(.5f,1), Vector2.zero, new Vector2(560,2), TacticalUiFactory.AccentCyan).GetComponent<Image>();
            noticeText = CenteredLabel("NoticeText", panel, string.Empty, 16, Vector2.zero, new Vector2(536,34), Color.white);
            noticeText.fontStyle = FontStyle.Bold;
            noticeBanner.SetActive(false);
        }

        private void BuildPortalWaypoint(RectTransform root)
        {
            RectTransform wp = Panel("PortalWaypoint", root, new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, new Vector2(146,32), new Color(.02f,.05f,.07f,.88f));
            portalWaypoint = wp.gameObject;
            portalWaypointRect = wp;
            Panel("WpAccent", wp, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(3,32), TacticalUiFactory.AccentCyan);
            portalWaypointText = CenteredLabel("WpText", wp, "PORTAL · 0m", 13, new Vector2(2,0), new Vector2(134,26), TacticalUiFactory.AccentCyan);
            portalWaypointText.fontStyle = FontStyle.Bold;
            portalWaypoint.SetActive(false);
        }

        private void BuildTimeHint(RectTransform root)
        {
            RectTransform hint = Panel("TimeHint", root, new Vector2(.5f,0), new Vector2(.5f,0), new Vector2(0,22), new Vector2(500,32), new Color(.024f,.031f,.043f,.72f));
            Text instructions = Label("Instruction", hint, "[R] Recargar  ·  [Clic Der] Apuntar  ·  [Q] Esquivar  ·  [T] Tiempo  ·  [ESC] Pausa", 13, new Vector2(10,-3), new Vector2(480,26), new Color(.84f,.89f,.94f,.92f));
            instructions.alignment = TextAnchor.MiddleCenter;
        }

        private void BuildCompletionBanner(RectTransform root)
        {
            RectTransform banner = Panel("CompletionBanner", root, new Vector2(.5f,1), new Vector2(.5f,1), new Vector2(0,-24), new Vector2(420,84), new Color(.03f,.05f,.045f,.92f));
            completionBanner = banner.gameObject;
            Panel("CompletionRule", banner, Vector2.zero, Vector2.zero, new Vector2(0,82), new Vector2(420,1), new Color(.6f,1f,.7f,.35f));
            completionTitleText = Label("CompletionTitle", banner, "¡VICTORIA!", 28, new Vector2(20,-8), new Vector2(380,38), new Color(.6f,1f,.7f));
            completionTitleText.alignment = TextAnchor.MiddleCenter;
            completionTitleText.fontStyle = FontStyle.Bold;
            completionDetailText = Label("CompletionDetail", banner, "TODAS LAS OLEADAS SUPERADAS", 14, new Vector2(20,-48), new Vector2(380,26), MutedColor);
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
            crossLeft = CrossLine(cr, new Vector2(-8,0), new Vector2(6,2));
            crossRight = CrossLine(cr, new Vector2(8,0), new Vector2(6,2));
            crossBottom = CrossLine(cr, new Vector2(0,-8), new Vector2(2,6));
            crossTop = CrossLine(cr, new Vector2(0,8), new Vector2(2,6));
            RectTransform crossDot = CrossLine(cr, Vector2.zero, new Vector2(2,2)); // crisp center dot
            crossImages = new[]
            {
                crossLeft.GetComponent<Image>(),
                crossRight.GetComponent<Image>(),
                crossBottom.GetComponent<Image>(),
                crossTop.GetComponent<Image>(),
                crossDot.GetComponent<Image>()
            };

            // Tactical diagonal hitmarker X
            hitMarkerLines = new Image[4];
            Vector2[] offsets = { new Vector2(-9, 9), new Vector2(9, 9), new Vector2(-9, -9), new Vector2(9, -9) };
            float[] angles = { 45f, -45f, -45f, 45f };
            for (int i = 0; i < 4; i++)
            {
                RectTransform hm = Panel("HitMark" + i, cr, new Vector2(.5f,.5f), new Vector2(.5f,.5f), offsets[i], new Vector2(8, 2.2f), new Color(1,1,1,0));
                hm.localRotation = Quaternion.Euler(0f, 0f, angles[i]);
                hitMarkerLines[i] = hm.GetComponent<Image>();
            }

            hitPopupText = CenteredLabel("HitPopup", cr, string.Empty, 15, new Vector2(54, -22), new Vector2(180, 26), TacticalUiFactory.AccentGold);
            hitPopupText.fontStyle = FontStyle.Bold;
            hitPopupText.color = new Color(1,1,1,0);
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
            Text title = CenteredLabel("CountdownTitle", panel, "SIGUIENTE OLEADA", 26, new Vector2(0,66), new Vector2(480,32), Color.white);
            title.fontStyle = FontStyle.Bold;
            countdownNumberText = CenteredLabel("CountdownNumber", panel, "10", 96, new Vector2(0,2), new Vector2(480,132), new Color(1f,.62f,.24f));
            countdownNumberText.fontStyle = FontStyle.Bold;
            CenteredLabel("CountdownSubtitle", panel, "PREPÁRATE PARA EL COMBATE", 17, new Vector2(0,-66), new Vector2(480,26), MutedColor);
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
            RectTransform overlay = Panel("DeathOverlay", root, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(.025f,.015f,.028f,.88f));
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one; overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().raycastTarget = true;
            deathOverlay = overlay.gameObject;
            RectTransform card = Panel("DeathMessage", overlay, new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, new Vector2(580,290), new Color(.045f,.028f,.038f,.98f));
            Panel("DeathRule", card, Vector2.zero, Vector2.zero, new Vector2(0,287), new Vector2(580,3), CriticalColor);
            Text title = Label("DeathTitle", card, "HAS MUERTO", 42, new Vector2(20,-22), new Vector2(540,56), new Color(1,.62f,.56f));
            title.alignment = TextAnchor.MiddleCenter;
            title.fontStyle = FontStyle.Bold;

            deathStatsText = Label("DeathStats", card, "Puntuación: 0  ·  Eliminados: 0", 16, new Vector2(20,-84), new Vector2(540,44), MutedColor);
            deathStatsText.alignment = TextAnchor.MiddleCenter;

            Text retry = Label("RetryInstruction", card, "Presiona [R] / [B] o elige una opción", 15, new Vector2(20,-134), new Vector2(540,26), Color.white);
            retry.alignment = TextAnchor.MiddleCenter;

            deathRetryButton = TacticalUiFactory.CreateTacticalButton("BtnDeathRetry", card, "REINTENTAR NIVEL [R]",
                new Vector2(240f, 48f), TacticalUiFactory.AccentAmber, () => { if (health != null) health.RetryCurrentLevel(); }, 16);
            var rRt = deathRetryButton.GetComponent<RectTransform>();
            rRt.anchorMin = rRt.anchorMax = rRt.pivot = new Vector2(.5f, 0f);
            rRt.anchoredPosition = new Vector2(-132f, 34f);

            Button menuBtn = TacticalUiFactory.CreateTacticalButton("BtnDeathMenu", card, "MENÚ PRINCIPAL",
                new Vector2(240f, 48f), TacticalUiFactory.AccentCrimson, ReturnToMainMenu, 16);
            var mRt = menuBtn.GetComponent<RectTransform>();
            mRt.anchorMin = mRt.anchorMax = mRt.pivot = new Vector2(.5f, 0f);
            mRt.anchoredPosition = new Vector2(132f, 34f);

            deathOverlay.SetActive(false);
        }

        private void BuildVictoryOverlay(RectTransform root)
        {
            RectTransform overlay = Panel("VictoryOverlay", root, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(.014f,.024f,.022f,.82f));
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one; overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().raycastTarget = true;
            victoryOverlay = overlay.gameObject;

            RectTransform card = Panel("VictoryCard", overlay, new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, new Vector2(640,420), new Color(.028f,.042f,.046f,.98f));
            Panel("VictoryRule", card, Vector2.zero, Vector2.zero, new Vector2(0,417), new Vector2(640,3), HealthyColor);

            Text title = Label("VictoryTitle", card, "¡VICTORIA!", 40, new Vector2(20,-22), new Vector2(600,52), HealthyColor);
            title.alignment = TextAnchor.MiddleCenter;
            title.fontStyle = FontStyle.Bold;

            RectTransform badge = Panel("NewRecordBadge", card, new Vector2(.5f,1f), new Vector2(.5f,1f), new Vector2(0,-80), new Vector2(220,26), new Color(.22f,.17f,.04f,.95f));
            victoryNewRecordBadge = badge.gameObject;
            Text badgeTxt = CenteredLabel("BadgeText", badge, "★ NUEVO RÉCORD ★", 13, Vector2.zero, new Vector2(210,22), TacticalUiFactory.AccentGold);
            badgeTxt.fontStyle = FontStyle.Bold;
            victoryNewRecordBadge.SetActive(false);

            victoryStatsText = Label("VictoryStats", card, string.Empty, 17, new Vector2(40,-116), new Vector2(560,156), Color.white);
            victoryStatsText.alignment = TextAnchor.MiddleCenter;
            victoryStatsText.lineSpacing = 1.35f;

            victoryReplayButton = TacticalUiFactory.CreateTacticalButton("BtnVictoryReplay", card, "JUGAR DE NUEVO",
                new Vector2(190f, 48f), HealthyColor, StartFreshCampaign, 15);
            var rpRt = victoryReplayButton.GetComponent<RectTransform>();
            rpRt.anchorMin = rpRt.anchorMax = rpRt.pivot = new Vector2(.5f, 0f);
            rpRt.anchoredPosition = new Vector2(-202f, 34f);

            Button freeRoamBtn = TacticalUiFactory.CreateTacticalButton("BtnFreeRoam", card, "SEGUIR EXPLORANDO",
                new Vector2(200f, 48f), TacticalUiFactory.AccentCyan, EnterVictoryFreeRoam, 14);
            var frRt = freeRoamBtn.GetComponent<RectTransform>();
            frRt.anchorMin = frRt.anchorMax = frRt.pivot = new Vector2(.5f, 0f);
            frRt.anchoredPosition = new Vector2(0f, 34f);

            Button menuBtn = TacticalUiFactory.CreateTacticalButton("BtnVictoryMenu", card, "MENÚ PRINCIPAL",
                new Vector2(190f, 48f), AccentColor, ReturnToMainMenu, 15);
            var vmRt = menuBtn.GetComponent<RectTransform>();
            vmRt.anchorMin = vmRt.anchorMax = vmRt.pivot = new Vector2(.5f, 0f);
            vmRt.anchoredPosition = new Vector2(202f, 34f);

            victoryOverlay.SetActive(false);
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
            if (weapon != null)
            {
                weapon.AmmoChanged -= RefreshAmmo;
                weapon.AmmoChanged += RefreshAmmo;
                weapon.ShotResolved -= OnShotResolved;
                weapon.ShotResolved += OnShotResolved;
            }
            // Event-driven, so a boss spawning or dying updates the bar on the same frame instead of on a poll.
            EnemyBoss.RegistryChanged -= RefreshBoss;
            EnemyBoss.RegistryChanged += RefreshBoss;
            CombatSupplyDirector.TacticalNotice -= ShowTacticalNotice;
            CombatSupplyDirector.TacticalNotice += ShowTacticalNotice;
            GameSettings.SettingsChanged -= OnSettingsChanged;
            GameSettings.SettingsChanged += OnSettingsChanged;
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
            RefreshScore();
            OnSettingsChanged();
        }

        private void Update()
        {
            AnimateHealthBar();
            AnimateAmmo();
            AnimateDash();
            AnimateCrosshairAndHitmarker();
            AnimateNotice();
            AnimatePortalWaypoint();
            AnimateCountdown();
            AnimateBossBar();
            AnimateScoreAndFps();
            if (Time.unscaledTime >= nextRefresh)
            {
                RefreshClock();
                RefreshWave();
                RefreshPortal();
                RefreshBoss();
                RefreshScore();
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
            stateText.text = LocalizeDayState(clock.VisualStateName);
        }

        private static string LocalizeDayState(string raw)
        {
            return raw switch
            {
                "Day" => "Día",
                "Afternoon" => "Tarde",
                "Sunset" => "Atardecer",
                "Twilight" => "Crepúsculo",
                "Night" => "Noche",
                "LateNight" => "Noche Cerrada",
                "DeepNight" => "Madrugada",
                "PreDawn" => "Pre-Amanecer",
                "Dawn" => "Amanecer",
                "Morning" => "Mañana",
                _ => raw ?? string.Empty
            };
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
                waveTitleText.text = $"OLEADA {waveManager.TotalWaveCount}/{waveManager.TotalWaveCount}";
                waveDetailText.text = "¡ÁREA DESPEJADA!";
            }
            else if (waveManager.IsWaitingBetweenWaves)
            {
                int nextWave = Mathf.Min(waveManager.TotalWaveCount, waveManager.CurrentWaveNumber + 1);
                waveTitleText.text = $"OLEADA {nextWave}/{waveManager.TotalWaveCount}";
                waveDetailText.text = "SIGUIENTE OLEADA...";
            }
            else
            {
                int waveNum = Mathf.Max(1, waveManager.CurrentWaveNumber);
                waveTitleText.text = $"OLEADA {waveNum}/{waveManager.TotalWaveCount}";
                waveDetailText.text = $"ENEMIGOS: {waveManager.EnemiesAlive}";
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
            string value = portal.HasConsumedEntry ? "PORTAL CRUZADO" : unlocked ? "PORTAL ABIERTO" : "PORTAL BLOQUEADO";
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

            if (visible && !victoryCardShown && !victoryFreeRoam && victoryOverlay != null)
            {
                victoryCardShown = true;
                ShowVictorySummary();
            }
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
            weapon.ShotResolved -= OnShotResolved;
            weapon.ShotResolved += OnShotResolved;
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
            GamePauseState.SetCursorOverlayActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (deathStatsText != null)
            {
                GameSession s = GameSession.Instance;
                int waveNum = waveManager != null ? Mathf.Max(1, waveManager.CurrentWaveNumber) : 1;
                int waveTot = waveManager != null ? Mathf.Max(1, waveManager.TotalWaveCount) : 3;
                int sc = s != null ? s.Score : 0;
                int kills = s != null ? s.TotalKills : 0;
                deathStatsText.text = $"Oleada {waveNum}/{waveTot}  ·  Eliminados: {kills}  ·  Puntuación: {sc:N0}";
            }
            deathOverlay.SetActive(true);
            crosshair.SetActive(false);
            // Kill the countdown instantly rather than fading it: a death must never leave a live timer on screen.
            countdownAlpha = 0f; countdownSeconds = -1;
            if (countdownGroup != null) countdownGroup.alpha = 0f;
            if (countdownRoot != null) countdownRoot.SetActive(false);
            if (deathRetryButton != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(deathRetryButton.gameObject);
        }

        private void ShowVictorySummary()
        {
            if (victoryOverlay == null) return;
            GamePauseState.SetCursorOverlayActive(true);
            if (playerInput != null) playerInput.SetCursorCaptured(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            GameSession s = GameSession.Instance;
            int sc = s != null ? s.Score : 0;
            int kills = s != null ? s.TotalKills : 0;
            int crits = s != null ? s.HeadshotKills : 0;
            int bosses = s != null ? s.BossesDefeated : 0;
            float acc = s != null ? s.AccuracyPercent : 0f;
            string elapsed = s != null ? GameSession.FormatElapsed(s.RunElapsedSeconds) : "00:00";

            if (victoryNewRecordBadge != null) victoryNewRecordBadge.SetActive(s != null && s.IsNewHighScore && sc > 0);
            if (victoryStatsText != null)
            {
                victoryStatsText.text =
                    $"PUNTUACIÓN FINAL:  {sc:N0}   (RÉCORD: {GameSettings.HighScore:N0})\n" +
                    $"ENEMIGOS ELIMINADOS:  {kills}   ·   JEFES:  {bosses}\n" +
                    $"DISPAROS CRÍTICOS:  {crits}   ·   PRECISIÓN:  {acc:0.0}%\n" +
                    $"TIEMPO TOTAL:  {elapsed}   ·   DIFICULTAD:  {GameSettings.DifficultyDisplayName(GameSettings.Difficulty)}";
            }

            victoryOverlay.SetActive(true);
            if (crosshair != null) crosshair.SetActive(false);
            if (victoryReplayButton != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(victoryReplayButton.gameObject);
        }

        private void EnterVictoryFreeRoam()
        {
            victoryFreeRoam = true;
            if (victoryOverlay != null) victoryOverlay.SetActive(false);
            GamePauseState.SetCursorOverlayActive(false);
            if (crosshair != null) crosshair.SetActive(true);
            if (playerInput != null) playerInput.SetCursorCaptured(true);
        }

        private void StartFreshCampaign()
        {
            GamePauseState.Reset();
            GameSession.GetOrCreate().ResetForNewRun(GameSession.NewRunTime);
            SceneTransitionService.GetOrCreate().BeginTransition(GameSettings.Level01ScenePath, GameSession.DayStartTime, "VictoryReplay");
        }

        private void ReturnToMainMenu()
        {
            GamePauseState.Reset();
            if (!SceneTransitionService.GetOrCreate().BeginMenuTransition(GameSettings.MainMenuScenePath, "HudReturnMenu"))
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(GameSettings.MainMenuScenePath);
            }
        }

        // ---- New presentation & combat feedback helpers -------------------------------------

        private void OnShotResolved(ShotResolution shot)
        {
            crosshairSpread = Mathf.Min(18f, crosshairSpread + (playerController != null && playerController.IsAiming ? 4f : 9f));
            if (!shot.HitEnemy) return;

            hitMarkerTimer = shot.KilledEnemy ? 0.24f : 0.16f;
            hitMarkerColor = shot.KilledEnemy
                ? CriticalColor
                : shot.IsHeadshot
                    ? TacticalUiFactory.AccentGold
                    : Color.white;

            if (hitPopupText != null && (shot.KilledEnemy || shot.IsHeadshot))
            {
                hitPopupTimer = 0.85f;
                if (shot.KilledEnemy && shot.IsBoss)
                {
                    hitPopupText.text = $"¡JEFE DERROTADO! +{shot.PointsAwarded}";
                    hitPopupText.color = TacticalUiFactory.AccentGold;
                }
                else if (shot.KilledEnemy && shot.IsHeadshot)
                {
                    hitPopupText.text = $"¡CRÍTICO! +{shot.PointsAwarded}";
                    hitPopupText.color = TacticalUiFactory.AccentGold;
                }
                else if (shot.KilledEnemy)
                {
                    hitPopupText.text = $"+{shot.PointsAwarded}";
                    hitPopupText.color = Color.white;
                }
                else
                {
                    hitPopupText.text = "¡CRÍTICO!";
                    hitPopupText.color = TacticalUiFactory.AccentGold;
                }
            }
        }

        private void ShowTacticalNotice(string message, Color color)
        {
            if (noticeBanner == null || noticeText == null) return;
            noticeText.text = message;
            noticeText.color = Color.Lerp(color, Color.white, 0.35f);
            if (noticeAccent != null) noticeAccent.color = color;
            noticeTimer = 3.4f;
            noticeBanner.SetActive(true);
        }

        private void OnSettingsChanged()
        {
            if (fpsPill != null) fpsPill.SetActive(GameSettings.ShowFps);
        }

        private void RefreshScore()
        {
            if (scoreValueText == null || GameSession.Instance == null) return;
            GameSession s = GameSession.Instance;
            scoreValueText.text = s.Score.ToString("N0");
            if (comboText != null)
            {
                comboText.text = s.ComboMultiplier > 1 ? $"COMBO x{s.ComboMultiplier}" : string.Empty;
            }
        }

        private void AnimateScoreAndFps()
        {
            if (comboFill != null && GameSession.Instance != null)
            {
                float frac = GameSession.Instance.ComboRemainingFraction;
                comboFill.sizeDelta = new Vector2(190f * frac, comboFill.sizeDelta.y);
            }

            if (fpsPill != null && fpsPill.activeSelf && fpsText != null)
            {
                float inst = Time.unscaledDeltaTime > 0.0001f ? 1f / Time.unscaledDeltaTime : 60f;
                fpsSmooth = Mathf.Lerp(fpsSmooth, inst, Time.unscaledDeltaTime * 5f);
                fpsText.text = $"{Mathf.RoundToInt(fpsSmooth)} FPS";
            }
        }

        private void AnimateDash()
        {
            if (dashFill == null || playerController == null) return;
            float frac = playerController.DashCooldownFraction;
            dashFill.sizeDelta = new Vector2(DashTrackWidth * frac, dashFill.sizeDelta.y);
            bool ready = playerController.IsDashReady;
            Color col = ready ? TacticalUiFactory.AccentCyan : CautionColor;
            if (dashFillImage != null) dashFillImage.color = col;
            if (dashStateText != null)
            {
                dashStateText.text = ready ? "LISTA" : $"{playerController.DashCooldownRemaining:0.0}s";
                dashStateText.color = col;
            }
        }

        private void AnimateCrosshairAndHitmarker()
        {
            float dt = Time.unscaledDeltaTime;
            float aimBlend = playerController != null ? playerController.AimBlend : 0f;
            float moveSpread = playerController != null ? playerController.NormalizedMoveSpeed * 7f : 0f;
            float aimFactor = Mathf.Lerp(1f, 0.35f, aimBlend);
            crosshairSpread = Mathf.MoveTowards(crosshairSpread, 0f, dt * 36f);
            float gap = (7f + moveSpread + crosshairSpread) * aimFactor;

            if (crossLeft != null) crossLeft.anchoredPosition = new Vector2(-gap, 0f);
            if (crossRight != null) crossRight.anchoredPosition = new Vector2(gap, 0f);
            if (crossTop != null) crossTop.anchoredPosition = new Vector2(0f, gap);
            if (crossBottom != null) crossBottom.anchoredPosition = new Vector2(0f, -gap);

            // Fade out the 2D HUD crosshair smoothly in ADS so the 3D holographic reflex sight takes over cleanly
            if (crossImages != null)
            {
                float hudCrossAlpha = 0.85f * (1f - Mathf.SmoothStep(0.25f, 0.85f, aimBlend));
                Color c = new Color(1f, 1f, 1f, hudCrossAlpha);
                for (int i = 0; i < crossImages.Length; i++)
                    if (crossImages[i] != null) crossImages[i].color = c;
            }

            if (hitMarkerLines != null)
            {
                hitMarkerTimer = Mathf.MoveTowards(hitMarkerTimer, 0f, dt);
                float a = Mathf.Clamp01(hitMarkerTimer / 0.14f);
                Color c = new Color(hitMarkerColor.r, hitMarkerColor.g, hitMarkerColor.b, a);
                for (int i = 0; i < hitMarkerLines.Length; i++)
                    if (hitMarkerLines[i] != null) hitMarkerLines[i].color = c;
            }

            if (hitPopupText != null)
            {
                if (hitPopupTimer > 0f)
                {
                    hitPopupTimer = Mathf.MoveTowards(hitPopupTimer, 0f, dt);
                    float t = 1f - Mathf.Clamp01(hitPopupTimer / 0.85f);
                    Color c = hitPopupText.color;
                    hitPopupText.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(hitPopupTimer / 0.35f));
                    hitPopupText.rectTransform.anchoredPosition = new Vector2(54f, -22f + t * 24f);
                }
                else if (hitPopupText.color.a > 0f)
                {
                    Color c = hitPopupText.color;
                    hitPopupText.color = new Color(c.r, c.g, c.b, 0f);
                }
            }
        }

        private void AnimateNotice()
        {
            if (noticeBanner == null || noticeGroup == null) return;
            float dt = Time.unscaledDeltaTime;
            if (noticeTimer > 0f) noticeTimer = Mathf.Max(0f, noticeTimer - dt);
            float target = noticeTimer > 0f ? 1f : 0f;
            noticeAlpha = Mathf.MoveTowards(noticeAlpha, target, dt * 3.5f);
            noticeGroup.alpha = noticeAlpha;
            bool vis = noticeAlpha > 0.01f;
            if (noticeBanner.activeSelf != vis) noticeBanner.SetActive(vis);
            if (vis)
            {
                float targetY = (BossBarVisible || CompletionVisible) ? -108f : -24f;
                var rt = noticeBanner.GetComponent<RectTransform>();
                rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(rt.anchoredPosition.y, targetY, 1f - Mathf.Exp(-14f * dt)));
            }
        }

        private void AnimatePortalWaypoint()
        {
            if (portalWaypoint == null) return;
            bool active = portal != null && portal.IsUnlocked && !portal.HasConsumedEntry
                && (health == null || !health.IsDead) && !GamePauseState.IsPaused;
            if (!active)
            {
                if (portalWaypoint.activeSelf) portalWaypoint.SetActive(false);
                return;
            }

            Camera cam = playerController != null ? playerController.GameplayCamera : Camera.main;
            if (cam == null) { portalWaypoint.SetActive(false); return; }

            Vector3 worldTarget = portal.transform.position + Vector3.up * 2.4f;
            float dist = Vector3.Distance(cam.transform.position, portal.transform.position);
            Vector3 vp = cam.WorldToViewportPoint(worldTarget);
            bool behind = vp.z < 0f;
            if (behind)
            {
                vp.x = 1f - vp.x;
                vp.y = 0.08f;
            }

            float x = (Mathf.Clamp(vp.x, 0.08f, 0.92f) - 0.5f) * 1280f;
            float y = (Mathf.Clamp(vp.y, 0.14f, 0.84f) - 0.5f) * 720f;
            portalWaypointRect.anchoredPosition = new Vector2(x, y);
            string arrow = behind ? "▼ " : vp.x < 0.1f ? "◄ " : vp.x > 0.9f ? "► " : "◆ ";
            portalWaypointText.text = $"{arrow}PORTAL · {Mathf.RoundToInt(dist)}m";
            if (!portalWaypoint.activeSelf) portalWaypoint.SetActive(true);
        }

        private void OnDisable()
        {
            if (health != null) { health.HealthChanged -= RefreshHealth; health.Died -= ShowDeath; }
            if (weapon != null) { weapon.AmmoChanged -= RefreshAmmo; weapon.ShotResolved -= OnShotResolved; }
            if (waveManager != null) waveManager.StateChanged -= RefreshWave;
            if (portal != null) portal.StateChanged -= RefreshPortal;
            EnemyBoss.RegistryChanged -= RefreshBoss;
            CombatSupplyDirector.TacticalNotice -= ShowTacticalNotice;
            GameSettings.SettingsChanged -= OnSettingsChanged;
            GamePauseState.SetCursorOverlayActive(false);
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

        private RectTransform CrossLine(RectTransform parent, Vector2 position, Vector2 size)
        {
            var line = Panel("Line", parent, new Vector2(.5f,.5f), new Vector2(.5f,.5f), position, size, new Color(1,1,1,.85f));
            var outline = line.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0,0,0,.8f); outline.effectDistance = Vector2.one;
            return line;
        }
    }
}
