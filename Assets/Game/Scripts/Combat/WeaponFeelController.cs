using JuegoTI.Game;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoTI.Combat
{
    /// <summary>
    /// Procedural first-person weapon presentation layered onto WeaponRoot:
    /// recoil kick and elastic recovery, mouse/stick sway, walk/sprint bob, mathematically aligned
    /// holographic reflex ADS and tactile reload animation. Purely visual — never alters hitscan physics.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(25)]
    public sealed class WeaponFeelController : MonoBehaviour
    {
        private const float SightCenterY = 0.122f;
        private const float SightCenterZ = -0.048f;

        // Mathematically aligns the 3D holographic dot at (0, SightCenterY, SightCenterZ) onto the exact camera ray (0, 0, +Z).
        private static readonly Vector3 AdsLocalPos = new Vector3(0.0f, -SightCenterY, 0.275f);

        private Transform weaponRoot;
        private Transform rifleRoot;
        private HitscanWeapon weapon;
        private FpsPlayerController playerController;
        private PlayerHealth health;

        private Vector3 baseLocalPos;
        private Quaternion baseLocalRot;
        private bool capturedBase;
        private bool opticChecked;

        private float bobPhase;
        private Vector3 swayOffset;
        private Vector3 swayEuler;
        private float recoilBack;
        private float recoilPitch;
        private float recoilRoll;
        private float reloadCompletePop;

        private Material runtimeFrameMat;
        private Material runtimeGlassMat;
        private Material runtimeReticleMat;

        private void Awake()
        {
            weapon = GetComponent<HitscanWeapon>();
            playerController = GetComponent<FpsPlayerController>();
            health = GetComponent<PlayerHealth>();
            ResolveWeaponRoot();
        }

        private void OnEnable()
        {
            if (weapon == null) weapon = GetComponent<HitscanWeapon>();
            if (weapon != null)
            {
                weapon.ShotFired -= OnShotFired;
                weapon.ShotFired += OnShotFired;
                weapon.ReloadCompleted -= OnReloadCompleted;
                weapon.ReloadCompleted += OnReloadCompleted;
            }
        }

        private void OnDisable()
        {
            if (weapon != null)
            {
                weapon.ShotFired -= OnShotFired;
                weapon.ReloadCompleted -= OnReloadCompleted;
            }
        }

        private void OnDestroy()
        {
            if (runtimeFrameMat != null) Destroy(runtimeFrameMat);
            if (runtimeGlassMat != null) Destroy(runtimeGlassMat);
            if (runtimeReticleMat != null) Destroy(runtimeReticleMat);
        }

        private void ResolveWeaponRoot()
        {
            if (weaponRoot != null) return;
            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "WeaponRoot")
                {
                    weaponRoot = children[i];
                    rifleRoot = weaponRoot.Find("RiflePlaceholder");
                    baseLocalPos = weaponRoot.localPosition;
                    baseLocalRot = weaponRoot.localRotation;
                    capturedBase = true;
                    break;
                }
            }
            EnsureOpenReflexOptic();
        }

        /// <summary>
        /// Runtime safety net: if Player.prefab still has the legacy solid closed-tube optic,
        /// swap it on the fly for the open holographic reflex sight so ADS is never blocked.
        /// </summary>
        private void EnsureOpenReflexOptic()
        {
            if (opticChecked || rifleRoot == null) return;
            opticChecked = true;

            if (rifleRoot.Find("OpticReticle") != null) return; // Already upgraded in prefab!

            Transform oldOptic = rifleRoot.Find("Optic");
            Transform oldLens = rifleRoot.Find("OpticLens");
            Transform oldFront = rifleRoot.Find("FrontSight");
            if (oldOptic != null) oldOptic.gameObject.SetActive(false);
            if (oldLens != null) oldLens.gameObject.SetActive(false);
            if (oldFront != null) oldFront.gameObject.SetActive(false);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? lit;

            runtimeFrameMat = new Material(lit) { name = "HoloFrame_RUNTIME", hideFlags = HideFlags.DontSave };
            if (runtimeFrameMat.HasProperty("_BaseColor")) runtimeFrameMat.SetColor("_BaseColor", new Color(.22f, .24f, .27f, 1f));
            if (runtimeFrameMat.HasProperty("_Smoothness")) runtimeFrameMat.SetFloat("_Smoothness", .48f);
            if (runtimeFrameMat.HasProperty("_Metallic")) runtimeFrameMat.SetFloat("_Metallic", .12f);

            runtimeGlassMat = new Material(lit) { name = "HoloGlass_RUNTIME", hideFlags = HideFlags.DontSave };
            if (runtimeGlassMat.HasProperty("_BaseColor")) runtimeGlassMat.SetColor("_BaseColor", new Color(.22f, .72f, .88f, .085f));
            if (runtimeGlassMat.HasProperty("_Surface")) runtimeGlassMat.SetFloat("_Surface", 1f);
            if (runtimeGlassMat.HasProperty("_SrcBlend")) runtimeGlassMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (runtimeGlassMat.HasProperty("_DstBlend")) runtimeGlassMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (runtimeGlassMat.HasProperty("_ZWrite")) runtimeGlassMat.SetFloat("_ZWrite", 0f);
            runtimeGlassMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            runtimeGlassMat.renderQueue = (int)RenderQueue.Transparent;

            runtimeReticleMat = new Material(unlit) { name = "HoloReticle_RUNTIME", hideFlags = HideFlags.DontSave };
            if (runtimeReticleMat.HasProperty("_BaseColor")) runtimeReticleMat.SetColor("_BaseColor", new Color(1f, .34f, .16f, .96f));
            if (runtimeReticleMat.HasProperty("_Surface")) runtimeReticleMat.SetFloat("_Surface", 1f);
            if (runtimeReticleMat.HasProperty("_SrcBlend")) runtimeReticleMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (runtimeReticleMat.HasProperty("_DstBlend")) runtimeReticleMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (runtimeReticleMat.HasProperty("_ZWrite")) runtimeReticleMat.SetFloat("_ZWrite", 0f);
            runtimeReticleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            runtimeReticleMat.renderQueue = (int)RenderQueue.Transparent + 5;

            var host = new GameObject("OpenReflexSight_RUNTIME");
            host.layer = rifleRoot.gameObject.layer;
            host.transform.SetParent(rifleRoot, false);

            // Slim open hood around 5.4 cm x 4.7 cm clear window centered at (0, SightCenterY, SightCenterZ)
            BuildPart(host.transform, "Base", new Vector3(0f, .086f, SightCenterZ), new Vector3(.044f, .013f, .072f), runtimeFrameMat);
            BuildPart(host.transform, "Deck", new Vector3(0f, .094f, SightCenterZ), new Vector3(.052f, .0055f, .060f), runtimeFrameMat);
            BuildPart(host.transform, "WallL", new Vector3(-.0295f, .1215f, SightCenterZ), new Vector3(.0046f, .048f, .044f), runtimeFrameMat);
            BuildPart(host.transform, "WallR", new Vector3(.0295f, .1215f, SightCenterZ), new Vector3(.0046f, .048f, .044f), runtimeFrameMat);
            BuildPart(host.transform, "ArchTop", new Vector3(0f, .1475f, SightCenterZ), new Vector3(.0636f, .0044f, .042f), runtimeFrameMat);

            // Clear reflex glass
            BuildPart(host.transform, "Lens", new Vector3(0f, SightCenterY, SightCenterZ), new Vector3(.054f, .046f, .001f), runtimeGlassMat);

            // Glowing center holographic dot + open-top side/bottom ticks
            float rz = SightCenterZ + .002f;
            BuildPart(host.transform, "Dot", new Vector3(0f, SightCenterY, rz), new Vector3(.0020f, .0020f, .0006f), runtimeReticleMat);
            BuildPart(host.transform, "TickL", new Vector3(-.0090f, SightCenterY, rz), new Vector3(.0048f, .0009f, .0005f), runtimeReticleMat);
            BuildPart(host.transform, "TickR", new Vector3(.0090f, SightCenterY, rz), new Vector3(.0048f, .0009f, .0005f), runtimeReticleMat);
            BuildPart(host.transform, "TickB", new Vector3(0f, SightCenterY - .0090f, rz), new Vector3(.0009f, .0048f, .0005f), runtimeReticleMat);
        }

        private static void BuildPart(Transform parent, string partName, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = partName;
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void OnShotFired(double time)
        {
            float aimFactor = playerController != null ? Mathf.Lerp(1f, 0.36f, playerController.AimBlend) : 1f;
            recoilBack = Mathf.Min(0.075f, recoilBack + 0.038f * aimFactor);
            recoilPitch = Mathf.Min(10f, recoilPitch + 4.4f * aimFactor);
            recoilRoll = Mathf.Clamp(recoilRoll + Random.Range(-2.0f, 2.0f) * aimFactor, -4.5f, 4.5f);
        }

        private void OnReloadCompleted()
        {
            reloadCompletePop = 1f;
        }

        private void LateUpdate()
        {
            if (GamePauseState.IsPaused) return;
            if (!capturedBase)
            {
                ResolveWeaponRoot();
                if (!capturedBase) return;
            }

            if (health != null && health.IsDead) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float aim = playerController != null ? playerController.AimBlend : 0f;
            bool reloading = weapon != null && weapon.IsReloading;
            float effectiveAim = reloading ? 0f : aim;

            // 1. Elastic recoil recovery
            float recoilDecay = 1f - Mathf.Exp(-20f * dt);
            recoilBack = Mathf.Lerp(recoilBack, 0f, recoilDecay);
            recoilPitch = Mathf.Lerp(recoilPitch, 0f, recoilDecay);
            recoilRoll = Mathf.Lerp(recoilRoll, 0f, 1f - Mathf.Exp(-16f * dt));
            reloadCompletePop = Mathf.MoveTowards(reloadCompletePop, 0f, dt * 4.5f);

            // 2. Look inertia / sway (razor steady while ADS)
            Vector2 look = playerController != null ? playerController.LastLookApplied : Vector2.zero;
            float swayScale = Mathf.Lerp(1f, 0.14f, effectiveAim);
            Vector3 targetSwayPos = new Vector3(
                Mathf.Clamp(-look.x * 0.0045f, -0.024f, 0.024f),
                Mathf.Clamp(-look.y * 0.0038f, -0.018f, 0.018f),
                0f) * swayScale;
            Vector3 targetSwayEuler = new Vector3(
                Mathf.Clamp(look.y * 0.60f, -3.2f, 3.2f),
                Mathf.Clamp(-look.x * 0.70f, -4.2f, 4.2f),
                Mathf.Clamp(-look.x * 1.0f, -4.5f, 4.5f)) * swayScale;

            float swayLerp = 1f - Mathf.Exp(-12f * dt);
            swayOffset = Vector3.Lerp(swayOffset, targetSwayPos, swayLerp);
            swayEuler = Vector3.Lerp(swayEuler, targetSwayEuler, swayLerp);

            // 3. Locomotion bob (figure-8) + sprint cant
            float speed = playerController != null ? playerController.HorizontalSpeed : 0f;
            bool grounded = playerController == null || playerController.IsGrounded;
            bool sprinting = playerController != null && playerController.IsSprinting && !reloading;
            bool dashing = playerController != null && playerController.IsDashing;

            float moveFactor = grounded ? Mathf.Clamp01(speed / 6.5f) : 0f;
            float bobRate = sprinting ? 11.5f : 7.8f;
            bobPhase += dt * (moveFactor > 0.05f ? bobRate : 1.6f);
            if (bobPhase > Mathf.PI * 200f) bobPhase -= Mathf.PI * 200f;

            float bobAmp = Mathf.Lerp(1f, 0.10f, effectiveAim);
            float idleBreath = Mathf.Sin(Time.time * 1.9f) * 0.0022f * bobAmp;
            Vector3 bobPos = new Vector3(
                Mathf.Cos(bobPhase) * 0.011f * moveFactor * bobAmp,
                Mathf.Abs(Mathf.Sin(bobPhase)) * -0.012f * moveFactor * bobAmp + idleBreath,
                0f);

            Vector3 sprintEuler = sprinting
                ? new Vector3(6.5f, -13f, 8f)
                : (dashing ? new Vector3(4f, -8f, 14f) : Vector3.zero);
            Vector3 sprintPos = sprinting ? new Vector3(-0.03f, -0.025f, -0.02f) : Vector3.zero;

            // 4. Reload animation curve
            Vector3 reloadPos = Vector3.zero;
            Vector3 reloadEuler = Vector3.zero;
            if (reloading && weapon != null)
            {
                float p = weapon.ReloadProgress;
                float envelope = Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);
                float magBeat = Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI * 2f) * 0.015f;
                reloadPos = new Vector3(-0.045f * envelope, -0.095f * envelope + magBeat, -0.04f * envelope);
                reloadEuler = new Vector3(24f * envelope, -18f * envelope, 34f * envelope);
            }
            else if (reloadCompletePop > 0.001f)
            {
                float pop = Mathf.Sin(reloadCompletePop * Mathf.PI);
                reloadPos = new Vector3(0f, 0.016f * pop, 0.012f * pop);
                reloadEuler = new Vector3(-4f * pop, 0f, 0f);
            }

            // 5. Compose final local transform smoothly (eased ADS blend for snappy feel)
            float easedAim = Mathf.SmoothStep(0f, 1f, effectiveAim);
            Vector3 anchorPos = Vector3.Lerp(baseLocalPos, AdsLocalPos, easedAim);
            Vector3 recoilPos = new Vector3(0f, recoilBack * 0.12f, -recoilBack);
            Vector3 recoilRot = new Vector3(-recoilPitch, 0f, recoilRoll);

            weaponRoot.localPosition = anchorPos + swayOffset + bobPos + sprintPos + reloadPos + recoilPos;
            weaponRoot.localRotation = baseLocalRot * Quaternion.Euler(swayEuler + sprintEuler + reloadEuler + recoilRot);
        }
    }
}
