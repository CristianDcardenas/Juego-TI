using System;
using System.Collections.Generic;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Synthesises every fallback sound at runtime with <see cref="AudioClip.Create"/>, so the project needs
    /// no imported audio assets. Two rules make the results behave like real assets:
    ///
    /// 1. Effects are MONO at 44.1 kHz. Unity only computes 3D panning and distance attenuation for mono
    ///    clips; a stereo clip is played flat and would destroy the spatialisation this feature exists for.
    /// 2. The two ambience beds are STEREO and seam-crossfaded, so their loop point is inaudible.
    ///
    /// Clips are cached per (synth, variant) for the whole editor session, so nothing is re-synthesised when a
    /// level reloads. Every cue in the library also keeps an authored-clip slot: drop a real .wav in there and
    /// the factory is never consulted for that cue again.
    /// </summary>
    public static class ProceduralAudioFactory
    {
        public const int SampleRate = 44100;
        public const int MaxVariants = 4;

        private const int CacheStride = 16;

        private static readonly Dictionary<int, AudioClip> Cache = new Dictionary<int, AudioClip>();

        public static int CachedClipCount => Cache.Count;

        /// <summary>Returns the cached clip for this synth/variant, building it on first use. Null for None.</summary>
        public static AudioClip Get(AudioSynth synth, int variant)
        {
            if (synth == AudioSynth.None) return null;

            int index = Mathf.Clamp(variant, 0, MaxVariants - 1);
            int key = (int)synth * CacheStride + index;
            if (Cache.TryGetValue(key, out AudioClip cached) && cached != null) return cached;

            AudioClip built = Build(synth, index);
            if (built != null) Cache[key] = built;
            return built;
        }

        /// <summary>True for the two beds that are authored as looping stereo ambience.</summary>
        public static bool IsLoopingBed(AudioSynth synth)
        {
            return synth == AudioSynth.AmbienceDay || synth == AudioSynth.AmbienceNight;
        }

        public static int ChannelsFor(AudioSynth synth) { return IsLoopingBed(synth) ? 2 : 1; }

        public static void ClearCache()
        {
            foreach (KeyValuePair<int, AudioClip> pair in Cache)
                if (pair.Value != null) UnityEngine.Object.Destroy(pair.Value);
            Cache.Clear();
        }

        private static AudioClip Build(AudioSynth synth, int variant)
        {
            string name = "synth." + synth.ToString().ToLowerInvariant() + ".v" + variant;
            int seed = 0x5F3A + (int)synth * 7919 + variant * 104729;

            switch (synth)
            {
                // ---- weapon ----------------------------------------------------------------
                case AudioSynth.Gunshot:
                    return CreateMono(name, .30f, seed + 11, Gunshot, .95f);
                case AudioSynth.ReloadStart:
                    return CreateMono(name, .24f, seed + 23, ReloadStart, .80f);
                case AudioSynth.ReloadComplete:
                    return CreateMono(name, .34f, seed + 31, ReloadComplete, .82f);

                // ---- enemies ---------------------------------------------------------------
                case AudioSynth.EnemyAttack:
                    return CreateMono(name, .46f, seed + 41, EnemyAttack, .90f);
                case AudioSynth.EnemyFootstep:
                    return CreateMono(name, .17f, seed + 53, EnemyFootstep, .78f);
                case AudioSynth.EnemyHurt:
                    return CreateMono(name, .23f, seed + 61, EnemyHurt, .86f);
                case AudioSynth.EnemyDeath:
                    return CreateMono(name, .78f, seed + 71, EnemyDeath, .92f);

                // ---- player ----------------------------------------------------------------
                case AudioSynth.PlayerHurt:
                    return CreateMono(name, .32f, seed + 83, PlayerHurt, .88f);
                case AudioSynth.PlayerDeath:
                    return CreateMono(name, 1.15f, seed + 97, PlayerDeath, .92f);

                // ---- interactions ----------------------------------------------------------
                case AudioSynth.AmmoPickup:
                    return CreateMono(name, .24f, seed + 101, AmmoPickup, .84f);
                case AudioSynth.PortalUnlock:
                    return CreateMono(name, 1.45f, seed + 113, PortalUnlock, .88f);

                // ---- ambience (stereo, seamless) -------------------------------------------
                case AudioSynth.AmbienceDay:
                    return CreateStereo(name, 6f, .45f, seed + 127, AmbienceDay, .80f);
                case AudioSynth.AmbienceNight:
                    return CreateStereo(name, 6f, .45f, seed + 139, AmbienceNight, .80f);

                default:
                    return null;
            }
        }

        // =========================================================================================
        // Clip construction
        // =========================================================================================

        private static AudioClip CreateMono(string name, float seconds, int seed,
            Func<System.Random, int, float[]> generator, float peak)
        {
            int samples = Mathf.Max(256, Mathf.RoundToInt(seconds * SampleRate));
            float[] data = generator(new System.Random(seed), samples);
            Normalise(data, peak);

            AudioClip clip = AudioClip.Create(name, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateStereo(string name, float seconds, float crossfadeSeconds, int seed,
            Func<System.Random, int, float[]> generator, float peak)
        {
            int fade = Mathf.RoundToInt(crossfadeSeconds * SampleRate);
            int raw = Mathf.Max(1024, Mathf.RoundToInt(seconds * SampleRate)) + fade;

            // The two channels use different noise seeds, which is what gives the beds their width.
            float[] left = MakeSeamless(generator(new System.Random(seed), raw), fade);
            float[] right = MakeSeamless(generator(new System.Random(seed + 7331), raw), fade);

            int samples = left.Length;
            float[] interleaved = new float[samples * 2];
            for (int i = 0; i < samples; i++)
            {
                interleaved[i * 2] = left[i];
                interleaved[i * 2 + 1] = right[i];
            }
            Normalise(interleaved, peak);

            AudioClip clip = AudioClip.Create(name, samples, 2, SampleRate, false);
            clip.SetData(interleaved, 0);
            return clip;
        }

        /// <summary>
        /// Folds the generated tail back over the head. AudioClip loops jump from the last sample to the
        /// first, so the head has to already sound like the tail for the seam to be inaudible.
        /// </summary>
        private static float[] MakeSeamless(float[] raw, int fade)
        {
            int length = raw.Length - fade;
            if (length <= 0 || fade <= 0) return raw;

            float[] result = new float[length];
            Array.Copy(raw, result, length);
            for (int i = 0; i < fade; i++)
            {
                float weight = 1f - (float)i / fade;      // 1 at the seam, easing to 0
                result[i] = result[i] * (1f - weight) + raw[length + i] * weight;
            }
            return result;
        }

        private static void Normalise(float[] data, float peak)
        {
            float max = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float magnitude = data[i] < 0f ? -data[i] : data[i];
                if (magnitude > max) max = magnitude;
            }
            if (max <= 1e-6f) return;
            float scale = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= scale;
        }

        // =========================================================================================
        // DSP helpers
        // =========================================================================================

        private static float Noise(System.Random rng) { return (float)(rng.NextDouble() * 2.0 - 1.0); }

        /// <summary>One-pole low-pass. Used to band-limit noise so nothing aliases into a hiss.</summary>
        private static float LowPass(float input, ref float state, float cutoffHz)
        {
            const float dt = 1f / SampleRate;
            float rc = 1f / (2f * Mathf.PI * Mathf.Max(1f, cutoffHz));
            float alpha = dt / (rc + dt);
            state += alpha * (input - state);
            return state;
        }

        /// <summary>Smooth saturation; keeps growls loud without the hard edges of a clamp.</summary>
        private static float SoftClip(float value) { return value / (1f + Mathf.Abs(value)); }

        private static float Envelope(float t, float attack, float decay)
        {
            float rise = attack > 0f ? Mathf.Clamp01(t / attack) : 1f;
            return rise * Mathf.Exp(-t / Mathf.Max(.001f, decay));
        }

        private static void AddClick(float[] buffer, float atSeconds, float amplitude, System.Random rng, float ringHz)
        {
            int start = Mathf.RoundToInt(atSeconds * SampleRate);
            for (int i = start; i < buffer.Length; i++)
            {
                float t = (float)(i - start) / SampleRate;
                if (t > .14f) break;
                float burst = Noise(rng) * Mathf.Exp(-t / .0055f) * .85f;
                float ring = Mathf.Sin(2f * Mathf.PI * ringHz * t) * Mathf.Exp(-t / .030f) * .45f;
                float ring2 = Mathf.Sin(2f * Mathf.PI * (ringHz * 1.63f) * t) * Mathf.Exp(-t / .015f) * .26f;
                buffer[i] += (burst + ring + ring2) * amplitude;
            }
        }

        private static void AddTone(float[] buffer, float atSeconds, float seconds, float fromHz, float toHz,
            float amplitude, float decay, float vibratoHz = 0f, float vibratoDepth = 0f)
        {
            int start = Mathf.RoundToInt(atSeconds * SampleRate);
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float phase = 0f;
            for (int i = 0; i < count && start + i < buffer.Length; i++)
            {
                float t = (float)i / SampleRate;
                float f = Mathf.Lerp(fromHz, toHz, Mathf.Clamp01(t / Mathf.Max(.001f, seconds)));
                if (vibratoHz > 0f) f *= 1f + vibratoDepth * Mathf.Sin(2f * Mathf.PI * vibratoHz * t);
                phase += 2f * Mathf.PI * f / SampleRate;
                buffer[start + i] += Mathf.Sin(phase) * Mathf.Exp(-t / Mathf.Max(.001f, decay)) * amplitude;
            }
        }

        // =========================================================================================
        // Generators (all mono, 44.1 kHz)
        // =========================================================================================

        private static float[] Gunshot(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float tailState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float crack = Noise(rng) * Mathf.Exp(-t / .018f) * .95f;
                float body = Noise(rng) * Mathf.Exp(-t / .065f) * .55f;
                // The muzzle blast loses pitch as it expands: 145 Hz falling to 58 Hz.
                float thumpPhase = Mathf.Lerp(145f, 58f, Mathf.Clamp01(t / .18f));
                float thump = Mathf.Sin(2f * Mathf.PI * thumpPhase * t) * Mathf.Exp(-t / .10f) * .80f;
                float tail = LowPass(Noise(rng), ref tailState, 850f) * Mathf.Exp(-t / .17f) * .40f;
                buffer[i] = crack + body + thump + tail;
            }
            return buffer;
        }

        private static float[] ReloadStart(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            AddClick(buffer, 0f, 1f, rng, 1900f);      // magazine release
            AddClick(buffer, .11f, .85f, rng, 1500f);  // magazine drops
            return buffer;
        }

        private static float[] ReloadComplete(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            AddClick(buffer, 0f, .90f, rng, 1450f);        // magazine seated
            AddClick(buffer, .10f, 1f, rng, 950f);         // bolt released
            AddClick(buffer, .145f, .55f, rng, 2500f);     // bolt snaps into battery
            return buffer;
        }

        private static float[] EnemyAttack(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float breathState = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                // Two detuned saw harmonics plus vibrato read as a throat, not a beep.
                float f0 = Mathf.Lerp(138f, 76f, Mathf.Clamp01(t / .30f)) * (1f + .035f * Mathf.Sin(2f * Mathf.PI * 11f * t));
                phase += 2f * Mathf.PI * f0 / SampleRate;
                float saw = Mathf.Repeat(phase / (2f * Mathf.PI), 1f) * 2f - 1f;
                float growl = SoftClip(saw * 2.4f) * .55f;
                float breath = LowPass(Noise(rng), ref breathState, 1100f) * .45f;
                buffer[i] = (growl + breath) * Envelope(t, .035f, .16f);
            }
            return buffer;
        }

        private static float[] EnemyFootstep(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float scuffState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(122f, 68f, Mathf.Clamp01(t / .06f)) * t) *
                             Mathf.Exp(-t / .034f) * .75f;
                float scuff = LowPass(Noise(rng), ref scuffState, 880f) * Mathf.Exp(-t / .042f) * .60f;
                buffer[i] = thud + scuff;
            }
            return buffer;
        }

        private static float[] EnemyHurt(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float noiseState = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = Mathf.Lerp(430f, 250f, Mathf.Clamp01(t / .18f));
                phase += 2f * Mathf.PI * f / SampleRate;
                float saw = Mathf.Repeat(phase / (2f * Mathf.PI), 1f) * 2f - 1f;
                float voice = SoftClip(saw * 1.8f) * .60f;
                float grit = LowPass(Noise(rng), ref noiseState, 2400f) * .32f;
                buffer[i] = (voice + grit) * Envelope(t, .010f, .070f);
            }
            return buffer;
        }

        private static float[] EnemyDeath(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float noiseState = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = Mathf.Lerp(212f, 54f, Mathf.Clamp01(t / .55f));
                phase += 2f * Mathf.PI * f / SampleRate;
                float saw = Mathf.Repeat(phase / (2f * Mathf.PI), 1f) * 2f - 1f;
                float voice = SoftClip(saw * 2.0f) * .55f;
                float gasp = LowPass(Noise(rng), ref noiseState, 700f) * .35f *
                             (.65f + .35f * Mathf.Sin(2f * Mathf.PI * 6.5f * t));
                buffer[i] = (voice + gasp) * Envelope(t, .020f, .30f);
            }
            return buffer;
        }

        private static float[] PlayerHurt(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float noiseState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(155f, 88f, Mathf.Clamp01(t / .12f)) * t) *
                              Mathf.Exp(-t / .085f) * .85f;
                float grit = LowPass(Noise(rng), ref noiseState, 520f) * Mathf.Exp(-t / .075f) * .55f;
                buffer[i] = thump + grit;
            }
            return buffer;
        }

        private static float[] PlayerDeath(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float noiseState = 0f;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = Mathf.Lerp(168f, 38f, Mathf.Clamp01(t / .80f));
                phase += 2f * Mathf.PI * f / SampleRate;
                float tone = Mathf.Sin(phase) * .80f;
                float wash = LowPass(Noise(rng), ref noiseState, 420f) * .30f;
                buffer[i] = (tone + wash) * Envelope(t, .015f, .45f);
            }
            return buffer;
        }

        private static float[] AmmoPickup(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            AddTone(buffer, 0f, .07f, 880f, 900f, .55f, .045f);
            AddTone(buffer, .07f, .10f, 1320f, 1330f, .60f, .055f);
            AddClick(buffer, 0f, .35f, rng, 3200f);   // a cartridge tick under the two-note chime
            return buffer;
        }

        private static float[] PortalUnlock(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            // A rising major-ish chord: the pitch of every partial glides up while the envelope opens.
            float[] partials = { 220f, 277f, 330f, 440f, 554f, 660f };
            float[] gains = { .55f, .35f, .50f, .38f, .22f, .26f };
            for (int p = 0; p < partials.Length; p++)
            {
                float phase = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / SampleRate;
                    float glide = 1f + .12f * Mathf.Clamp01(t / 1.1f);
                    phase += 2f * Mathf.PI * partials[p] * glide / SampleRate;
                    float envelope = Mathf.Clamp01(t / .28f) * Mathf.Exp(-t / .55f);
                    buffer[i] += Mathf.Sin(phase) * gains[p] * envelope;
                }
            }
            float sparkleState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                buffer[i] += LowPass(Noise(rng), ref sparkleState, 5200f) *
                             Mathf.Exp(-t / .30f) * .18f;
            }
            return buffer;
        }

        private static float[] AmbienceDay(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float windState = 0f;
            float leafState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float wind = LowPass(Noise(rng), ref windState, 420f) *
                             (.34f + .16f * Mathf.Sin(2f * Mathf.PI * t / 5.1f));
                float leaves = LowPass(Noise(rng), ref leafState, 1800f) * .11f *
                               (.5f + .5f * Mathf.Sin(2f * Mathf.PI * t / 2.7f + 1.1f));
                float pad = (Mathf.Sin(2f * Mathf.PI * 220f * t) + .6f * Mathf.Sin(2f * Mathf.PI * 330f * t)) * .05f;
                buffer[i] = wind + leaves + pad;
            }

            // Three distant birds, each a short two-pulse chirp.
            for (int bird = 0; bird < 3; bird++)
            {
                float at = .6f + (float)rng.NextDouble() * 4.6f;
                float baseHz = 2300f + (float)rng.NextDouble() * 900f;
                AddTone(buffer, at, .10f, baseHz, baseHz * .78f, .16f, .05f, 26f, .04f);
                AddTone(buffer, at + .12f, .08f, baseHz * 1.05f, baseHz * .82f, .12f, .04f, 30f, .04f);
            }
            return buffer;
        }

        private static float[] AmbienceNight(System.Random rng, int n)
        {
            float[] buffer = new float[n];
            float rumbleState = 0f;
            float windState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float rumble = Mathf.Sin(2f * Mathf.PI * 55f * t + .55f * Mathf.Sin(2f * Mathf.PI * .13f * t)) *
                               .22f * (.70f + .30f * Mathf.Sin(2f * Mathf.PI * t / 7.3f));
                float wind = LowPass(Noise(rng), ref windState, 300f) * .30f *
                             (.55f + .45f * Mathf.Sin(2f * Mathf.PI * t / 6.1f + .7f));
                float pad = Mathf.Sin(2f * Mathf.PI * 110f * t) * .05f;
                float ground = LowPass(Noise(rng), ref rumbleState, 90f) * .18f;
                buffer[i] = rumble + wind + pad + ground;
            }

            // Two thin whistles far off in the dark.
            for (int whistle = 0; whistle < 2; whistle++)
            {
                float at = 1.2f + (float)rng.NextDouble() * 3.6f;
                AddTone(buffer, at, .55f, 940f, 700f, .07f, .30f, 5.5f, .03f);
            }
            return buffer;
        }
    }
}
