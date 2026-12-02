using System;
using JuegoTI.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace JuegoTI.UI
{
    /// <summary>
    /// Shared UGUI builder and tactical theme for MainMenu, PauseMenu, GameHud overlays and Radar.
    /// Guarantees InputSystemUIInputModule EventSystem setup so Mouse, Keyboard and Xbox Gamepad
    /// navigation work consistently across every screen.
    /// </summary>
    public static class TacticalUiFactory
    {
        public static readonly Color PanelBg = new Color(0.024f, 0.031f, 0.045f, 0.90f);
        public static readonly Color CardBg = new Color(0.045f, 0.056f, 0.078f, 0.95f);
        public static readonly Color CardHoverBg = new Color(0.085f, 0.105f, 0.145f, 0.98f);
        public static readonly Color OverlayBackdrop = new Color(0.012f, 0.016f, 0.026f, 0.78f);
        public static readonly Color Hairline = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color AccentAmber = new Color(1f, 0.56f, 0.22f, 0.98f);
        public static readonly Color AccentCyan = new Color(0.32f, 0.86f, 0.98f, 0.96f);
        public static readonly Color AccentGreen = new Color(0.36f, 0.88f, 0.48f, 0.96f);
        public static readonly Color AccentCrimson = new Color(0.92f, 0.28f, 0.30f, 0.96f);
        public static readonly Color AccentGold = new Color(1f, 0.82f, 0.28f, 0.98f);
        public static readonly Color TextPrimary = new Color(0.96f, 0.97f, 0.99f, 1f);
        public static readonly Color TextMuted = new Color(0.62f, 0.71f, 0.79f, 1f);

        private static Font cachedFont;
        private static Sprite circleSprite;
        private static Sprite ringSprite;
        private static Texture2D circleTex;
        private static Texture2D ringTex;

        public static Font DefaultFont
        {
            get
            {
                if (cachedFont == null) cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return cachedFont;
            }
        }

        public static EventSystem EnsureEventSystem()
        {
            EventSystem existing = EventSystem.current;
            if (existing == null) existing = UnityEngine.Object.FindAnyObjectByType<EventSystem>();

            if (existing != null)
            {
                if (existing.GetComponent<InputSystemUIInputModule>() == null)
                {
                    var standalone = existing.GetComponent<StandaloneInputModule>();
                    if (standalone != null) UnityEngine.Object.Destroy(standalone);
                    var mod = existing.gameObject.AddComponent<InputSystemUIInputModule>();
                    mod.AssignDefaultActions();
                }
                return existing;
            }

            var go = new GameObject("EventSystem_UI");
            var es = go.AddComponent<EventSystem>();
            var inputModule = go.AddComponent<InputSystemUIInputModule>();
            inputModule.AssignDefaultActions();
            return es;
        }

        public static Canvas CreateOverlayCanvas(string name, Transform parent, int sortingOrder, bool interactive)
        {
            var go = interactive
                ? new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))
                : new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.layer = 5;
            if (parent != null) go.transform.SetParent(parent, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static RectTransform CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 pos, Vector2 size, Color color, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return rt;
        }

        public static RectTransform CreateStretchPanel(string name, Transform parent, Color color, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return rt;
        }

        public static Text CreateLabel(string name, Transform parent, string text, int fontSize, Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = DefaultFont;
            t.fontSize = fontSize;
            t.text = text;
            t.color = color;
            t.alignment = alignment;
            t.fontStyle = style;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static Button CreateTacticalButton(string name, Transform parent, string label, Vector2 size,
            Color accentColor, Action onClick, int fontSize = 18, AudioSource uiAudio = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.layer = 5;
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;

            var bg = go.GetComponent<Image>();
            bg.color = CardBg;
            bg.raycastTarget = true;

            // Left tactical accent bar
            RectTransform bar = CreatePanel("Accent", rt, new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 0f), accentColor, false);
            Image barImg = bar.GetComponent<Image>();

            // Top hairline
            CreatePanel("TopLine", rt, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 1f), Hairline, false);

            Text txt = CreateLabel("Label", rt, label, fontSize, TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            RectTransform txtRt = txt.rectTransform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(14f, 0f);
            txtRt.offsetMax = new Vector2(-10f, 0f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f, 1f);
            colors.selectedColor = new Color(1.35f, 1.35f, 1.35f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            var fx = go.AddComponent<TacticalButtonFeedback>();
            fx.Configure(bg, barImg, txt, CardBg, CardHoverBg, accentColor, uiAudio);

            btn.onClick.AddListener(() =>
            {
                PlayClick(uiAudio);
                onClick?.Invoke();
            });
            return btn;
        }

        public static Slider CreateSliderRow(string name, Transform parent, string title, float min, float max,
            float initial, Func<float, string> formatter, Action<float> onChanged, float width = 460f)
        {
            var row = new GameObject(name, typeof(RectTransform));
            row.layer = 5;
            row.transform.SetParent(parent, false);
            var rowRt = row.GetComponent<RectTransform>();
            rowRt.sizeDelta = new Vector2(width, 46f);

            Text label = CreateLabel("Title", rowRt, title, 15, TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            label.rectTransform.anchorMax = new Vector2(0.7f, 1f);
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;

            Text valText = CreateLabel("Value", rowRt, formatter(initial), 15, AccentAmber, TextAnchor.MiddleRight, FontStyle.Bold);
            valText.rectTransform.anchorMin = new Vector2(0.7f, 0.5f);
            valText.rectTransform.anchorMax = new Vector2(1f, 1f);
            valText.rectTransform.offsetMin = Vector2.zero;
            valText.rectTransform.offsetMax = Vector2.zero;

            var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderGo.layer = 5;
            sliderGo.transform.SetParent(rowRt, false);
            var sRt = sliderGo.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 0.52f);
            sRt.offsetMin = new Vector2(0f, 4f);
            sRt.offsetMax = new Vector2(0f, -4f);

            // Background track
            RectTransform bg = CreatePanel("Track", sRt, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 8f), new Color(0.11f, 0.13f, 0.17f, 1f), true);

            // Fill area
            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.layer = 5;
            fillArea.transform.SetParent(sRt, false);
            var fillAreaRt = fillArea.GetComponent<RectTransform>();
            fillAreaRt.anchorMin = new Vector2(0f, 0.5f);
            fillAreaRt.anchorMax = new Vector2(1f, 0.5f);
            fillAreaRt.sizeDelta = new Vector2(0f, 8f);

            RectTransform fill = CreatePanel("Fill", fillAreaRt, Vector2.zero, Vector2.one,
                new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, AccentAmber, false);

            // Handle slide area
            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.layer = 5;
            handleArea.transform.SetParent(sRt, false);
            var haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.layer = 5;
            handleGo.transform.SetParent(haRt, false);
            var hRt = handleGo.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(18f, 18f);
            var hImg = handleGo.GetComponent<Image>();
            hImg.sprite = GetCircleSprite();
            hImg.color = Color.white;
            hImg.raycastTarget = true;

            var slider = sliderGo.GetComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
            slider.onValueChanged.AddListener(v =>
            {
                valText.text = formatter(v);
                onChanged?.Invoke(v);
            });
            return slider;
        }

        public static Button CreateToggleRow(string name, Transform parent, string title, bool initial,
            Action<bool> onChanged, float width = 460f, AudioSource uiAudio = null)
        {
            var row = new GameObject(name, typeof(RectTransform));
            row.layer = 5;
            row.transform.SetParent(parent, false);
            var rowRt = row.GetComponent<RectTransform>();
            rowRt.sizeDelta = new Vector2(width, 38f);

            Text label = CreateLabel("Title", rowRt, title, 15, TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(0.68f, 1f);
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;

            bool state = initial;
            var btnGo = new GameObject("ToggleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.layer = 5;
            btnGo.transform.SetParent(rowRt, false);
            var bRt = btnGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0.70f, 0.1f);
            bRt.anchorMax = new Vector2(1f, 0.9f);
            bRt.offsetMin = Vector2.zero;
            bRt.offsetMax = Vector2.zero;

            var bg = btnGo.GetComponent<Image>();
            Text stateTxt = CreateLabel("State", bRt, "", 14, TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            stateTxt.rectTransform.anchorMin = Vector2.zero;
            stateTxt.rectTransform.anchorMax = Vector2.one;
            stateTxt.rectTransform.offsetMin = Vector2.zero;
            stateTxt.rectTransform.offsetMax = Vector2.zero;

            void RefreshVisual()
            {
                bg.color = state ? new Color(0.16f, 0.45f, 0.25f, 0.95f) : new Color(0.14f, 0.16f, 0.20f, 0.95f);
                stateTxt.text = state ? "ACTIVADO" : "DESACTIVADO";
                stateTxt.color = state ? AccentGreen : TextMuted;
            }

            RefreshVisual();
            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() =>
            {
                state = !state;
                RefreshVisual();
                PlayClick(uiAudio);
                onChanged?.Invoke(state);
            });
            return btn;
        }

        public static Sprite GetCircleSprite()
        {
            if (circleSprite != null) return circleSprite;
            const int n = 64;
            circleTex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "UI_Circle_RUNTIME",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[n * n];
            float half = (n - 1) * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(r + 1f - dist);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            circleTex.SetPixels32(px);
            circleTex.Apply(false, true);
            circleSprite = Sprite.Create(circleTex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return circleSprite;
        }

        public static Sprite GetRingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int n = 128;
            ringTex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "UI_Ring_RUNTIME",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[n * n];
            float half = (n - 1) * 0.5f;
            float outer = half - 1.5f;
            float inner = outer - 2.6f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(outer + 1f - dist) * Mathf.Clamp01(dist - inner + 1f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            ringTex.SetPixels32(px);
            ringTex.Apply(false, true);
            ringSprite = Sprite.Create(ringTex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return ringSprite;
        }

        public static void PlayHover(AudioSource fallbackAudio = null)
        {
            if (CombatEffectsController.Instance != null)
            {
                CombatEffectsController.PlayUiHover();
            }
            else if (fallbackAudio != null)
            {
                AudioClip clip = CombatEffectsController.GetUiHoverClip();
                if (clip != null) fallbackAudio.PlayOneShot(clip, 0.22f * JuegoTI.Game.GameSettings.SfxVolume);
            }
        }

        public static void PlayClick(AudioSource fallbackAudio = null)
        {
            if (CombatEffectsController.Instance != null)
            {
                CombatEffectsController.PlayUiClick();
            }
            else if (fallbackAudio != null)
            {
                AudioClip clip = CombatEffectsController.GetUiClickClip();
                if (clip != null) fallbackAudio.PlayOneShot(clip, 0.32f * JuegoTI.Game.GameSettings.SfxVolume);
            }
        }
    }

    public sealed class TacticalButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        private Image bg;
        private Image accentBar;
        private Text label;
        private Color normalBg;
        private Color hoverBg;
        private Color accentColor;
        private AudioSource uiAudio;
        private bool highlighted;

        public void Configure(Image background, Image bar, Text text, Color normal, Color hover, Color accent, AudioSource audio)
        {
            bg = background;
            accentBar = bar;
            label = text;
            normalBg = normal;
            hoverBg = hover;
            accentColor = accent;
            uiAudio = audio;
            Apply(false);
        }

        public void OnPointerEnter(PointerEventData eventData) { SetHighlighted(true); }
        public void OnPointerExit(PointerEventData eventData) { SetHighlighted(false); }
        public void OnSelect(BaseEventData eventData) { SetHighlighted(true); }
        public void OnDeselect(BaseEventData eventData) { SetHighlighted(false); }

        private void SetHighlighted(bool value)
        {
            if (highlighted == value) return;
            highlighted = value;
            if (value) TacticalUiFactory.PlayHover(uiAudio);
            Apply(value);
        }

        private void Apply(bool on)
        {
            if (bg != null) bg.color = on ? hoverBg : normalBg;
            if (accentBar != null)
            {
                var rt = accentBar.rectTransform;
                rt.sizeDelta = new Vector2(on ? 8f : 4f, 0f);
                accentBar.color = on ? Color.Lerp(accentColor, Color.white, 0.22f) : accentColor;
            }
            if (label != null) label.color = on ? Color.white : TacticalUiFactory.TextPrimary;
        }
    }
}
