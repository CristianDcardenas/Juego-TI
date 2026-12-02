using System;
using System.Collections.Generic;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Waves;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoTI.Combat
{
    /// <summary>
    /// High-impact visual & tactile audio combat feedback:
    /// glowing energy bullet tracers, colored impact spark bursts, and lightweight synthesized
    /// confirmation sounds (hitmarker, critical headshot chime, kill confirm, dash whoosh,
    /// health pickup, wave clear, boss horn and UI clicks).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(35)]
    public sealed class CombatEffectsController : MonoBehaviour
    {
        private const int TracerPoolSize = 6;
        private const float TracerDuration = 0.075f;
        private const int SparkPoolSize = 4;

        private static CombatEffectsController activeInstance;
        public static CombatEffectsController Instance => activeInstance;

        private struct TracerSlot
        {
            public LineRenderer Line;
            public float Age;
            public float Duration;
            public Color BaseColor;
            public bool Active;
        }

        private HitscanWeapon weapon;
        private FpsPlayerController playerController;
        private WaveManager waveManager;

        private TracerSlot[] tracers;
        private int nextTracer;
        private Material tracerMaterial;

        private ParticleSystem[] sparkPool;
        private int nextSpark;
        private Material sparkMaterial;

        private AudioSource sfxSource;

        // Cached synthesized clips (shared across scene reloads for zero allocation spikes)
        private static AudioClip clipHit;
        private static AudioClip clipCrit;
        private static AudioClip clipKill;
        private static AudioClip clipDash;
        private static AudioClip clipHeal;
        private static AudioClip clipWaveClear;
        private static AudioClip clipBossHorn;
        private static AudioClip clipUiHover;
        private static AudioClip clipUiClick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            activeInstance = null;
        }

        private void Awake()
        {
            activeInstance = this;
            weapon = GetComponent<HitscanWeapon>();
            playerController = GetComponent<FpsPlayerController>();
            EnsureAudioSource();
            EnsureSynthClips();
            BuildTracerPool();
            BuildSparkPool();
        }

        private void OnEnable()
        {
            if (weapon != null)
            {
                weapon.ShotResolved -= OnShotResolved;
                weapon.ShotResolved += OnShotResolved;
            }
            if (playerController != null)
            {
                playerController.DashTriggered -= OnDashTriggered;
                playerController.DashTriggered += OnDashTriggered;
            }
            HealthPickup.AnyCollected -= OnHealthCollected;
            HealthPickup.AnyCollected += OnHealthCollected;
        }

        private void Start()
        {
            BindWaveManager();
        }

        private void OnDisable()
        {
            if (weapon != null) weapon.ShotResolved -= OnShotResolved;
            if (playerController != null) playerController.DashTriggered -= OnDashTriggered;
            if (waveManager != null)
            {
                waveManager.OnWaveCleared -= OnWaveCleared;
                waveManager.OnBossSpawned -= OnBossSpawned;
            }
            HealthPickup.AnyCollected -= OnHealthCollected;
        }

        private void OnDestroy()
        {
            if (activeInstance == this) activeInstance = null;
            if (tracerMaterial != null) Destroy(tracerMaterial);
            if (sparkMaterial != null) Destroy(sparkMaterial);
        }

        private void BindWaveManager()
        {
            if (waveManager != null) return;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                waveManager = root.GetComponentInChildren<WaveManager>(true);
                if (waveManager != null) break;
            }
            if (waveManager != null)
            {
                waveManager.OnWaveCleared -= OnWaveCleared;
                waveManager.OnWaveCleared += OnWaveCleared;
                waveManager.OnBossSpawned -= OnBossSpawned;
                waveManager.OnBossSpawned += OnBossSpawned;
            }
        }

        private void Update()
        {
            if (tracers == null) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < tracers.Length; i++)
            {
                if (!tracers[i].Active) continue;
                tracers[i].Age += dt;
                float t = tracers[i].Age / Mathf.Max(0.01f, tracers[i].Duration);
                if (t >= 1f)
                {
                    tracers[i].Active = false;
                    tracers[i].Line.enabled = false;
                    continue;
                }

                float alpha = 1f - t * t;
                Color c = tracers[i].BaseColor;
                tracers[i].Line.startColor = new Color(c.r, c.g, c.b, alpha * 0.25f);
                tracers[i].Line.endColor = new Color(c.r, c.g, c.b, alpha);
                float width = Mathf.Lerp(0.024f, 0.004f, t);
                tracers[i].Line.startWidth = width * 0.55f;
                tracers[i].Line.endWidth = width;
            }
        }

        private void OnShotResolved(ShotResolution shot)
        {
            Color beamColor = shot.IsHeadshot
                ? new Color(1f, 0.85f, 0.25f, 1f)
                : shot.HitEnemy
                    ? new Color(1f, 0.58f, 0.22f, 1f)
                    : new Color(0.55f, 0.88f, 1f, 0.95f);

            SpawnTracer(shot.Origin, shot.EndPoint, beamColor);

            if (shot.DidHit)
            {
                Color sparkColor = shot.IsHeadshot
                    ? new Color(1f, 0.82f, 0.20f, 1f)
                    : shot.HitEnemy
                        ? new Color(1f, 0.26f, 0.22f, 1f)
                        : new Color(1f, 0.72f, 0.36f, 1f);
                int count = shot.KilledEnemy ? 18 : (shot.IsHeadshot ? 14 : 9);
                SpawnSparks(shot.EndPoint + shot.HitNormal * 0.02f, shot.HitNormal, sparkColor, count);
            }

            if (shot.KilledEnemy)
            {
                PlayOneShot(clipKill, 0.42f, shot.IsHeadshot ? 1.12f : 1.0f);
            }
            else if (shot.IsHeadshot)
            {
                PlayOneShot(clipCrit, 0.40f, UnityEngine.Random.Range(0.98f, 1.06f));
            }
            else if (shot.HitEnemy)
            {
                PlayOneShot(clipHit, 0.34f, UnityEngine.Random.Range(0.94f, 1.06f));
            }
        }

        private void OnDashTriggered()
        {
            PlayOneShot(clipDash, 0.42f, UnityEngine.Random.Range(0.96f, 1.05f));
        }

        private void OnHealthCollected(int amount)
        {
            PlayOneShot(clipHeal, 0.48f, 1.0f);
        }

        private void OnWaveCleared(int clearedWave, int totalWaves)
        {
            PlayOneShot(clipWaveClear, 0.48f, 1.0f);
        }

        private void OnBossSpawned(JuegoTI.Enemies.EnemyHealth boss)
        {
            PlayOneShot(clipBossHorn, 0.58f, 1.0f);
            if (playerController != null) playerController.AddCameraShake(0.45f);
        }

        public static void PlayUiHover()
        {
            EnsureSynthClips();
            if (activeInstance != null) activeInstance.PlayOneShot(clipUiHover, 0.22f, 1.0f);
        }

        public static void PlayUiClick()
        {
            EnsureSynthClips();
            if (activeInstance != null) activeInstance.PlayOneShot(clipUiClick, 0.32f, 1.0f);
        }

        public static AudioClip GetUiHoverClip() { EnsureSynthClips(); return clipUiHover; }
        public static AudioClip GetUiClickClip() { EnsureSynthClips(); return clipUiClick; }

        private void PlayOneShot(AudioClip clip, float volume, float pitch)
        {
            if (clip == null || sfxSource == null) return;
            sfxSource.pitch = pitch;
            sfxSource.PlayOneShot(clip, Mathf.Clamp01(volume * GameSettings.SfxVolume));
        }

        private void SpawnTracer(Vector3 origin, Vector3 endPoint, Color color)
        {
            if (tracers == null || tracers.Length == 0) return;
            int idx = nextTracer;
            nextTracer = (nextTracer + 1) % tracers.Length;

            ref TracerSlot slot = ref tracers[idx];
            slot.Active = true;
            slot.Age = 0f;
            slot.Duration = TracerDuration;
            slot.BaseColor = color;
            slot.Line.SetPosition(0, origin);
            slot.Line.SetPosition(1, endPoint);
            slot.Line.startColor = new Color(color.r, color.g, color.b, 0.25f);
            slot.Line.endColor = color;
            slot.Line.startWidth = 0.014f;
            slot.Line.endWidth = 0.024f;
            slot.Line.enabled = true;
        }

        private void SpawnSparks(Vector3 position, Vector3 normal, Color color, int count)
        {
            if (sparkPool == null || sparkPool.Length == 0) return;
            ParticleSystem ps = sparkPool[nextSpark];
            nextSpark = (nextSpark + 1) % sparkPool.Length;
            if (ps == null) return;

            ps.transform.position = position;
            ps.transform.rotation = normal.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(normal)
                : Quaternion.identity;
            var main = ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.white);
            ps.Emit(count);
        }

        private void EnsureAudioSource()
        {
            var host = new GameObject("CombatFeedbackAudio_RUNTIME_ONLY");
            host.hideFlags = HideFlags.DontSave;
            host.transform.SetParent(transform, false);
            sfxSource = host.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.dopplerLevel = 0f;
            sfxSource.ignoreListenerPause = true;
        }

        private void BuildTracerPool()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            tracerMaterial = new Material(shader) { name = "TracerMat_RUNTIME_ONLY", hideFlags = HideFlags.DontSave };
            if (tracerMaterial.HasProperty("_BaseColor")) tracerMaterial.SetColor("_BaseColor", Color.white);

            tracers = new TracerSlot[TracerPoolSize];
            for (int i = 0; i < TracerPoolSize; i++)
            {
                var go = new GameObject($"Tracer_{i}_RUNTIME_ONLY");
                go.hideFlags = HideFlags.DontSave;
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.useWorldSpace = true;
                lr.sharedMaterial = tracerMaterial;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.numCapVertices = 2;
                lr.enabled = false;
                tracers[i] = new TracerSlot { Line = lr };
            }
        }

        private void BuildSparkPool()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            sparkMaterial = new Material(shader) { name = "SparkMat_RUNTIME_ONLY", hideFlags = HideFlags.DontSave };
            if (sparkMaterial.HasProperty("_BaseColor")) sparkMaterial.SetColor("_BaseColor", Color.white);

            sparkPool = new ParticleSystem[SparkPoolSize];
            for (int i = 0; i < SparkPoolSize; i++)
            {
                var go = new GameObject($"ImpactSparks_{i}_RUNTIME_ONLY");
                go.hideFlags = HideFlags.DontSave;
                ParticleSystem ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.25f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f);
                main.gravityModifier = 0.9f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 32;

                var emission = ps.emission;
                emission.enabled = false;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 36f;
                shape.radius = 0.03f;

                var sizeOverLife = ps.sizeOverLifetime;
                sizeOverLife.enabled = true;
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = sparkMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                sparkPool[i] = ps;
            }
        }

        // ---- Lightweight procedural feedback audio clips -------------------------------------

        private static void EnsureSynthClips()
        {
            if (clipHit != null) return;

            clipHit = MakeClip("fx_hitmarker", 0.055f, (t, dur) =>
            {
                float env = Mathf.Exp(-t * 65f);
                return (Mathf.Sin(2f * Mathf.PI * 1850f * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * 3100f * t) * 0.35f) * env;
            });

            clipCrit = MakeClip("fx_crit", 0.13f, (t, dur) =>
            {
                float env = Mathf.Exp(-t * 28f);
                float f = Mathf.Lerp(1500f, 2600f, t / dur);
                return (Mathf.Sin(2f * Mathf.PI * f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 3400f * t) * 0.45f) * env;
            });

            clipKill = MakeClip("fx_kill", 0.19f, (t, dur) =>
            {
                float env = Mathf.Exp(-t * 17f);
                float tone1 = Mathf.Sin(2f * Mathf.PI * 740f * t) * 0.45f;
                float tone2 = t > 0.045f ? Mathf.Sin(2f * Mathf.PI * 1110f * t) * 0.55f : 0f;
                return (tone1 + tone2) * env;
            });

            clipDash = MakeClip("fx_dash", 0.22f, (t, dur) =>
            {
                float norm = t / dur;
                float env = Mathf.Sin(norm * Mathf.PI) * Mathf.Exp(-norm * 1.4f);
                float noise = Mathf.Sin(t * 2137f) * Mathf.Sin(t * 971f);
                float sweep = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 140f, norm) * t);
                return (noise * 0.55f + sweep * 0.45f) * env;
            });

            clipHeal = MakeClip("fx_heal", 0.34f, (t, dur) =>
            {
                float norm = t / dur;
                float env = Mathf.Sin(Mathf.Min(1f, norm * 6f) * Mathf.PI * 0.5f) * Mathf.Exp(-norm * 3.8f);
                float f = norm < 0.45f ? 587.3f : 880f;
                return (Mathf.Sin(2f * Mathf.PI * f * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * f * 1.5f * t) * 0.35f) * env;
            });

            clipWaveClear = MakeClip("fx_wave_clear", 0.55f, (t, dur) =>
            {
                float norm = t / dur;
                float env = Mathf.Exp(-norm * 3.2f);
                float freq = norm < 0.33f ? 440f : (norm < 0.66f ? 554.37f : 659.25f);
                return (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.25f) * env;
            });

            clipBossHorn = MakeClip("fx_boss_horn", 1.15f, (t, dur) =>
            {
                float norm = t / dur;
                float attack = Mathf.Clamp01(norm * 5f);
                float release = Mathf.Clamp01((1f - norm) * 2.5f);
                float env = attack * release;
                float f = Mathf.Lerp(118f, 92f, norm);
                float brass = Mathf.Sin(2f * Mathf.PI * f * t) * 0.55f
                            + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.30f
                            + Mathf.Sin(2f * Mathf.PI * f * 3f * t) * 0.15f;
                return Mathf.Clamp(brass * 1.25f, -1f, 1f) * env;
            });

            clipUiHover = MakeClip("fx_ui_hover", 0.035f, (t, dur) =>
            {
                float env = Mathf.Exp(-t * 90f);
                return Mathf.Sin(2f * Mathf.PI * 1120f * t) * env;
            });

            clipUiClick = MakeClip("fx_ui_click", 0.065f, (t, dur) =>
            {
                float env = Mathf.Exp(-t * 50f);
                return (Mathf.Sin(2f * Mathf.PI * 820f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 1440f * t) * 0.4f) * env;
            });
        }

        private static AudioClip MakeClip(string clipName, float seconds, Func<float, float, float> sampleFn)
        {
            const int sr = 22050;
            int count = Mathf.Max(64, Mathf.RoundToInt(sr * seconds));
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                data[i] = Mathf.Clamp(sampleFn(t, seconds), -1f, 1f);
            }
            AudioClip clip = AudioClip.Create(clipName, count, 1, sr, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            return clip;
        }
    }
}
