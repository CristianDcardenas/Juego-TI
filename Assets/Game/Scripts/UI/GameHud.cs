using JuegoTI.Game;
using JuegoTI.Player;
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
        [SerializeField] private PlayerHealth health;
        [SerializeField] private DayNightCycle clock;
        [SerializeField] private WaveManager waveManager;
        [SerializeField] private Font font;
        private Text healthText, clockText, stateText, waveTitleText, waveDetailText;
        private GameObject deathOverlay, crosshair, wavePanel;
        private float nextRefresh;
        public string DisplayedHealth => healthText != null ? healthText.text : "";
        public string DisplayedClock => clockText != null ? clockText.text : "";
        public string DisplayedDayState => stateText != null ? stateText.text : "";
        public string DisplayedWaveTitle => waveTitleText != null ? waveTitleText.text : "";
        public string DisplayedWaveDetail => waveDetailText != null ? waveDetailText.text : "";
        public string DisplayedWaveStatus => wavePanel != null && wavePanel.activeSelf
            ? (string.IsNullOrEmpty(DisplayedWaveDetail) ? DisplayedWaveTitle : $"{DisplayedWaveTitle}\n{DisplayedWaveDetail}")
            : "";
        public bool DeathVisible => deathOverlay != null && deathOverlay.activeSelf;

        private void Awake()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasObject = new GameObject("GameHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false); canvasObject.layer = 5;
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280,720); scaler.matchWidthOrHeight = .5f;
            RectTransform root = canvasObject.GetComponent<RectTransform>();
            RectTransform left = Panel("HealthPanel", root, new Vector2(0,1), new Vector2(0,1), new Vector2(24,-24), new Vector2(220,82), new Color(.025f,.035f,.055f,.9f));
            Label("HealthTitle", left, "SALUD", 14, new Vector2(16,-10), new Vector2(190,20), new Color(.65f,.84f,.87f));
            healthText = Label("HealthValue", left, "100 / 100", 30, new Vector2(16,-31), new Vector2(190,42), Color.white);
            RectTransform waveRect = Panel("WavePanel", root, new Vector2(0,1), new Vector2(0,1), new Vector2(24,-116), new Vector2(220,76), new Color(.025f,.035f,.055f,.9f));
            wavePanel = waveRect.gameObject;
            waveTitleText = Label("WaveTitle", waveRect, "WAVE 1/3", 18, new Vector2(16,-10), new Vector2(190,26), new Color(.65f,.84f,.87f));
            waveDetailText = Label("WaveDetail", waveRect, "ENEMIES: 0", 22, new Vector2(16,-38), new Vector2(190,30), Color.white);
            RectTransform right = Panel("ClockPanel", root, new Vector2(1,1), new Vector2(1,1), new Vector2(-24,-24), new Vector2(220,82), new Color(.025f,.035f,.055f,.9f));
            clockText = Label("GlobalTime", right, "09:00", 30, new Vector2(16,-7), new Vector2(190,42), Color.white);
            stateText = Label("DayState", right, "Day", 16, new Vector2(16,-50), new Vector2(190,24), new Color(.65f,.84f,.87f));
            RectTransform hint = Panel("TimeHint", root, new Vector2(.5f,0), new Vector2(.5f,0), new Vector2(0,22), new Vector2(370,38), new Color(.025f,.035f,.055f,.9f));
            Text instructions = Label("Instruction", hint, "Mantén T para acelerar el tiempo", 18, new Vector2(10,-4), new Vector2(350,30), Color.white);
            instructions.alignment = TextAnchor.MiddleCenter;
            var cross = new GameObject("Crosshair", typeof(RectTransform)); cross.transform.SetParent(root, false); cross.layer = 5;
            var cr = cross.GetComponent<RectTransform>(); cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(.5f,.5f); cr.anchoredPosition = Vector2.zero; cr.sizeDelta = Vector2.zero;
            crosshair = cross;
            CrossLine(cr, new Vector2(-7,0), new Vector2(5,2)); CrossLine(cr, new Vector2(7,0), new Vector2(5,2));
            CrossLine(cr, new Vector2(0,-7), new Vector2(2,5)); CrossLine(cr, new Vector2(0,7), new Vector2(2,5));
            RectTransform overlay = Panel("DeathOverlay", root, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, new Color(.025f,.018f,.03f,.88f));
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one; overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            deathOverlay = overlay.gameObject;
            RectTransform card = Panel("DeathMessage", overlay, new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, new Vector2(620,180), new Color(.05f,.035f,.045f,.98f));
            Text title = Label("DeathTitle", card, "HAS MUERTO", 42, new Vector2(20,-25), new Vector2(580,65), new Color(1,.65f,.59f)); title.alignment = TextAnchor.MiddleCenter;
            Text retry = Label("RetryInstruction", card, "Presiona R para reiniciar", 24, new Vector2(20,-103), new Vector2(580,40), Color.white); retry.alignment = TextAnchor.MiddleCenter;
            deathOverlay.SetActive(false);
            RefreshHealth(health.CurrentHealth, health.MaxHealth);
        }
        private void OnEnable()
        {
            health.HealthChanged += RefreshHealth;
            health.Died += ShowDeath;
            if (waveManager != null) waveManager.StateChanged += RefreshWave;
        }
        private void Start()
        {
            if (clock == null) clock = GetComponent<FpsInput>().Clock;
            BindWaveManager();
            RefreshClock();
            RefreshWave();
        }
        private void Update()
        {
            if (Time.unscaledTime >= nextRefresh)
            {
                RefreshClock();
                RefreshWave();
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
        public void RefreshClock()
        {
            if (GameSession.Instance == null || clock == null) return;
            long minutes = (long)System.Math.Floor(GameSession.Instance.CurrentTime);
            clockText.text = $"{(minutes / 60) % 24:00}:{minutes % 60:00}";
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
        }
        private void RefreshHealth(float value, float maximum) { if (healthText != null) healthText.text = $"{Mathf.CeilToInt(value)} / {Mathf.CeilToInt(maximum)}"; }
        private void ShowDeath() { deathOverlay.SetActive(true); crosshair.SetActive(false); }
        private void OnDisable()
        {
            if (health != null) { health.HealthChanged -= RefreshHealth; health.Died -= ShowDeath; }
            if (waveManager != null) waveManager.StateChanged -= RefreshWave;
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
        private void CrossLine(RectTransform parent, Vector2 position, Vector2 size)
        {
            var line = Panel("Line", parent, new Vector2(.5f,.5f), new Vector2(.5f,.5f), position, size, new Color(1,1,1,.85f));
            var outline = line.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0,0,0,.8f); outline.effectDistance = Vector2.one;
        }
    }
}
