using System.Collections.Generic;
using UnityEngine;
#if !PM_NO_FEEL
using MoreMountains.Tools;
#if UNITY_ANDROID || UNITY_IOS
using Lofelt.NiceVibrations;
#endif
#endif

namespace PocketChess
{
    public enum Buzz { Light, Medium, Success, Failure, Selection }

    // Sound and haptics in one place.
    // Normal project: Feel MMSoundManager (sound) and Feel Nice Vibrations (haptics).
    // Public cloud build: the paid Feel package is not in the repo, the build adds Assets/csc.rsp with
    // -define:PM_NO_FEEL, and a plain Unity AudioSource pool is used instead (no fine haptics).
    public static class Fx
    {
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource musicSource;

        public const bool MusicEnabled = false;
        public static bool SoundOn { get; private set; }
        public static bool HapticOn { get; private set; }
        public static readonly string[] Actions = { "click", "select", "move", "capture", "win", "coin", "fail", "hint", "undo", "menu", "error" };

#if PM_NO_FEEL
        static AudioSource[] pool;
        static int nextSource;

        static AudioSource Emit(AudioClip c, float volume, float pitch, bool loop)
        {
            if (pool == null)
            {
                var host = new GameObject("FxAudio");
                Object.DontDestroyOnLoad(host);
                pool = new AudioSource[10];
                for (int i = 0; i < pool.Length; i++)
                {
                    pool[i] = host.AddComponent<AudioSource>();
                    pool[i].playOnAwake = false;
                }
            }
            // music keeps source 0; sound effects share the others in turn
            AudioSource s = loop ? pool[0] : pool[1 + nextSource++ % (pool.Length - 1)];
            s.clip = c;
            s.volume = volume;
            s.pitch = pitch;
            s.loop = loop;
            s.Play();
            return s;
        }
#else
        static AudioSource Emit(AudioClip c, float volume, float pitch, bool loop)
        {
            var o = MMSoundManagerPlayOptions.Default;
            o.MmSoundManagerTrack = loop ? MMSoundManager.MMSoundManagerTracks.Music : MMSoundManager.MMSoundManagerTracks.Sfx;
            o.Volume = volume;
            o.Pitch = pitch;
            o.Loop = loop;
            o.Persistent = loop;
            return MMSoundManagerSoundPlayEvent.Trigger(c, o);
        }
#endif

        public static void Init()
        {
            SoundOn = PlayerPrefs.GetInt("sound", 1) == 1;
            HapticOn = PlayerPrefs.GetInt("haptic", 1) == 1;
#if !PM_NO_FEEL
            if (Object.FindAnyObjectByType<MMSoundManager>() == null)
            {
                var go = new GameObject("MMSoundManager");
                go.AddComponent<MMSoundManager>();
            }
#endif
        }

        static AudioClip Clip(string n)
        {
            string key = n;
            string ov = PlayerPrefs.GetString("snd_" + n, "");
            if (ov.Length > 0) key = "AudioLab/" + ov; else key = "Audio/" + n;
            AudioClip c;
            if (!clips.TryGetValue(key, out c))
            {
                c = Resources.Load<AudioClip>(key);
                if (c == null && ov.Length > 0) c = Resources.Load<AudioClip>("Audio/" + n);
                clips[key] = c;
            }
            return c;
        }

        // Sound Lab helpers
        public static string ClipNameFor(string action) { return PlayerPrefs.GetString("snd_" + action, "(default)"); }
        public static void SetClipFor(string action, string clipName) { PlayerPrefs.SetString("snd_" + action, clipName); PlayerPrefs.Save(); }
        public static void ResetClips() { foreach (var a in Actions) PlayerPrefs.DeleteKey("snd_" + a); PlayerPrefs.Save(); }
        public static void PreviewClip(AudioClip c, float volume = 1f)
        {
            if (c == null) return;
            Emit(c, volume, 1f, false);
        }
        public static bool ToggleHaptic()
        {
            HapticOn = !HapticOn;
            PlayerPrefs.SetInt("haptic", HapticOn ? 1 : 0);
            return HapticOn;
        }

        public static void Play(string name, float volume = 1f, float pitch = 1f)
        {
            if (!SoundOn) return;
            var c = Clip(name);
            if (c == null) return;
            Emit(c, volume, pitch, false);
        }

        public static void StartMusic()
        {
            if (!MusicEnabled) return; // gameplay music off by request
            var c = Clip("music");
            if (c == null) return;
            musicSource = Emit(c, 0.3f, 1f, true);
            if (musicSource != null) musicSource.mute = !SoundOn;
        }

        public static bool ToggleSound()
        {
            SoundOn = !SoundOn;
            PlayerPrefs.SetInt("sound", SoundOn ? 1 : 0);
            if (musicSource != null) musicSource.mute = !SoundOn;
            return SoundOn;
        }

        public static void Haptic(Buzz b)
        {
            if (!HapticOn) return;
#if !PM_NO_FEEL && (UNITY_ANDROID || UNITY_IOS)
            HapticPatterns.PresetType t = HapticPatterns.PresetType.LightImpact;
            switch (b)
            {
                case Buzz.Medium: t = HapticPatterns.PresetType.MediumImpact; break;
                case Buzz.Success: t = HapticPatterns.PresetType.Success; break;
                case Buzz.Failure: t = HapticPatterns.PresetType.Failure; break;
                case Buzz.Selection: t = HapticPatterns.PresetType.Selection; break;
            }
            HapticPatterns.PlayPreset(t);
#endif
        }
    }
}
