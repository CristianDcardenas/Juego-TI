using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Cuts one report out of a burst recording, once, in memory.
    ///
    /// The imported Gun_shot.mp3 is not a single bang: measured at 48 kHz it holds eight near-identical
    /// transients (onsets at 0.137, 1.37, 2.20, 3.40, 4.30, 5.50, 6.40 and 7.70 s) separated by real
    /// digital silence. Playing the file as-is on every trigger would fire eight reports per round, so
    /// the first report is isolated here: the 137 ms of leading silence is dropped and the slice stops at
    /// the first silence run longer than 40 ms, which is the end of that report.
    ///
    /// This reads the source clip with <see cref="AudioClip.GetData"/> and copies a range out of it. The
    /// imported MP3 asset is never written to, re-encoded or replaced, and no audio file is added to the
    /// project: the slice exists only in memory for the life of the play session and is reused by every
    /// shot. If the clip cannot be read the source itself is returned, so the weapon still makes a sound.
    /// </summary>
    public static class SingleShotClip
    {
        /// <summary>Amplitude that counts as the start of the transient (about -40 dBFS).</summary>
        private const float OnsetThreshold = .01f;

        /// <summary>Amplitude that counts as silence between reports (about -50 dBFS).</summary>
        private const float SilenceThreshold = .003f;

        private const float MinimumSilentRunSeconds = .04f;
        private const float PreRollSeconds = .005f;
        private const float EndFadeSeconds = .005f;

        /// <summary>Safety net: a report is never allowed to swallow the whole clip.</summary>
        private const float MaximumLengthSeconds = 2f;

        private static AudioClip cachedSource;
        private static AudioClip cachedSlice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() { cachedSource = null; cachedSlice = null; }

        /// <summary>
        /// The single-report slice of the cue's first authored clip, or null when the cue has no authored
        /// clip (in which case the caller should let the normal cue path run instead).
        /// </summary>
        public static AudioClip Resolve(AudioCue cue)
        {
            AudioClip source = FirstAuthoredClip(cue);
            if (source == null) return null;
            // A runtime clip can be destroyed by a scene load or an asset unload. A stale cache would then
            // silently fall back to the whole burst for the rest of the session, so rebuild whenever it is gone.
            if (ReferenceEquals(cachedSource, source) && cachedSlice != null) return cachedSlice;

            cachedSource = source;
            cachedSlice = Slice(source);
            return cachedSlice;
        }

        /// <summary>Name of the clip a slice was last built from, for diagnostics.</summary>
        public static string CachedSourceName => cachedSource != null ? cachedSource.name : string.Empty;

        /// <summary>Length of the cached slice in seconds, or 0 when nothing was sliced.</summary>
        public static float CachedSliceLength => cachedSlice != null ? cachedSlice.length : 0f;

        private static AudioClip FirstAuthoredClip(AudioCue cue)
        {
            if (cue == null) return null;
            AudioClip[] clips = cue.Clips;
            if (clips == null) return null;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) return clips[i];
            return null;
        }

        private static AudioClip Slice(AudioClip source)
        {
            int channels = Mathf.Max(1, source.channels);
            int frequency = Mathf.Max(1, source.frequency);
            int total = source.samples;
            if (total <= 0) return source;

            float[] data = new float[total * channels];
            if (!source.GetData(data, 0))
            {
                Debug.LogWarning("[Audio] '" + source.name + "' could not be read, so the whole clip is used for the shot cue.", source);
                return source;
            }

            int onset = FindOnset(data, channels, total);
            if (onset < 0) return source;
            int start = Mathf.Max(0, onset - Mathf.RoundToInt(PreRollSeconds * frequency));

            int end = FindEndOfFirstReport(data, channels, start, total, frequency);
            int length = Mathf.Clamp(end - start, 1, Mathf.RoundToInt(MaximumLengthSeconds * frequency));
            if (length >= total) return source;

            float[] slice = new float[length * channels];
            System.Array.Copy(data, start * channels, slice, 0, length * channels);
            FadeOut(slice, channels, frequency);

            AudioClip clip = AudioClip.Create(source.name + "_SingleReport", length, channels, frequency, false);
            clip.SetData(slice, 0);
            // Owned by this cache rather than by a scene, so a level load must not purge it.
            clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return clip;
        }

        private static int FindOnset(float[] data, int channels, int total)
        {
            for (int frame = 0; frame < total; frame++)
                if (Magnitude(data, channels, frame) > OnsetThreshold) return frame;
            return -1;
        }

        private static int FindEndOfFirstReport(float[] data, int channels, int from, int total, int frequency)
        {
            int silentRun = Mathf.Max(1, Mathf.RoundToInt(MinimumSilentRunSeconds * frequency));
            int run = 0;
            for (int frame = from; frame < total; frame++)
            {
                if (Magnitude(data, channels, frame) < SilenceThreshold)
                {
                    run++;
                    if (run >= silentRun) return frame - run + 1;
                }
                else
                {
                    run = 0;
                }
            }
            return total;
        }

        private static float Magnitude(float[] data, int channels, int frame)
        {
            int index = frame * channels;
            if (channels == 1) return Mathf.Abs(data[index]);

            float sum = 0f;
            for (int c = 0; c < channels; c++) sum += data[index + c];
            return Mathf.Abs(sum / channels);
        }

        /// <summary>The cut lands on near-silence anyway; the fade makes sure it can never click.</summary>
        private static void FadeOut(float[] data, int channels, int frequency)
        {
            int frames = data.Length / channels;
            int fadeFrames = Mathf.Min(frames, Mathf.RoundToInt(EndFadeSeconds * frequency));
            for (int i = 0; i < fadeFrames; i++)
            {
                float gain = 1f - (float)i / fadeFrames;
                int frame = frames - fadeFrames + i;
                for (int c = 0; c < channels; c++) data[frame * channels + c] *= gain;
            }
        }
    }
}
