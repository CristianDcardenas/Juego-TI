using JuegoTI.Audio;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace JuegoTI.UI
{
    /// <summary>
    /// Full presentation Main Menu with a live 3D atmospheric portal diorama, real-time cycling
    /// Day/Night skybox using the game's own DayNightSettings, persistent soundtrack handoff,
    /// level & difficulty selector, live options, controls guide, project overview and Xbox/KB/Mouse UI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");

        private PresentationAssetManifest manifest;
        private Camera menuCamera;
        private Light menuSun;
        private Material runtimeSkybox;
        private Material previousSkybox;
        private AudioSource uiAudio;

        // Live 3D diorama elements
        private Transform dioramaRoot;
        private Transform floatingRing;
        private Light portalLight;
        private double previewClockMinutes = 1035d; // starts near dramatic sunset -> twilight -> night
        private Vector3 camBasePos = new Vector3(-2.6f, 2.35f, -7.8f);
        private Vector3 camLookTarget = new Vector3(1.6f, 1.85f, 1.2f);
        private Vector2 parallaxSmoothed;

        // UI references
        private GameObject rightPanelHost;
        private GameObject levelsPanel;
        private GameObject optionsPanel;
        private GameObject controlsPanel;
        private Button playButton;
        private Text highScoreText;
        private Text difficultySummaryText;
        private Text difficultyDescText;
        private Image[] diffBtnBgs;
        private Text[] diffBtnTexts;
        private bool loadingLevel;

        private void Awake()
        {
            GamePauseState.Reset();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 1f;

            manifest = PresentationAssetManifest.Load();
            TacticalUiFactory.EnsureEventSystem();

            var sfxGo = new GameObject("MenuUiAudio");
            sfxGo.transform.SetParent(transform, false);
            uiAudio = sfxGo.AddComponent<AudioSource>();
            uiAudio.playOnAwake = false;
            uiAudio.spatialBlend = 0f;
            uiAudio.ignoreListenerPause = true;

            EnsureMenuMusic();
            SetupCameraAndLighting();
            BuildDiorama();
            BuildUi();
        }

        private void OnDestroy()
        {
            if (runtimeSkybox != null)
            {
                if (RenderSettings.skybox == runtimeSkybox) RenderSettings.skybox = previousSkybox;
                Destroy(runtimeSkybox);
            }
        }

        private void EnsureMenuMusic()
        {
            if (MusicAudio.Instance != null)
            {
                MusicAudio.Instance.RestoreNormalGain();
                MusicAudio.Instance.SetUserVolume(GameSettings.MusicVolume);
                return;
            }

            AudioClip initialClip = manifest != null
                ? (manifest.MenuTheme != null ? manifest.MenuTheme : manifest.MainSoundtrack)
                : null;
            if (initialClip == null) return;
            var host = new GameObject("Music");
            var music = host.AddComponent<MusicAudio>();
            music.Configure(initialClip, GameSettings.MusicVolume);
        }

        private void SetupCameraAndLighting()
        {
            menuCamera = Camera.main;
            if (menuCamera == null) menuCamera = FindAnyObjectByType<Camera>();
            if (menuCamera == null)
            {
                var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
                camGo.tag = "MainCamera";
                menuCamera = camGo.GetComponent<Camera>();
            }
            menuCamera.fieldOfView = 52f;
            menuCamera.transform.position = camBasePos;
            menuCamera.transform.LookAt(camLookTarget);

            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional) { menuSun = lights[i]; break; }
            }
            if (menuSun == null)
            {
                var sunGo = new GameObject("MenuSun");
                menuSun = sunGo.AddComponent<Light>();
                menuSun.type = LightType.Directional;
            }

            if (manifest != null && manifest.SkyboxTemplate != null)
            {
                previousSkybox = RenderSettings.skybox;
                runtimeSkybox = new Material(manifest.SkyboxTemplate)
                {
                    name = "MainMenuSky_RUNTIME",
                    hideFlags = HideFlags.DontSave
                };
                RenderSettings.skybox = runtimeSkybox;
            }

            ApplyAtmosphere(previewClockMinutes);
        }

        private void BuildDiorama()
        {
            var root = new GameObject("MainMenuDiorama_RUNTIME");
            dioramaRoot = root.transform;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");

            Material stoneMat = manifest != null && manifest.RuinsStone != null ? manifest.RuinsStone : MakeFallbackMat(lit, new Color(0.18f, 0.20f, 0.24f), Color.black);
            Material groundMat = manifest != null && manifest.RuinsGround != null ? manifest.RuinsGround : MakeFallbackMat(lit, new Color(0.10f, 0.12f, 0.14f), Color.black);
            Material runeMat = manifest != null && manifest.PortalRune != null ? manifest.PortalRune : MakeFallbackMat(lit, new Color(0.18f, 0.65f, 0.85f), new Color(0.25f, 0.85f, 1f) * 2.0f);
            Material cyanMat = manifest != null && manifest.CorruptionCyan != null ? manifest.CorruptionCyan : MakeFallbackMat(lit, new Color(0.15f, 0.85f, 0.95f), new Color(0.2f, 0.9f, 1f) * 2.5f);

            // Ground plane
            MakePrimitive("Ground", PrimitiveType.Plane, dioramaRoot, new Vector3(1.5f, 0f, 2f), Vector3.zero, new Vector3(8f, 1f, 8f), groundMat);

            // Stepped circular altar dais positioned slightly right of center so left menu stays crisp
            Vector3 altarCenter = new Vector3(2.5f, 0f, 1.8f);
            MakePrimitive("DaisBase", PrimitiveType.Cylinder, dioramaRoot, altarCenter + new Vector3(0f, 0.12f, 0f), Vector3.zero, new Vector3(7.4f, 0.12f, 7.4f), stoneMat);
            MakePrimitive("DaisTop", PrimitiveType.Cylinder, dioramaRoot, altarCenter + new Vector3(0f, 0.28f, 0f), Vector3.zero, new Vector3(5.6f, 0.10f, 5.6f), stoneMat);
            MakePrimitive("RuneRing", PrimitiveType.Cylinder, dioramaRoot, altarCenter + new Vector3(0f, 0.39f, 0f), Vector3.zero, new Vector3(4.3f, 0.02f, 4.3f), runeMat);

            // Ancient portal monolith frame
            Vector3 portalCenter = altarCenter + new Vector3(0f, 2.35f, 0.4f);
            Quaternion portalRot = Quaternion.Euler(0f, -22f, 0f);
            var portalAnchor = new GameObject("MenuPortal");
            portalAnchor.transform.SetParent(dioramaRoot, false);
            portalAnchor.transform.position = portalCenter;
            portalAnchor.transform.rotation = portalRot;

            MakePrimitive("PillarL", PrimitiveType.Cube, portalAnchor.transform, new Vector3(-1.55f, -0.25f, 0f), Vector3.zero, new Vector3(0.55f, 4.2f, 0.72f), stoneMat);
            MakePrimitive("PillarR", PrimitiveType.Cube, portalAnchor.transform, new Vector3(1.55f, -0.25f, 0f), Vector3.zero, new Vector3(0.55f, 4.2f, 0.72f), stoneMat);
            MakePrimitive("Lintel", PrimitiveType.Cube, portalAnchor.transform, new Vector3(0f, 1.98f, 0f), Vector3.zero, new Vector3(4.15f, 0.62f, 0.85f), stoneMat);
            MakePrimitive("CapRune", PrimitiveType.Cube, portalAnchor.transform, new Vector3(0f, 2.36f, 0f), Vector3.zero, new Vector3(2.4f, 0.16f, 0.42f), cyanMat);
            MakePrimitive("RuneStripL", PrimitiveType.Cube, portalAnchor.transform, new Vector3(-1.26f, -0.15f, -0.34f), Vector3.zero, new Vector3(0.10f, 3.4f, 0.08f), cyanMat);
            MakePrimitive("RuneStripR", PrimitiveType.Cube, portalAnchor.transform, new Vector3(1.26f, -0.15f, -0.34f), Vector3.zero, new Vector3(0.10f, 3.4f, 0.08f), cyanMat);

            // Vortex energy layers inside the portal archway
            BuildPortalVortexQuad("VortexBg", portalAnchor.transform, new Vector3(0f, -0.12f, 0.08f), new Vector3(2.6f, 3.65f, 1f),
                manifest != null ? manifest.PortalVortexBackground : null, cyanMat);
            BuildPortalVortexQuad("VortexSpiral", portalAnchor.transform, new Vector3(0f, -0.12f, 0.02f), new Vector3(2.55f, 3.55f, 1f),
                manifest != null ? manifest.PortalVortexSpiral : null, null);
            BuildPortalVortexQuad("VortexCore", portalAnchor.transform, new Vector3(0f, -0.12f, -0.04f), new Vector3(2.35f, 3.30f, 1f),
                manifest != null ? manifest.PortalVortexCore : null, null);

            // Floating rotating runic shards around the portal
            var ringHost = new GameObject("FloatingShards");
            ringHost.transform.SetParent(portalAnchor.transform, false);
            ringHost.transform.localPosition = new Vector3(0f, 0.1f, -0.15f);
            floatingRing = ringHost.transform;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * 2.45f, Mathf.Sin(angle) * 2.15f, Mathf.Sin(angle * 2f) * 0.35f);
                MakePrimitive("Shard_" + i, PrimitiveType.Cube, floatingRing, pos,
                    new Vector3(25f * i, 40f * i, 15f), new Vector3(0.18f, 0.42f, 0.18f), i % 2 == 0 ? cyanMat : runeMat);
            }

            // Surrounding silhouette ruin columns & boulders for depth
            Vector3[] pillarOffsets =
            {
                new Vector3(-3.8f, 1.4f, 5.2f),
                new Vector3(6.8f, 1.8f, 4.6f),
                new Vector3(8.5f, 1.2f, -0.5f),
                new Vector3(-1.2f, 0.9f, 7.6f),
                new Vector3(5.1f, 2.2f, 8.8f)
            };
            float[] heights = { 3.2f, 4.0f, 2.6f, 2.1f, 4.8f };
            for (int i = 0; i < pillarOffsets.Length; i++)
            {
                MakePrimitive("RuinPillar_" + i, PrimitiveType.Cube, dioramaRoot,
                    pillarOffsets[i], new Vector3(0f, i * 28f, (i % 2 == 0 ? 1f : -1f) * 4f),
                    new Vector3(0.85f, heights[i], 0.85f), stoneMat);
            }

            // Portal illumination
            var lightGo = new GameObject("PortalEnergyLight");
            lightGo.transform.SetParent(portalAnchor.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.1f, -1.35f);
            portalLight = lightGo.AddComponent<Light>();
            portalLight.type = LightType.Point;
            portalLight.color = new Color(0.30f, 0.82f, 1f);
            portalLight.range = 14f;
            portalLight.intensity = 4.5f;
            portalLight.shadows = LightShadows.None;

            // Rising atmospheric embers/energy motes
            BuildEmbers(altarCenter + new Vector3(0f, 0.45f, 0f));
        }

        private void BuildPortalVortexQuad(string name, Transform parent, Vector3 localPos, Vector3 scale, Material vortexMat, Material fallback)
        {
            Material mat = vortexMat != null ? vortexMat : fallback;
            if (mat == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetFloat(RevealId, 1f);
            r.SetPropertyBlock(mpb);
        }

        private void BuildEmbers(Vector3 position)
        {
            var go = new GameObject("MenuEmbers");
            go.transform.SetParent(dioramaRoot, false);
            go.transform.position = position;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.62f, 0.25f, 0.85f),
                new Color(0.35f, 0.88f, 1f, 0.85f));
            main.maxParticles = 90;

            var emission = ps.emission;
            emission.rateOverTime = 16f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 4.2f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.45f;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var r = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(shader) { hideFlags = HideFlags.DontSave };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static GameObject MakePrimitive(string name, PrimitiveType type, Transform parent,
            Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            if (mat != null) r.sharedMaterial = mat;
            return go;
        }

        private static Material MakeFallbackMat(Shader shader, Color baseColor, Color emission)
        {
            var m = new Material(shader) { hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (emission.maxColorComponent > 0.01f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
            return m;
        }

        private void ApplyAtmosphere(double absoluteMinutes)
        {
            if (manifest != null && manifest.DayNightSettings != null && manifest.DayNightSettings.IsValid)
            {
                DayNightSettings.VisualState st = manifest.DayNightSettings.Evaluate(absoluteMinutes);
                if (menuSun != null)
                {
                    menuSun.transform.rotation = Quaternion.Euler(st.SunEuler);
                    menuSun.color = st.SunColor;
                    menuSun.intensity = Mathf.Max(0.22f, st.SunIntensity);
                }
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = st.AmbientSky;
                RenderSettings.ambientEquatorColor = st.AmbientEquator;
                RenderSettings.ambientGroundColor = st.AmbientGround;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = st.FogColor;
                RenderSettings.fogDensity = Mathf.Max(0.016f, st.FogDensity * 1.15f);

                if (runtimeSkybox != null)
                {
                    runtimeSkybox.SetColor("_ZenithColor", st.SkyZenith);
                    runtimeSkybox.SetColor("_HorizonColor", st.SkyHorizon);
                    runtimeSkybox.SetColor("_GroundColor", st.AmbientGround);
                    runtimeSkybox.SetFloat("_Exposure", st.SkyExposure);
                    if (menuSun != null) runtimeSkybox.SetVector("_SunDirection", -menuSun.transform.forward);
                    runtimeSkybox.SetColor("_SunColor", st.SunColor * st.SunIntensity);
                }
            }
            else
            {
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(0.08f, 0.09f, 0.16f);
                RenderSettings.fogDensity = 0.025f;
            }
        }

        // =====================================================================
        // UI CONSTRUCTION
        // =====================================================================

        private void BuildUi()
        {
            Canvas canvas = TacticalUiFactory.CreateOverlayCanvas("MainMenuCanvas", transform, 30, true);
            RectTransform root = canvas.GetComponent<RectTransform>();

            // Clean left-side dark panel strip over the live 3D scene
            TacticalUiFactory.CreatePanel("LeftBackdrop", root,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(460f, 0f), new Color(0.012f, 0.016f, 0.025f, 0.78f));
            TacticalUiFactory.CreatePanel("LeftDivider", root,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(460f, 0f), new Vector2(1.5f, 0f), new Color(1f, 0.56f, 0.22f, 0.28f));

            // Minimal high score badge (shown only once the player has recorded a score)
            if (GameSettings.HighScore > 0)
            {
                RectTransform scorePill = TacticalUiFactory.CreatePanel("HighScorePill", root,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-28f, -24f), new Vector2(210f, 32f), TacticalUiFactory.PanelBg);
                TacticalUiFactory.CreatePanel("ScoreAccent", scorePill, new Vector2(1f, 0f), new Vector2(1f, 1f),
                    new Vector2(1f, 0.5f), Vector2.zero, new Vector2(3f, 0f), TacticalUiFactory.AccentGold);
                highScoreText = TacticalUiFactory.CreateLabel("HighScoreText", scorePill,
                    $"RÉCORD  ·  {GameSettings.HighScore:N0}", 13, TacticalUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
                Stretch(highScoreText.rectTransform);
            }

            // Hero Header (Left column)
            TacticalUiFactory.CreatePanel("TitleAccent", root,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(48f, -72f), new Vector2(72f, 4f), TacticalUiFactory.AccentAmber);

            Text title = TacticalUiFactory.CreateLabel("MainTitle", root, "ECLIPSE", 68,
                Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(title.rectTransform, new Vector2(44f, -86f), new Vector2(390f, 80f));

            Text subtitle = TacticalUiFactory.CreateLabel("Subtitle", root, "SOBREVIVE AL ANOCHECER", 14,
                TacticalUiFactory.TextMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(subtitle.rectTransform, new Vector2(48f, -168f), new Vector2(360f, 22f));

            difficultySummaryText = TacticalUiFactory.CreateLabel("DiffBadge", root, string.Empty, 12,
                TacticalUiFactory.AccentAmber, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(difficultySummaryText.rectTransform, new Vector2(48f, -196f), new Vector2(360f, 20f));

            // Main Menu Button Stack
            var stack = new GameObject("MainMenuButtons", typeof(RectTransform), typeof(VerticalLayoutGroup));
            stack.layer = 5;
            stack.transform.SetParent(root, false);
            var sRt = stack.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 1f);
            sRt.anchorMax = new Vector2(0f, 1f);
            sRt.pivot = new Vector2(0f, 1f);
            sRt.anchoredPosition = new Vector2(48f, -252f);
            sRt.sizeDelta = new Vector2(360f, 340f);
            var vlg = stack.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;

            playButton = TacticalUiFactory.CreateTacticalButton("BtnPlay", sRt, "JUGAR",
                new Vector2(352f, 56f), TacticalUiFactory.AccentAmber, () => LaunchLevel(GameSettings.Level01ScenePath), 20, uiAudio);

            TacticalUiFactory.CreateTacticalButton("BtnLevels", sRt, "SELECCIONAR NIVEL",
                new Vector2(352f, 50f), TacticalUiFactory.AccentCyan, () => TogglePanel(levelsPanel), 17, uiAudio);

            TacticalUiFactory.CreateTacticalButton("BtnOptions", sRt, "OPCIONES",
                new Vector2(352f, 50f), TacticalUiFactory.AccentCyan, () => TogglePanel(optionsPanel), 17, uiAudio);

            TacticalUiFactory.CreateTacticalButton("BtnControls", sRt, "CONTROLES",
                new Vector2(352f, 50f), TacticalUiFactory.AccentGreen, () => TogglePanel(controlsPanel), 17, uiAudio);

            TacticalUiFactory.CreateTacticalButton("BtnQuit", sRt, "SALIR",
                new Vector2(352f, 48f), TacticalUiFactory.AccentCrimson, QuitGame, 17, uiAudio);

            // Right-side contextual panel container
            RectTransform host = TacticalUiFactory.CreatePanel("RightPanelHost", root,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-42f, 0f), new Vector2(680f, 530f), TacticalUiFactory.PanelBg, true);
            rightPanelHost = host.gameObject;
            TacticalUiFactory.CreatePanel("RightTopBar", host, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), TacticalUiFactory.AccentCyan);

            BuildLevelsPanel(host);
            BuildOptionsPanel(host);
            BuildControlsPanel(host);

            rightPanelHost.SetActive(false);
            RefreshDifficultyVisuals();

            if (playButton != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(playButton.gameObject);
        }

        private void BuildLevelsPanel(RectTransform parent)
        {
            var go = new GameObject("LevelsPanel", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            Stretch(rt);
            levelsPanel = go;

            Text header = TacticalUiFactory.CreateLabel("Header", rt, "SELECCIONAR NIVEL", 22, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(header.rectTransform, new Vector2(28f, -20f), new Vector2(620f, 32f));

            // Difficulty selector row
            Text diffLabel = TacticalUiFactory.CreateLabel("DiffLbl", rt, "DIFICULTAD:", 13, TacticalUiFactory.TextMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(diffLabel.rectTransform, new Vector2(28f, -66f), new Vector2(120f, 24f));

            diffBtnBgs = new Image[3];
            diffBtnTexts = new Text[3];
            GameDifficulty[] diffs = { GameDifficulty.Easy, GameDifficulty.Normal, GameDifficulty.Hard };
            for (int i = 0; i < 3; i++)
            {
                GameDifficulty d = diffs[i];
                var bGo = new GameObject("Diff_" + d, typeof(RectTransform), typeof(Image), typeof(Button));
                bGo.layer = 5;
                bGo.transform.SetParent(rt, false);
                var bRt = bGo.GetComponent<RectTransform>();
                SetTopLeft(bRt, new Vector2(146f + i * 168f, -62f), new Vector2(156f, 34f));
                diffBtnBgs[i] = bGo.GetComponent<Image>();
                diffBtnTexts[i] = TacticalUiFactory.CreateLabel("Txt", bRt, GameSettings.DifficultyDisplayName(d), 14, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                Stretch(diffBtnTexts[i].rectTransform);

                Button btn = bGo.GetComponent<Button>();
                btn.targetGraphic = diffBtnBgs[i];
                btn.onClick.AddListener(() =>
                {
                    TacticalUiFactory.PlayClick(uiAudio);
                    GameSettings.Difficulty = d;
                    RefreshDifficultyVisuals();
                });
            }

            difficultyDescText = TacticalUiFactory.CreateLabel("DiffDesc", rt, string.Empty, 13, TacticalUiFactory.AccentCyan, TextAnchor.MiddleLeft);
            SetTopLeft(difficultyDescText.rectTransform, new Vector2(28f, -104f), new Vector2(624f, 24f));

            // Level 1 Card
            BuildLevelCard(rt, "NIVEL 1 — BOSQUE MALDITO",
                "Resiste las oleadas en el claro del bosque hasta derrotar al Guardián del Bosque y abrir el portal.",
                new Vector2(28f, -142f), TacticalUiFactory.AccentGreen,
                () => LaunchLevel(GameSettings.Level01ScenePath));

            // Level 2 Card
            BuildLevelCard(rt, "NIVEL 2 — RUINAS CORRUPTAS",
                "Cruza las ruinas antiguas bajo la corrupción arcana y enfrenta al Campeón de las Ruinas.",
                new Vector2(28f, -310f), new Color(0.68f, 0.45f, 1f, 1f),
                () => LaunchLevel(GameSettings.Level02ScenePath));

            AddCloseButton(rt);
        }

        private void BuildLevelCard(RectTransform parent, string title, string description, Vector2 topLeft, Color accent, System.Action onLaunch)
        {
            RectTransform card = TacticalUiFactory.CreatePanel("LevelCard", parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                topLeft, new Vector2(624f, 150f), TacticalUiFactory.CardBg, true);
            TacticalUiFactory.CreatePanel("Accent", card, new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 0f), accent);

            Text t = TacticalUiFactory.CreateLabel("Title", card, title, 19, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(t.rectTransform, new Vector2(20f, -14f), new Vector2(580f, 28f));

            Text desc = TacticalUiFactory.CreateLabel("Desc", card, description, 14, TacticalUiFactory.TextMuted, TextAnchor.UpperLeft);
            desc.lineSpacing = 1.3f;
            SetTopLeft(desc.rectTransform, new Vector2(20f, -48f), new Vector2(584f, 52f));

            Button playBtn = TacticalUiFactory.CreateTacticalButton("BtnLaunch", card, "JUGAR",
                new Vector2(180f, 36f), accent, onLaunch, 14, uiAudio);
            var bRt = playBtn.GetComponent<RectTransform>();
            bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(1f, 0f);
            bRt.anchoredPosition = new Vector2(-16f, 14f);
        }

        private void BuildOptionsPanel(RectTransform parent)
        {
            var go = new GameObject("OptionsPanel", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            Stretch(rt);
            optionsPanel = go;

            Text header = TacticalUiFactory.CreateLabel("Header", rt, "OPCIONES", 22, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(header.rectTransform, new Vector2(28f, -20f), new Vector2(620f, 32f));

            var stack = new GameObject("OptList", typeof(RectTransform), typeof(VerticalLayoutGroup));
            stack.layer = 5;
            stack.transform.SetParent(rt, false);
            var sRt = stack.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 1f);
            sRt.offsetMin = new Vector2(36f, 78f);
            sRt.offsetMax = new Vector2(-36f, -72f);
            var vlg = stack.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = false;
            vlg.childControlHeight = false;

            Slider sMusic = TacticalUiFactory.CreateSliderRow("MusicVol", sRt, "VOLUMEN MÚSICA", 0f, 1f, GameSettings.MusicVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => GameSettings.MusicVolume = v, 580f);

            Slider sSfx = TacticalUiFactory.CreateSliderRow("SfxVol", sRt, "VOLUMEN EFECTOS", 0f, 1f, GameSettings.SfxVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => GameSettings.SfxVolume = v, 580f);

            Slider sMouse = TacticalUiFactory.CreateSliderRow("MouseSens", sRt, "SENSIBILIDAD RATÓN", 0.03f, 0.30f, GameSettings.MouseSensitivity,
                v => $"{v * 10f:0.0}", v => GameSettings.MouseSensitivity = v, 580f);

            Slider sStick = TacticalUiFactory.CreateSliderRow("StickSens", sRt, "SENSIBILIDAD MANDO", 90f, 320f, GameSettings.StickSensitivity,
                v => $"{Mathf.RoundToInt(v)}°/s", v => GameSettings.StickSensitivity = v, 580f);

            Slider sFov = TacticalUiFactory.CreateSliderRow("Fov", sRt, "CAMPO DE VISIÓN (FOV)", 60f, 95f, GameSettings.FieldOfView,
                v => $"{Mathf.RoundToInt(v)}°", v => GameSettings.FieldOfView = v, 580f);

            Button fpsToggle = TacticalUiFactory.CreateToggleRow("ShowFps", sRt, "MOSTRAR FPS", GameSettings.ShowFps,
                v => GameSettings.ShowFps = v, 580f, uiAudio);

            Button resetBtn = TacticalUiFactory.CreateTacticalButton("BtnResetOpt", rt, "RESTAURAR VALORES",
                new Vector2(220f, 40f), TacticalUiFactory.AccentAmber, () =>
                {
                    bool wasShowFps = GameSettings.ShowFps;
                    GameSettings.ResetDefaults();
                    sMusic.value = GameSettings.MusicVolume;
                    sSfx.value = GameSettings.SfxVolume;
                    sMouse.value = GameSettings.MouseSensitivity;
                    sStick.value = GameSettings.StickSensitivity;
                    sFov.value = GameSettings.FieldOfView;
                    if (wasShowFps != GameSettings.ShowFps && fpsToggle != null)
                        fpsToggle.onClick.Invoke();
                    GameSettings.ShowFps = false;
                    RefreshDifficultyVisuals();
                }, 14, uiAudio);
            var rRt = resetBtn.GetComponent<RectTransform>();
            rRt.anchorMin = rRt.anchorMax = rRt.pivot = new Vector2(0f, 0f);
            rRt.anchoredPosition = new Vector2(28f, 20f);

            AddCloseButton(rt);
        }

        private void BuildControlsPanel(RectTransform parent)
        {
            var go = new GameObject("ControlsPanel", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            Stretch(rt);
            controlsPanel = go;

            Text header = TacticalUiFactory.CreateLabel("Header", rt, "CONTROLES", 22, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            SetTopLeft(header.rectTransform, new Vector2(28f, -20f), new Vector2(620f, 32f));

            string kb =
                "TECLADO Y RATÓN\n\n" +
                "  W A S D          Movimiento\n" +
                "  Ratón            Apuntar\n" +
                "  Clic Izquierdo   Disparar\n" +
                "  Clic Derecho     Apuntar (Mira)\n" +
                "  R                Recargar\n" +
                "  Q / Ctrl Izq     Esquivar (Dash)\n" +
                "  Shift Izq        Correr\n" +
                "  Espacio          Saltar\n" +
                "  Mantener T       Acelerar Tiempo\n" +
                "  ESC              Pausa";

            string pad =
                "MANDO XBOX\n\n" +
                "  Stick Izquierdo  Movimiento\n" +
                "  Stick Derecho    Apuntar\n" +
                "  RT               Disparar\n" +
                "  LT               Apuntar (Mira)\n" +
                "  X                Recargar\n" +
                "  LB               Esquivar (Dash)\n" +
                "  L3 (Click Izq)   Correr\n" +
                "  A                Saltar\n" +
                "  Mantener Y       Acelerar Tiempo\n" +
                "  Menú / Start     Pausa  ·  B Reintentar";

            Text left = TacticalUiFactory.CreateLabel("KbText", rt, kb, 14, TacticalUiFactory.TextPrimary, TextAnchor.UpperLeft);
            left.lineSpacing = 1.25f;
            left.rectTransform.anchorMin = new Vector2(0f, 0f);
            left.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            left.rectTransform.offsetMin = new Vector2(28f, 74f);
            left.rectTransform.offsetMax = new Vector2(-8f, -72f);

            Text right = TacticalUiFactory.CreateLabel("PadText", rt, pad, 14, TacticalUiFactory.TextPrimary, TextAnchor.UpperLeft);
            right.lineSpacing = 1.25f;
            right.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            right.rectTransform.anchorMax = new Vector2(1f, 1f);
            right.rectTransform.offsetMin = new Vector2(12f, 74f);
            right.rectTransform.offsetMax = new Vector2(-24f, -72f);

            AddCloseButton(rt);
        }

        private void AddCloseButton(RectTransform parent)
        {
            Button closeBtn = TacticalUiFactory.CreateTacticalButton("BtnClosePanel", parent, "CERRAR",
                new Vector2(160f, 40f), TacticalUiFactory.TextMuted, ClosePanels, 14, uiAudio);
            var rt = closeBtn.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-28f, 20f);
        }

        private void TogglePanel(GameObject panel)
        {
            if (rightPanelHost == null) return;
            bool opening = !rightPanelHost.activeSelf || !panel.activeSelf;
            rightPanelHost.SetActive(opening);
            if (levelsPanel != null) levelsPanel.SetActive(opening && panel == levelsPanel);
            if (optionsPanel != null) optionsPanel.SetActive(opening && panel == optionsPanel);
            if (controlsPanel != null) controlsPanel.SetActive(opening && panel == controlsPanel);
        }

        private void ClosePanels()
        {
            if (rightPanelHost != null) rightPanelHost.SetActive(false);
            if (playButton != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(playButton.gameObject);
        }

        private void RefreshDifficultyVisuals()
        {
            GameDifficulty current = GameSettings.Difficulty;
            if (difficultySummaryText != null)
                difficultySummaryText.text = $"DIFICULTAD ACTUAL: {GameSettings.DifficultyDisplayName(current)}";
            if (difficultyDescText != null)
                difficultyDescText.text = GameSettings.DifficultyDescription(current);

            if (diffBtnBgs == null) return;
            for (int i = 0; i < 3; i++)
            {
                bool active = (int)current == i;
                diffBtnBgs[i].color = active
                    ? (i == 0 ? new Color(0.16f, 0.48f, 0.28f, 0.98f)
                        : i == 2 ? new Color(0.55f, 0.16f, 0.20f, 0.98f)
                        : new Color(0.60f, 0.34f, 0.12f, 0.98f))
                    : TacticalUiFactory.CardBg;
                diffBtnTexts[i].color = active ? Color.white : TacticalUiFactory.TextMuted;
            }
        }

        private void LaunchLevel(string scenePath)
        {
            if (loadingLevel) return;
            loadingLevel = true;

            GameSession session = GameSession.GetOrCreate();
            session.ResetForNewRun(GameSession.NewRunTime);

            SceneTransitionService transition = SceneTransitionService.GetOrCreate();
            if (!transition.BeginTransition(scenePath, GameSession.DayStartTime, "MainMenu"))
            {
                loadingLevel = false;
                UnityEngine.SceneManagement.SceneManager.LoadScene(scenePath);
            }
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // Advance atmospheric menu preview clock gently (continuous 24h cycle demo)
            previewClockMinutes = (previewClockMinutes + dt * 10.5d) % GameSession.MinutesPerDay;
            ApplyAtmosphere(previewClockMinutes);

            // Rotate floating runic shards & pulse portal energy light
            if (floatingRing != null)
                floatingRing.Rotate(0f, 0f, dt * 14f, Space.Self);
            if (portalLight != null)
                portalLight.intensity = 4.2f + 1.1f * Mathf.Sin(Time.unscaledTime * 2.4f);

            // Smooth cinematic camera drift + subtle pointer parallax
            if (menuCamera != null)
            {
                Vector2 mouseNorm = Vector2.zero;
                if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
                {
                    Vector2 p = Mouse.current.position.ReadValue();
                    mouseNorm = new Vector2((p.x / Screen.width - 0.5f) * 2f, (p.y / Screen.height - 0.5f) * 2f);
                }
                parallaxSmoothed = Vector2.Lerp(parallaxSmoothed, mouseNorm, 1f - Mathf.Exp(-3.5f * dt));
                float t = Time.unscaledTime * 0.25f;
                Vector3 drift = new Vector3(
                    Mathf.Sin(t) * 0.55f + parallaxSmoothed.x * 0.45f,
                    Mathf.Cos(t * 0.7f) * 0.22f + parallaxSmoothed.y * 0.25f,
                    Mathf.Cos(t * 0.5f) * 0.35f);
                menuCamera.transform.position = camBasePos + drift;
                menuCamera.transform.LookAt(camLookTarget);
            }

            // Close right panel with ESC or Gamepad B
            if (rightPanelHost != null && rightPanelHost.activeSelf)
            {
                bool esc = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
                bool b = Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;
                if (esc || b) ClosePanels();
            }
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetTopLeft(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }
    }
}
