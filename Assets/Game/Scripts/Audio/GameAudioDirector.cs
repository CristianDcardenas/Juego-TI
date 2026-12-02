using System.Collections.Generic;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// The single owner of playback for the level. It keeps a small pool of 3D <see cref="AudioSource"/>
    /// voices, resolves a cue to a clip (authored first, synthesised fallback second), applies the cue's
    /// volume / pitch / attenuation configuration and reports what it played.
    ///
    /// It is purely additive: it never moves, damages or writes to a gameplay system, and it never touches the
    /// <see cref="AudioListener"/>. Exactly one director exists per loaded scene (it lives on the player's
    /// AudioRig); a duplicate destroys its own component and leaves the first one running.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-900)]
    public sealed class GameAudioDirector : MonoBehaviour
    {
        public const int DefaultVoiceCapacity = 12;

        public static GameAudioDirector Instance { get; private set; }

        [Tooltip("Cue table for the whole game. One asset, shared by both levels.")]
        [SerializeField] private GameAudioLibrary library;

        [Tooltip("Concurrent one-shot voices. Twelve is more than the game can audibly overlap.")]
        [SerializeField, Range(1, 32)] private int voiceCapacity = DefaultVoiceCapacity;

        private readonly Dictionary<string, int> playCounts = new Dictionary<string, int>();
        private AudioSource[] voices;
        private int nextVoiceIndex;

        // ---- diagnostics -------------------------------------------------------------------------
        public GameAudioLibrary Library => library;
        public int VoiceCapacity => voiceCapacity;
        public int CreatedVoiceCount => voices != null ? voices.Length : 0;
        public int TotalPlayCount { get; private set; }
        public int RejectedPlayCount { get; private set; }
        public string LastRejectReason { get; private set; }
        public string LastCueId { get; private set; }
        public AudioGroup LastGroup { get; private set; }
        public Vector3 LastPosition { get; private set; }
        public float LastVolume { get; private set; }
        public float LastPitch { get; private set; }
        public string LastClipName { get; private set; }
        public int LastClipChannels { get; private set; }
        public float LastClipLength { get; private set; }
        public bool LastVoiceWasSpatial { get; private set; }
        public float LastVoiceSpatialBlend { get; private set; }
        public float LastVoiceMaxDistance { get; private set; }
        public AudioRolloffMode LastVoiceRolloff { get; private set; }
        public float LastVoiceDopplerLevel { get; private set; }
        public string LastPlayedBy { get; private set; }

        public int ActiveVoiceCount
        {
            get
            {
                if (voices == null) return 0;
                int count = 0;
                for (int i = 0; i < voices.Length; i++)
                    if (voices[i] != null && voices[i].isPlaying) count++;
                return count;
            }
        }

        private void Awake()
        {
            if (Instance != null && !ReferenceEquals(Instance, this) && Instance.gameObject.scene == gameObject.scene)
            {
                // A second rig in the SAME scene would double every sound; the first one wins.
                // A rig from the scene that is being unloaded (a retry or a portal transition) steps aside.
                Debug.LogWarning("[Audio] A GameAudioDirector already exists in this scene; the duplicate on '" + name + "' is disabled.", this);
                enabled = false;
                return;
            }

            Instance = this;
            EnsurePool();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(GameAudioLibrary value)
        {
            library = value;
            EnsurePool();
        }

        public int PlayCount(string cueId)
        {
            if (string.IsNullOrEmpty(cueId)) return 0;
            return playCounts.TryGetValue(cueId, out int count) ? count : 0;
        }

        public float GainFor(AudioGroup group)
        {
            float baseGain = library != null ? library.GainFor(group) : 1f;
            return Mathf.Clamp01(baseGain * JuegoTI.Game.GameSettings.SfxVolume);
        }

        public AudioCue FindCue(string cueId)
        {
            return library != null ? library.Get(cueId) : null;
        }

        /// <summary>
        /// The clips a cue can play. Authored clips win; otherwise the cue's synthesised variants are built.
        /// Returns null when the cue has neither, which is what the harness reports as an unimplemented cue.
        /// </summary>
        public AudioClip[] ResolveClips(AudioCue cue)
        {
            if (cue == null) return null;

            if (cue.HasAuthoredClips)
            {
                var authored = new List<AudioClip>(cue.Clips.Length);
                for (int i = 0; i < cue.Clips.Length; i++)
                    if (cue.Clips[i] != null) authored.Add(cue.Clips[i]);
                return authored.Count > 0 ? authored.ToArray() : null;
            }

            if (cue.Synth == AudioSynth.None) return null;

            int variants = cue.SynthVariants;
            var built = new ClipBuffer(variants);
            for (int i = 0; i < variants; i++)
            {
                AudioClip clip = ProceduralAudioFactory.Get(cue.Synth, i);
                if (clip != null) built.Add(clip);
            }
            return built.ToArrayOrNull();
        }

        /// <summary>Plays a cue by id at a world position. Returns false when nothing audible could be produced.</summary>
        public bool PlayCue(string cueId, AudioGroup group, Vector3 position, float volumeScale = 1f)
        {
            AudioCue cue = FindCue(cueId);
            if (cue == null)
            {
                Reject("cue '" + cueId + "' is not in the library");
                return false;
            }
            return PlayCue(cue, group, position, volumeScale);
        }

        /// <summary>
        /// Plays a one-shot cue on a pooled voice. Loop cues are intentionally not looped here: they own a
        /// dedicated source instead (see <see cref="CreateDedicatedVoice"/>), which is how the ambience beds
        /// get their own continuously running voices.
        /// </summary>
        public bool PlayCue(AudioCue cue, AudioGroup group, Vector3 position, float volumeScale = 1f)
        {
            return PlayCue(cue, group, position, volumeScale, null);
        }

        /// <summary>
        /// The same playback path, but with one specific clip instead of the cue's own clip list. The weapon
        /// uses it to play the single report it cuts out of its authored burst recording; every other caller
        /// passes no override and gets exactly the behaviour it had before.
        /// </summary>
        public bool PlayCue(AudioCue cue, AudioGroup group, Vector3 position, float volumeScale, AudioClip clipOverride)
        {
            if (cue == null) { Reject("the cue is null"); return false; }
            EnsurePool();
            if (voices == null || voices.Length == 0) { Reject("no voices were created"); return false; }

            AudioClip[] clips = clipOverride == null ? ResolveClips(cue) : null;
            if (clipOverride == null && (clips == null || clips.Length == 0)) { Reject("cue '" + cue.Id + "' has no clip and no synthesiser"); return false; }

            AudioSource voice = TakeVoice();
            if (voice == null) { Reject("the voice pool is empty"); return false; }

            AudioClip clip = clipOverride != null ? clipOverride : clips[Random.Range(0, clips.Length)];
            float pitch = cue.NextPitch();
            float volume = Mathf.Clamp01(cue.Volume * GainFor(group) * Mathf.Max(0f, volumeScale));

            voice.transform.position = position;
            voice.clip = clip;
            voice.pitch = pitch;
            voice.volume = volume;
            voice.spatialBlend = cue.SpatialBlend;
            voice.minDistance = cue.MinDistance;
            voice.maxDistance = cue.MaxDistance;
            voice.rolloffMode = cue.Rolloff;
            voice.loop = false;
            voice.dopplerLevel = 0f;      // a fixed world position must not bend in pitch as the player moves
            voice.Play();

            RecordPlayback(cue, group, position, volume, pitch, clip, voice);
            return true;
        }

        /// <summary>
        /// Creates a source that is not part of the one-shot pool, for continuously running beds. The caller
        /// owns its volume and lifetime.
        /// </summary>
        public AudioSource CreateDedicatedVoice(string voiceName, Transform parent, bool looping)
        {
            var host = new GameObject(string.IsNullOrEmpty(voiceName) ? "Voice" : voiceName);
            host.transform.SetParent(parent != null ? parent : transform, false);
            host.transform.localPosition = Vector3.zero;

            AudioSource source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = looping;
            source.dopplerLevel = 0f;
            source.spatialize = false;
            source.volume = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = 500f;
            source.spatialBlend = 0f;
            return source;
        }

        /// <summary>Applies a cue's static configuration to a dedicated voice without starting it.</summary>
        public bool PrepareDedicatedVoice(AudioSource source, AudioCue cue, AudioGroup group)
        {
            if (source == null || cue == null) return false;
            AudioClip[] clips = ResolveClips(cue);
            if (clips == null || clips.Length == 0) return false;

            source.clip = clips[0];
            source.loop = cue.Loop;
            source.pitch = 1f;
            source.spatialBlend = cue.SpatialBlend;
            source.minDistance = cue.MinDistance;
            source.maxDistance = cue.MaxDistance;
            source.rolloffMode = cue.Rolloff;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            return true;
        }

        private void RecordPlayback(AudioCue cue, AudioGroup group, Vector3 position, float volume, float pitch,
            AudioClip clip, AudioSource voice)
        {
            playCounts.TryGetValue(cue.Id, out int count);
            playCounts[cue.Id] = count + 1;

            TotalPlayCount++;
            LastCueId = cue.Id;
            LastGroup = group;
            LastPosition = position;
            LastVolume = volume;
            LastPitch = pitch;
            LastClipName = clip.name;
            LastClipChannels = clip.channels;
            LastClipLength = clip.length;
            LastVoiceSpatialBlend = voice.spatialBlend;
            LastVoiceMaxDistance = voice.maxDistance;
            LastVoiceRolloff = voice.rolloffMode;
            LastVoiceDopplerLevel = voice.dopplerLevel;
            LastVoiceWasSpatial = voice.spatialBlend > 0f;
        }

        /// <summary>Records who asked for audio; the consumer components set this so the log names the source.</summary>
        public void SetCaller(string caller) { LastPlayedBy = caller; }

        /// <summary>
        /// Records a cue that played on a source the director does not schedule itself — the portal teleport
        /// voice, which is parented to the persistent music owner so it can outlive the level that started it.
        /// Counting it here keeps the per-cue telemetry (and the validation harness) honest without asking for
        /// a second playback through the pool, which would double the sound and die with the scene.
        /// </summary>
        public void RecordExternalPlayback(AudioCue cue, AudioGroup group, Vector3 position, float volume,
            float pitch, AudioClip clip, AudioSource voice)
        {
            if (cue == null || clip == null || voice == null) return;
            RecordPlayback(cue, group, position, volume, pitch, clip, voice);
        }

        private void Reject(string reason)
        {
            RejectedPlayCount++;
            LastRejectReason = reason;
        }

        private void EnsurePool()
        {
            if (voices != null && voices.Length == voiceCapacity) return;

            if (voices != null)
                for (int i = 0; i < voices.Length; i++)
                    if (voices[i] != null) Destroy(voices[i].gameObject);

            int capacity = Mathf.Clamp(voiceCapacity, 1, 32);
            voices = new AudioSource[capacity];
            for (int i = 0; i < capacity; i++)
            {
                var host = new GameObject("Voice" + i.ToString("00"));
                host.transform.SetParent(transform, false);
                host.transform.localPosition = Vector3.zero;

                AudioSource source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.dopplerLevel = 0f;
                source.spatialize = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 3f;
                source.maxDistance = 45f;
                source.volume = 0f;
                voices[i] = source;
            }
        }

        /// <summary>
        /// Round-robin with a preference for an idle voice, so a burst of shots never cuts off the previous
        /// shot's tail unless every voice is genuinely busy.
        /// </summary>
        private AudioSource TakeVoice()
        {
            if (voices == null || voices.Length == 0) return null;

            for (int attempt = 0; attempt < voices.Length; attempt++)
            {
                int index = (nextVoiceIndex + attempt) % voices.Length;
                AudioSource candidate = voices[index];
                if (candidate == null) continue;
                if (candidate.isPlaying) continue;
                nextVoiceIndex = (index + 1) % voices.Length;
                return candidate;
            }

            AudioSource fallback = voices[nextVoiceIndex];
            nextVoiceIndex = (nextVoiceIndex + 1) % voices.Length;
            return fallback;
        }

        /// <summary>Tiny helper so ResolveClips can build a variant list without a List allocation field.</summary>
        private struct ClipBuffer
        {
            private AudioClip[] items;
            private int count;

            public ClipBuffer(int capacity) { items = new AudioClip[Mathf.Max(1, capacity)]; count = 0; }

            public void Add(AudioClip clip)
            {
                if (clip == null) return;
                if (count >= items.Length) System.Array.Resize(ref items, items.Length * 2);
                items[count++] = clip;
            }

            public AudioClip[] ToArrayOrNull()
            {
                if (count == 0) return null;
                var result = new AudioClip[count];
                System.Array.Copy(items, result, count);
                return result;
            }
        }
    }
}
