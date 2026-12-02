using System.Collections.Generic;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Portal;
using UnityEngine;
using UnityEngine.UI;

namespace JuegoTI.UI
{
    /// <summary>
    /// Compact circular tactical radar (top-left under PortalPanel).
    /// Displays real-time player-relative positions of enemies (red), active boss (pulsing crimson),
    /// unlocked portal (cyan beacon), medkits (emerald), and ammo pickups (amber) with zero per-frame allocations.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(105)]
    public sealed class TacticalRadarHud : MonoBehaviour
    {
        private const float RadarDiameter = 144f;
        private const float RadarRadius = 64f;
        private const float WorldRange = 28f;
        private const int MaxBlips = 28;

        private PlayerHealth playerHealth;
        private Transform playerTransform;
        private LevelPortal portal;
        private AmmoPickupSpawner ammoSpawner;

        private GameObject radarRoot;
        private RectTransform sweepLine;
        private Image[] blips;
        private RectTransform[] blipRects;
        private float sweepAngle;

        private void Start()
        {
            playerHealth = GetComponent<PlayerHealth>();
            playerTransform = transform;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (portal == null) portal = root.GetComponentInChildren<LevelPortal>(true);
                if (ammoSpawner == null) ammoSpawner = root.GetComponentInChildren<AmmoPickupSpawner>(true);
            }
            BuildRadar();
        }

        private void BuildRadar()
        {
            Canvas canvas = TacticalUiFactory.CreateOverlayCanvas("TacticalRadarCanvas", transform, 21, false);
            RectTransform root = canvas.GetComponent<RectTransform>();

            var container = new GameObject("RadarContainer", typeof(RectTransform));
            container.layer = 5;
            container.transform.SetParent(root, false);
            var cRt = container.GetComponent<RectTransform>();
            cRt.anchorMin = cRt.anchorMax = cRt.pivot = new Vector2(0f, 1f);
            cRt.anchoredPosition = new Vector2(24f, -172f);
            cRt.sizeDelta = new Vector2(RadarDiameter, RadarDiameter);
            radarRoot = container;

            // Circular dark backdrop
            var bgGo = new GameObject("RadarBg", typeof(RectTransform), typeof(Image));
            bgGo.layer = 5;
            bgGo.transform.SetParent(cRt, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = TacticalUiFactory.GetCircleSprite();
            bgImg.color = new Color(0.02f, 0.03f, 0.045f, 0.84f);
            bgImg.raycastTarget = false;

            // Outer ring + inner ring
            CreateRing("OuterRing", cRt, RadarDiameter, new Color(1f, 0.56f, 0.22f, 0.45f));
            CreateRing("InnerRing", cRt, RadarDiameter * 0.52f, new Color(1f, 1f, 1f, 0.10f));

            // Cross lines
            TacticalUiFactory.CreatePanel("AxisH", cRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(RadarDiameter - 12f, 1f), new Color(1f, 1f, 1f, 0.08f));
            TacticalUiFactory.CreatePanel("AxisV", cRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, RadarDiameter - 12f), new Color(1f, 1f, 1f, 0.08f));

            // Rotating subtle sweep arm
            sweepLine = TacticalUiFactory.CreatePanel("Sweep", cRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0f), Vector2.zero, new Vector2(2f, RadarRadius), new Color(0.32f, 0.86f, 0.98f, 0.26f));

            // Forward FOV wedge indicators (two subtle lines at ±30°)
            RectTransform fovL = TacticalUiFactory.CreatePanel("FovL", cRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1.2f, RadarRadius * 0.85f), new Color(1f, 1f, 1f, 0.14f));
            fovL.localRotation = Quaternion.Euler(0f, 0f, 30f);
            RectTransform fovR = TacticalUiFactory.CreatePanel("FovR", cRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1.2f, RadarRadius * 0.85f), new Color(1f, 1f, 1f, 0.14f));
            fovR.localRotation = Quaternion.Euler(0f, 0f, -30f);

            // Blip pool
            blips = new Image[MaxBlips];
            blipRects = new RectTransform[MaxBlips];
            Sprite dot = TacticalUiFactory.GetCircleSprite();
            for (int i = 0; i < MaxBlips; i++)
            {
                var b = new GameObject($"Blip_{i}", typeof(RectTransform), typeof(Image));
                b.layer = 5;
                b.transform.SetParent(cRt, false);
                var rt = b.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(7f, 7f);
                var img = b.GetComponent<Image>();
                img.sprite = dot;
                img.raycastTarget = false;
                b.SetActive(false);
                blips[i] = img;
                blipRects[i] = rt;
            }

            // Player center marker
            var centerGo = new GameObject("PlayerDot", typeof(RectTransform), typeof(Image));
            centerGo.layer = 5;
            centerGo.transform.SetParent(cRt, false);
            var pRt = centerGo.GetComponent<RectTransform>();
            pRt.anchorMin = pRt.anchorMax = pRt.pivot = new Vector2(0.5f, 0.5f);
            pRt.sizeDelta = new Vector2(8f, 8f);
            var pImg = centerGo.GetComponent<Image>();
            pImg.sprite = dot;
            pImg.color = Color.white;
            pImg.raycastTarget = false;

            Text tag = TacticalUiFactory.CreateLabel("RadarTag", cRt, "RADAR", 10, TacticalUiFactory.TextMuted, TextAnchor.MiddleCenter, FontStyle.Bold);
            tag.rectTransform.anchorMin = tag.rectTransform.anchorMax = tag.rectTransform.pivot = new Vector2(0.5f, 0f);
            tag.rectTransform.anchoredPosition = new Vector2(0f, -12f);
            tag.rectTransform.sizeDelta = new Vector2(80f, 14f);
        }

        private static void CreateRing(string name, RectTransform parent, float diameter, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(diameter, diameter);
            var img = go.GetComponent<Image>();
            img.sprite = TacticalUiFactory.GetRingSprite();
            img.color = color;
            img.raycastTarget = false;
        }

        private void Update()
        {
            if (radarRoot == null || playerTransform == null) return;
            bool visible = (playerHealth == null || !playerHealth.IsDead) && !GamePauseState.IsPaused;
            if (radarRoot.activeSelf != visible) radarRoot.SetActive(visible);
            if (!visible) return;

            sweepAngle = Mathf.Repeat(sweepAngle - Time.unscaledDeltaTime * 75f, 360f);
            if (sweepLine != null) sweepLine.localRotation = Quaternion.Euler(0f, 0f, sweepAngle);

            int used = 0;

            // 1. Unlocked portal beacon (clamped to rim so player always sees direction)
            if (portal != null && portal.IsUnlocked && !portal.HasConsumedEntry && used < MaxBlips)
            {
                float pulse = 1f + 0.28f * Mathf.Sin(Time.unscaledTime * 6f);
                PlaceBlip(ref used, portal.transform.position, TacticalUiFactory.AccentCyan, 11f * pulse, clampToRim: true);
            }

            // 2. Health pickups (emerald green)
            IReadOnlyList<HealthPickup> medkits = HealthPickup.ActivePickups;
            for (int i = 0; i < medkits.Count && used < MaxBlips; i++)
            {
                if (medkits[i] == null) continue;
                PlaceBlip(ref used, medkits[i].transform.position, TacticalUiFactory.AccentGreen, 6.5f, clampToRim: false);
            }

            // 3. Ammo pickups (amber)
            if (ammoSpawner != null)
            {
                IReadOnlyList<AmmoPickup> ammos = ammoSpawner.ActivePickups;
                for (int i = 0; i < ammos.Count && used < MaxBlips; i++)
                {
                    if (ammos[i] == null || ammos[i].IsCollected) continue;
                    PlaceBlip(ref used, ammos[i].transform.position, TacticalUiFactory.AccentAmber, 6f, clampToRim: false);
                }
            }

            // 4. Active enemies + Boss
            IReadOnlyList<EnemyController> enemies = EnemyController.Active;
            for (int i = 0; i < enemies.Count && used < MaxBlips; i++)
            {
                EnemyController enemy = enemies[i];
                if (enemy == null || enemy.State == EnemyState.Dead) continue;
                if (enemy.gameObject.scene != gameObject.scene) continue;
                bool isBoss = enemy.GetComponent<EnemyBoss>() != null;
                float size = isBoss ? 11.5f + 2f * Mathf.Sin(Time.unscaledTime * 7f) : 7.5f;
                Color col = isBoss ? new Color(1f, 0.22f, 0.34f, 1f) : new Color(0.98f, 0.32f, 0.26f, 0.96f);
                PlaceBlip(ref used, enemy.transform.position, col, size, clampToRim: true);
            }

            for (int i = used; i < MaxBlips; i++)
            {
                if (blips[i].gameObject.activeSelf) blips[i].gameObject.SetActive(false);
            }
        }

        private void PlaceBlip(ref int index, Vector3 worldPos, Color color, float size, bool clampToRim)
        {
            Vector3 delta = worldPos - playerTransform.position;
            delta.y = 0f;

            // Rotate world offset into player-local frame (up on radar = player forward)
            Vector3 forward = playerTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);

            float localX = Vector3.Dot(delta, right);
            float localY = Vector3.Dot(delta, forward);

            Vector2 radarPos = new Vector2(localX, localY) * (RadarRadius / WorldRange);
            float maxR = RadarRadius - 5f;
            float mag = radarPos.magnitude;
            if (mag > maxR)
            {
                if (!clampToRim) return;
                radarPos = radarPos * (maxR / mag);
            }

            Image img = blips[index];
            RectTransform rt = blipRects[index];
            rt.anchoredPosition = radarPos;
            rt.sizeDelta = new Vector2(size, size);
            img.color = color;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            index++;
        }
    }
}
