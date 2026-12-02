using System;
using System.Collections.Generic;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoTI.Game
{
    /// <summary>
    /// Self-constructing 3D tactical medkit pickup dropped during combat.
    /// Restores player health on trigger contact, refuses collection when already at full health,
    /// and registers itself in an O(active) list so the tactical radar can render it without scene searches.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HealthPickup : MonoBehaviour
    {
        private static readonly List<HealthPickup> activeList = new List<HealthPickup>(8);
        public static IReadOnlyList<HealthPickup> ActivePickups => activeList;
        public static event Action<int> AnyCollected;

        private float healAmount = 25f;
        private Transform visual;
        private Vector3 visualOrigin;
        private bool collected;
        private float lifetime = 45f;
        private Material caseMat;
        private Material glowMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            activeList.Clear();
            AnyCollected = null;
        }

        public static HealthPickup Spawn(Vector3 worldPosition, float baseHealAmount = 25f)
        {
            var go = new GameObject("HealthPickup_RUNTIME");
            go.transform.position = worldPosition + Vector3.up * 0.42f;
            go.layer = LayerMask.NameToLayer("Ignore Raycast");

            var trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.85f;

            var pickup = go.AddComponent<HealthPickup>();
            pickup.healAmount = Mathf.Max(5f, baseHealAmount);
            pickup.BuildVisual();
            return pickup;
        }

        private void OnEnable()
        {
            if (!activeList.Contains(this)) activeList.Add(this);
        }

        private void OnDisable()
        {
            activeList.Remove(this);
        }

        private void OnDestroy()
        {
            activeList.Remove(this);
            if (caseMat != null) Destroy(caseMat);
            if (glowMat != null) Destroy(glowMat);
        }

        private void Update()
        {
            if (collected) return;
            lifetime -= Time.deltaTime;
            if (lifetime <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            if (visual == null) return;
            float dt = Time.unscaledDeltaTime;
            visual.Rotate(0f, 68f * dt, 0f, Space.Self);
            float bob = Mathf.Sin(Time.unscaledTime * 2.8f) * 0.085f;
            visual.localPosition = visualOrigin + Vector3.up * bob;
        }

        private void OnTriggerEnter(Collider other) { TryCollect(other); }
        private void OnTriggerStay(Collider other) { TryCollect(other); }

        private void TryCollect(Collider other)
        {
            if (collected || other == null) return;
            PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
            if (health == null || health.IsDead) return;
            if (health.CurrentHealth >= health.MaxHealth - 0.01f) return;

            float amount = Mathf.Round(healAmount * GameSettings.HealthPickupBonusMultiplier);
            float before = health.CurrentHealth;
            health.Heal(amount);
            int healed = Mathf.Max(1, Mathf.RoundToInt(health.CurrentHealth - before));

            collected = true;
            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = false;

            Debug.Log($"[Health] Collected medkit (+{healed} HP); health {health.CurrentHealth:F0}/{health.MaxHealth:F0}.", this);
            AnyCollected?.Invoke(healed);
            Destroy(gameObject);
        }

        private void BuildVisual()
        {
            var root = new GameObject("Visual");
            root.transform.SetParent(transform, false);
            visual = root.transform;
            visualOrigin = Vector3.zero;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");

            caseMat = new Material(lit) { name = "MedkitCase_RUNTIME", hideFlags = HideFlags.DontSave };
            if (caseMat.HasProperty("_BaseColor")) caseMat.SetColor("_BaseColor", new Color(0.11f, 0.14f, 0.17f, 1f));
            if (caseMat.HasProperty("_Metallic")) caseMat.SetFloat("_Metallic", 0.35f);
            if (caseMat.HasProperty("_Smoothness")) caseMat.SetFloat("_Smoothness", 0.55f);

            glowMat = new Material(lit) { name = "MedkitCross_RUNTIME", hideFlags = HideFlags.DontSave };
            Color green = new Color(0.24f, 0.95f, 0.48f, 1f);
            if (glowMat.HasProperty("_BaseColor")) glowMat.SetColor("_BaseColor", green);
            if (glowMat.HasProperty("_EmissionColor"))
            {
                glowMat.EnableKeyword("_EMISSION");
                glowMat.SetColor("_EmissionColor", green * 2.2f);
            }

            // Compact armored medkit body
            CreateBox("Body", root.transform, Vector3.zero, new Vector3(0.42f, 0.28f, 0.26f), caseMat);
            // Glowing emerald cross on front & back
            CreateBox("CrossH_F", root.transform, new Vector3(0f, 0f, 0.138f), new Vector3(0.22f, 0.065f, 0.018f), glowMat);
            CreateBox("CrossV_F", root.transform, new Vector3(0f, 0f, 0.138f), new Vector3(0.065f, 0.20f, 0.018f), glowMat);
            CreateBox("CrossH_B", root.transform, new Vector3(0f, 0f, -0.138f), new Vector3(0.22f, 0.065f, 0.018f), glowMat);
            CreateBox("CrossV_B", root.transform, new Vector3(0f, 0f, -0.138f), new Vector3(0.065f, 0.20f, 0.018f), glowMat);
            // Top carry handle
            CreateBox("Handle", root.transform, new Vector3(0f, 0.165f, 0f), new Vector3(0.18f, 0.035f, 0.05f), glowMat);
        }

        private static void CreateBox(string partName, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = partName;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            go.layer = LayerMask.NameToLayer("Ignore Raycast");
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}
