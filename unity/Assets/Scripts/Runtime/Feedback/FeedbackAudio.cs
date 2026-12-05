// Generated-tone playback for feedback cues (unity/docs/feedback.md, "FeedbackAudio.cs"). No audio assets:
// every clip is rendered by ToneSynth. Training only, not for clinical use.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.Feedback
{
    /// <summary>
    /// A child GameObject with four 2D AudioSources played round-robin, so overlapping cues do not cut each other off.
    /// One AudioClip per cue name, rendered on first use and kept until Dispose. Never throws.
    /// </summary>
    public sealed class FeedbackAudio
    {
        const int SourceCount = 4;

        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        readonly AudioSource[] _sources = new AudioSource[SourceCount];
        GameObject _root;
        int _next;
        bool _faultLogged;

        public FeedbackAudio(Transform parent)
        {
            try
            {
                _root = new GameObject("FeedbackAudio");
                if (parent != null) _root.transform.SetParent(parent, false);
                for (int i = 0; i < SourceCount; i++)
                {
                    AudioSource s = _root.AddComponent<AudioSource>();
                    s.playOnAwake = false;
                    s.loop = false;
                    s.spatialBlend = 0f; // 2D: the cue is heard the same wherever the camera is
                    s.volume = 1f;
                    _sources[i] = s;
                }
            }
            catch (Exception e)
            {
                Fault(e);
            }
        }

        /// <summary>No-op if cue.Tone is null or the volume is 0.</summary>
        public void Play(CueSpec cue, float masterVolume)
        {
            if (cue == null || cue.Tone == null) return;
            try
            {
                float volume = masterVolume > 1f ? 1f : masterVolume;
                if (!(volume > 0f)) return;

                AudioClip clip = ClipFor(cue);
                if (clip == null) return;

                for (int tries = 0; tries < SourceCount; tries++)
                {
                    AudioSource s = _sources[_next];
                    _next = (_next + 1) % SourceCount;
                    if (s == null) continue;
                    s.PlayOneShot(clip, volume);
                    return;
                }
            }
            catch (Exception e)
            {
                Fault(e);
            }
        }

        /// <summary>Destroys the cached clips and the child object.</summary>
        public void Dispose()
        {
            foreach (KeyValuePair<string, AudioClip> kv in _clips)
            {
                if (kv.Value != null) DestroySafe(kv.Value);
            }
            _clips.Clear();
            if (_root != null) DestroySafe(_root);
            _root = null;
            for (int i = 0; i < SourceCount; i++) _sources[i] = null;
        }

        // Cached per cue name. A cue whose tone renders to nothing is cached as null so it is not rendered again.
        AudioClip ClipFor(CueSpec cue)
        {
            string key = cue.Name ?? "";
            AudioClip clip;
            if (_clips.TryGetValue(key, out clip)) return clip;

            clip = null;
            int rate = AudioSettings.outputSampleRate;
            if (rate <= 0) rate = 44100;
            float[] samples = ToneSynth.Render(cue.Tone, rate);
            if (samples != null && samples.Length > 0)
            {
                clip = AudioClip.Create("feedback_" + key, samples.Length, 1, rate, false);
                if (clip != null && !clip.SetData(samples, 0))
                {
                    DestroySafe(clip);
                    clip = null;
                }
            }
            _clips[key] = clip;
            return clip;
        }

        void Fault(Exception e)
        {
            if (_faultLogged) return;
            _faultLogged = true;
            Debug.LogWarning("[Feedback] audio failed (logged once): " + e.Message);
        }

        static void DestroySafe(UnityEngine.Object o)
        {
            try
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(o);
                else UnityEngine.Object.DestroyImmediate(o);
            }
            catch (Exception)
            {
            }
        }
    }
}
