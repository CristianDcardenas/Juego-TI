using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace JuegoTI.UI
{
    /// <summary>
    /// Full in-game Pause Menu toggled with ESC (Keyboard) or Start/Menu (Xbox Gamepad).
    /// Suspends gameplay & day/night clock cleanly, exposes live audio/sensitivity/FOV/FPS settings,
    /// control guide, restart level and return to MainMenu.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(120)]
    public sealed class PauseMenuController : MonoBehaviour
    {
        private FpsInput input;
        private PlayerHealth health;
        private DayNightCycle clock;

        private GameObject pauseRoot;
        private GameObject mainPanel;
        private GameObject optionsPanel;
        private GameObject controlsPanel;
        private Button resumeButton;
        private Text difficultyValueText;

        private void Awake()
        {
            input = GetComponent<FpsInput>();
            health = GetComponent<PlayerHealth>();
            if (input != null) input.ExternalPauseHandlerAttached = true;
        }

        private void Start()
        {
            if (input != null) clock = input.Clock;
            if (clock == null) clock = FindAnyObjectByType<DayNightCycle>();
            TacticalUiFactory.EnsureEventSystem();
            BuildUi();
            SetPaused(false);
        }

        private void OnDestroy()
        {
            if (GamePauseState.IsPaused) GamePauseState.SetPaused(false);
        }

        private void Update()
        {
            if (input == null) return;
            if (health != null && health.IsDead)
            {
                if (GamePauseState.IsPaused) SetPaused(false);
                return;
            }
            if (SceneTransitionService.IsTransitioning) return;

            bool togglePressed = input.ConsumePauseToggle();
            // Gamepad B closes subpanel or resumes when paused
            bool backPressed = GamePauseState.IsPaused && Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;

            if (togglePressed || backPressed)
            {
                if (GamePauseState.IsPaused && (optionsPanel.activeSelf || controlsPanel.activeSelf))
                {
                    ShowSubPanel(mainPanel);
                }
                else
                {
                    SetPaused(!GamePauseState.IsPaused);
                }
            }
        }

        public void SetPaused(bool paused)
        {
            GamePauseState.SetPaused(paused);
            if (pauseRoot != null) pauseRoot.SetActive(paused);
            if (clock != null) clock.SetClockSuspended(paused);

            if (paused)
            {
                ShowSubPanel(mainPanel);
                if (input != null) input.SetCursorCaptured(false);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (resumeButton != null && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
            }
            else
            {
                if (input != null && (health == null || !health.IsDead) && !GamePauseState.IsCursorOverlayActive)
                    input.SetCursorCaptured(true);
            }
        }

        private void ShowSubPanel(GameObject target)
        {
            if (mainPanel != null) mainPanel.SetActive(target == mainPanel);
            if (optionsPanel != null) optionsPanel.SetActive(target == optionsPanel);
            if (controlsPanel != null) controlsPanel.SetActive(target == controlsPanel);
        }

        private void BuildUi()
        {
            Canvas canvas = TacticalUiFactory.CreateOverlayCanvas("PauseMenuCanvas", transform, 45, true);
            RectTransform root = canvas.GetComponent<RectTransform>();

            RectTransform backdrop = TacticalUiFactory.CreateStretchPanel("PauseOverlay", root, TacticalUiFactory.OverlayBackdrop, true);
            pauseRoot = backdrop.gameObject;

            BuildMainPauseCard(backdrop);
            BuildOptionsCard(backdrop);
            BuildControlsCard(backdrop);

            pauseRoot.SetActive(false);
        }

        private void BuildMainPauseCard(RectTransform backdrop)
        {
            RectTransform card = TacticalUiFactory.CreatePanel("MainPauseCard", backdrop,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(420f, 440f), TacticalUiFactory.PanelBg, true);
            mainPanel = card.gameObject;

            TacticalUiFactory.CreatePanel("TopAccent", card, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), TacticalUiFactory.AccentAmber);

            Text title = TacticalUiFactory.CreateLabel("Title", card, "PAUSA", 34, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -22f);
            title.rectTransform.sizeDelta = new Vector2(360f, 44f);

            string levelLabel = gameObject.scene.name.Contains("Level02") ? "NIVEL 2 · RUINAS CORRUPTAS" : "NIVEL 1 · BOSQUE MALDITO";
            Text sub = TacticalUiFactory.CreateLabel("Sub", card,
                $"{levelLabel}  |  DIFICULTAD: {GameSettings.DifficultyDisplayName(GameSettings.Difficulty)}",
                12, TacticalUiFactory.TextMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            sub.rectTransform.anchorMin = sub.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            sub.rectTransform.pivot = new Vector2(0.5f, 1f);
            sub.rectTransform.anchoredPosition = new Vector2(0f, -68f);
            sub.rectTransform.sizeDelta = new Vector2(380f, 22f);
            difficultyValueText = sub;

            var stack = new GameObject("Buttons", typeof(RectTransform), typeof(VerticalLayoutGroup));
            stack.layer = 5;
            stack.transform.SetParent(card, false);
            var sRt = stack.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.5f, 0f);
            sRt.anchorMax = new Vector2(0.5f, 1f);
            sRt.offsetMin = new Vector2(-170f, 32f);
            sRt.offsetMax = new Vector2(170f, -108f);
            var vlg = stack.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;

            resumeButton = TacticalUiFactory.CreateTacticalButton("BtnResume", sRt, "CONTINUAR",
                new Vector2(340f, 48f), TacticalUiFactory.AccentGreen, () => SetPaused(false));

            TacticalUiFactory.CreateTacticalButton("BtnRestart", sRt, "REINICIAR NIVEL",
                new Vector2(340f, 48f), TacticalUiFactory.AccentAmber, RestartCurrentLevel);

            TacticalUiFactory.CreateTacticalButton("BtnOptions", sRt, "OPCIONES",
                new Vector2(340f, 48f), TacticalUiFactory.AccentCyan, () => ShowSubPanel(optionsPanel));

            TacticalUiFactory.CreateTacticalButton("BtnControls", sRt, "CONTROLES",
                new Vector2(340f, 48f), TacticalUiFactory.AccentCyan, () => ShowSubPanel(controlsPanel));

            TacticalUiFactory.CreateTacticalButton("BtnMainMenu", sRt, "MENÚ PRINCIPAL",
                new Vector2(340f, 48f), TacticalUiFactory.AccentCrimson, ReturnToMainMenu);
        }

        private void BuildOptionsCard(RectTransform backdrop)
        {
            RectTransform card = TacticalUiFactory.CreatePanel("OptionsPauseCard", backdrop,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(540f, 510f), TacticalUiFactory.PanelBg, true);
            optionsPanel = card.gameObject;

            TacticalUiFactory.CreatePanel("TopAccent", card, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), TacticalUiFactory.AccentCyan);

            Text title = TacticalUiFactory.CreateLabel("Title", card, "OPCIONES", 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -18f);
            title.rectTransform.sizeDelta = new Vector2(480f, 38f);

            var stack = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup));
            stack.layer = 5;
            stack.transform.SetParent(card, false);
            var sRt = stack.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.5f, 0f);
            sRt.anchorMax = new Vector2(0.5f, 1f);
            sRt.offsetMin = new Vector2(-230f, 82f);
            sRt.offsetMax = new Vector2(230f, -72f);
            var vlg = stack.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;

            TacticalUiFactory.CreateSliderRow("MusicVol", sRt, "VOLUMEN MÚSICA", 0f, 1f, GameSettings.MusicVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => GameSettings.MusicVolume = v);

            TacticalUiFactory.CreateSliderRow("SfxVol", sRt, "VOLUMEN EFECTOS (SFX)", 0f, 1f, GameSettings.SfxVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => GameSettings.SfxVolume = v);

            TacticalUiFactory.CreateSliderRow("MouseSens", sRt, "SENSIBILIDAD RATÓN", 0.03f, 0.30f, GameSettings.MouseSensitivity,
                v => $"{v * 10f:0.0}", v => GameSettings.MouseSensitivity = v);

            TacticalUiFactory.CreateSliderRow("StickSens", sRt, "SENSIBILIDAD MANDO XBOX", 90f, 320f, GameSettings.StickSensitivity,
                v => $"{Mathf.RoundToInt(v)}°/s", v => GameSettings.StickSensitivity = v);

            TacticalUiFactory.CreateSliderRow("Fov", sRt, "CAMPO DE VISIÓN (FOV)", 60f, 95f, GameSettings.FieldOfView,
                v => $"{Mathf.RoundToInt(v)}°", v => GameSettings.FieldOfView = v);

            TacticalUiFactory.CreateToggleRow("ShowFps", sRt, "MOSTRAR CONTADOR FPS", GameSettings.ShowFps,
                v => GameSettings.ShowFps = v);

            Button back = TacticalUiFactory.CreateTacticalButton("BtnBack", card, "VOLVER",
                new Vector2(220f, 44f), TacticalUiFactory.AccentAmber, () => ShowSubPanel(mainPanel));
            var bRt = back.GetComponent<RectTransform>();
            bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(0.5f, 0f);
            bRt.anchoredPosition = new Vector2(0f, 22f);

            optionsPanel.SetActive(false);
        }

        private void BuildControlsCard(RectTransform backdrop)
        {
            RectTransform card = TacticalUiFactory.CreatePanel("ControlsPauseCard", backdrop,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(680f, 470f), TacticalUiFactory.PanelBg, true);
            controlsPanel = card.gameObject;

            TacticalUiFactory.CreatePanel("TopAccent", card, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), TacticalUiFactory.AccentCyan);

            Text title = TacticalUiFactory.CreateLabel("Title", card, "CONTROLES", 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(0f, -18f);
            title.rectTransform.sizeDelta = new Vector2(620f, 34f);

            string kbText =
                "TECLADO Y RATÓN\n\n" +
                "  W A S D          Moverse\n" +
                "  Ratón            Mirar / Apuntar\n" +
                "  Clic Izquierdo   Disparar\n" +
                "  Clic Derecho     Apuntado Preciso (ADS)\n" +
                "  R                Recargar Arma\n" +
                "  Q / Ctrl Izq     Esquiva Táctica (Dash)\n" +
                "  Shift Izq        Correr (Sprint)\n" +
                "  Espacio          Saltar\n" +
                "  Mantener T       Acelerar Tiempo x8\n" +
                "  ESC              Pausa";

            string padText =
                "MANDO XBOX\n\n" +
                "  Stick Izq        Moverse\n" +
                "  Stick Der        Mirar / Apuntar\n" +
                "  RT               Disparar\n" +
                "  LT               Apuntado Preciso (ADS)\n" +
                "  X                Recargar Arma\n" +
                "  LB               Esquiva Táctica (Dash)\n" +
                "  Click Stick Izq  Sprint (L3)\n" +
                "  A                Saltar\n" +
                "  Mantener Y       Acelerar Tiempo x8\n" +
                "  Start / Menú     Pausa  |  B Reintentar";

            Text left = TacticalUiFactory.CreateLabel("KbCol", card, kbText, 14, TacticalUiFactory.TextPrimary, TextAnchor.UpperLeft);
            left.rectTransform.anchorMin = new Vector2(0f, 0f);
            left.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            left.rectTransform.offsetMin = new Vector2(32f, 80f);
            left.rectTransform.offsetMax = new Vector2(-12f, -72f);

            Text right = TacticalUiFactory.CreateLabel("PadCol", card, padText, 14, TacticalUiFactory.TextPrimary, TextAnchor.UpperLeft);
            right.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            right.rectTransform.anchorMax = new Vector2(1f, 1f);
            right.rectTransform.offsetMin = new Vector2(12f, 80f);
            right.rectTransform.offsetMax = new Vector2(-32f, -72f);

            Button back = TacticalUiFactory.CreateTacticalButton("BtnBack", card, "VOLVER",
                new Vector2(220f, 44f), TacticalUiFactory.AccentAmber, () => ShowSubPanel(mainPanel));
            var bRt = back.GetComponent<RectTransform>();
            bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(0.5f, 0f);
            bRt.anchoredPosition = new Vector2(0f, 22f);

            controlsPanel.SetActive(false);
        }

        private void RestartCurrentLevel()
        {
            SetPaused(false);
            string path = gameObject.scene.path;
            SceneTransitionService service = SceneTransitionService.GetOrCreate();
            double localMin = GameSession.Instance != null ? GameSession.LocalTimeOfDay(GameSession.Instance.CurrentTime) : GameSession.DayStartTime;
            service.BeginTransition(path, localMin, "PauseMenuRestart");
        }

        private void ReturnToMainMenu()
        {
            SetPaused(false);
            SceneTransitionService service = SceneTransitionService.GetOrCreate();
            if (!service.BeginMenuTransition(GameSettings.MainMenuScenePath, "PauseMenuReturn"))
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(GameSettings.MainMenuScenePath);
            }
        }
    }
}
