using JuegoTI.Player;
using UnityEngine;
using UnityEngine.UI;

namespace JuegoTI.UI
{
    /// <summary>
    /// Screen-edge damage feedback: a soft crimson vignette that flashes in when the player is hurt,
    /// scales with the damage actually received, and settles into a slow low-health pulse under the
    /// critical threshold. Presentation only — every value is read from PlayerHealth, so no second
    /// health state exists and no gameplay system is touched.
    /// </summary>
    [DefaultExecutionOrder(110)]
    [DisallowMultipleComponent]
    public sealed class DamageVignette : MonoBehaviour
    {
        // ---- Palette ----------------------------------------------------------------
        // Deep crimson rather than flat red: it reads as damage without washing the scene out.
        private static readonly Color VignetteColor = new Color(.46f, .035f, .06f, 1f);

        // ---- Envelope tuning --------------------------------------------------------
        private const float RiseSeconds = .07f;    // fast fade-in so the hit feels immediate
        private const float HoldSeconds = .09f;    // brief peak before the fade-out starts
        private const float MinFadeSeconds = .45f; // small hits clear quickly
        private const float MaxFadeSeconds = 1.20f; // heavy hits linger

        // ---- Intensity tuning -------------------------------------------------------
        private const float BaseStrength = .26f;
        private const float StrengthPerHealthFraction = 1.25f;

        // ---- Low-health warning -----------------------------------------------------
        // Matches GameHud.CriticalFraction so the bar and the screen agree on "critical".
        private const float CriticalFraction = .3f;
        private const float LowHealthBase = .15f;
        private const float LowHealthPulse = .07f;
        private const float LowHealthPulseSeconds = 2.4f;

        // ---- Vignette gradient ------------------------------------------------------
        private const int TextureSize = 256;
        private const float ClearRadius = .55f; // rounded-rect distance that stays fully transparent
        private const float EdgeRadius = 1.18f; // rounded-rect distance that reaches full strength
        private const float SpriteStrength = .85f;
        private const int CanvasSortingOrder = 19; // directly below the gameplay HUD canvas (20)

        [SerializeField] private PlayerHealth health;

        private Image image;
        private Sprite sprite;
        private Texture2D texture;

        private float lastHealth = -1f, maxHealth = 100f;
        private float peak, phase = 999f, fadeSeconds = MaxFadeSeconds, lowPulse;
        private bool lowHealthActive;

        // ---- Evidence surface (read-only) -------------------------------------------
        public float VignetteAlpha => image != null ? image.color.a : 0f;
        public bool VignetteVisible => VignetteAlpha > .01f;
        public bool LowHealthWarningActive => lowHealthActive;
        public float PeakIntensity => peak;
        public PlayerHealth Health => health;

        private void Awake()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            BuildCanvas();
            if (health != null)
            {
                maxHealth = Mathf.Max(1f, health.MaxHealth);
                lastHealth = health.CurrentHealth;
            }
            Apply(0f);
        }

        private void OnEnable()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            if (health == null) return;
            // Unsubscribe first: re-enabling must never stack a second handler.
            health.HealthChanged -= OnHealthChanged;
            health.HealthChanged += OnHealthChanged;
            health.Died -= OnDied;
            health.Died += OnDied;
        }

        private void OnDisable()
        {
            if (health == null) return;
            health.HealthChanged -= OnHealthChanged;
            health.Died -= OnDied;
        }

        private void OnDestroy()
        {
            // The gradient is generated at runtime and flagged DontSave, so it must be released by hand.
            if (image != null) image.sprite = null;
            if (sprite != null) Destroy(sprite);
            if (texture != null) Destroy(texture);
        }

        // ------------------------------------------------------------------ animation

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            phase += dt;

            float hit = peak * Envelope(phase);
            float low = 0f;
            lowHealthActive = false;

            if (health != null && !health.IsDead)
            {
                float current = Mathf.Clamp(health.CurrentHealth, 0f, maxHealth);
                float fraction = maxHealth > 0f ? current / maxHealth : 0f;
                if (fraction > 0f && fraction <= CriticalFraction)
                {
                    lowHealthActive = true;
                    lowPulse = Mathf.Repeat(lowPulse + dt * (Mathf.PI * 2f / LowHealthPulseSeconds), Mathf.PI * 2f);
                    low = LowHealthBase + LowHealthPulse * (.5f + .5f * Mathf.Sin(lowPulse));
                }
                else
                {
                    lowPulse = 0f;
                }
            }

            // Max, not sum: a hit during the warning still spikes, without doubling the overlay.
            Apply(Mathf.Clamp01(Mathf.Max(hit, low)));
        }

        // 0 -> 1 -> 0 envelope: quick rise, short hold, smooth fade-out.
        private float Envelope(float t)
        {
            if (t < RiseSeconds) return Mathf.SmoothStep(0f, 1f, t / RiseSeconds);
            if (t < RiseSeconds + HoldSeconds) return 1f;
            float fade = Mathf.Max(.01f, fadeSeconds);
            return Mathf.SmoothStep(0f, 1f, 1f - Mathf.Clamp01((t - RiseSeconds - HoldSeconds) / fade));
        }

        private void Apply(float alpha)
        {
            if (image == null) return;
            // Graphic.SetColor only dirties the mesh when the value actually changes, so this is free.
            image.color = new Color(VignetteColor.r, VignetteColor.g, VignetteColor.b, alpha);
        }

        // ------------------------------------------------------------------ health events

        // PlayerHealth raises this for damage, healing and death; direction of change tells them apart.
        private void OnHealthChanged(float value, float maximum)
        {
            if (maximum > 0f) maxHealth = maximum;
            float previous = lastHealth;
            lastHealth = value;

            if (health != null && health.IsDead) return;
            if (previous < 0f || value >= previous) return; // heal or first sample: no hit feedback

            float lost = previous - value;
            if (lost <= 0f) return;
            TriggerDamage(lost);
        }

        private void TriggerDamage(float lost)
        {
            float fraction = Mathf.Clamp01(lost / maxHealth);
            float strength = Mathf.Clamp01(BaseStrength + StrengthPerHealthFraction * fraction);
            float fade = Mathf.Lerp(MinFadeSeconds, MaxFadeSeconds, fraction);

            // Keep whatever is currently on screen so a repeat hit never dims the effect.
            float visible = peak * Envelope(phase);
            peak = Mathf.Max(strength, visible);
            phase = 0f;
            fadeSeconds = fade;
        }

        private void OnDied()
        {
            // Don't snap: let the current vignette fall away quickly, then hand the screen to the death overlay.
            lowHealthActive = false;
            lowPulse = 0f;
            phase = RiseSeconds + HoldSeconds;
            fadeSeconds = .3f;
        }

        // ------------------------------------------------------------------ build

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("DamageVignetteCanvas", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.layer = 5;
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;
            canvas.pixelPerfect = false;

            var overlay = new GameObject("DamageVignette", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(canvasObject.transform, false);
            overlay.layer = 5;
            var rect = overlay.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            sprite = BuildSprite();
            image = overlay.GetComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.raycastTarget = false;
            image.color = new Color(VignetteColor.r, VignetteColor.g, VignetteColor.b, 0f);
        }

        // Soft rounded-rectangle gradient: transparent core, crimson rim, no hard edge anywhere.
        private Sprite BuildSprite()
        {
            int n = TextureSize;
            texture = new Texture2D(n, n, TextureFormat.RGBA32, false, true)
            {
                name = "DamageVignette_Gradient",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                float v = (y + .5f) / n * 2f - 1f;
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n * 2f - 1f;
                    // Smooth p-norm distance: keeps the centre clear and pushes the weight to the edges
                    // and corners, so the crosshair and the weapon stay readable.
                    float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 3f) + Mathf.Pow(Mathf.Abs(v), 3f), 1f / 3f);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ClearRadius, EdgeRadius, d)) * SpriteStrength;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f);
                    pixels[y * n + x] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, n, n), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }
    }
}
