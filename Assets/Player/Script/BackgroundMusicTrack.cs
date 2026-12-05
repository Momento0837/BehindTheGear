using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Marks music explicitly so scene fades never change ambience, footsteps or UI cues.</summary>
public sealed class BackgroundMusicTrack : MonoBehaviour
{
    private static readonly HashSet<BackgroundMusicTrack> Tracks = new();
    private static readonly HashSet<ScreenFadeLease> ActiveFades = new();
    private AudioSource source;
    private GameAudioVolume mix;
    private Coroutine fadeIn;
    private bool pendingStart;

    public AudioClip Clip => source != null ? source.clip : null;
    public bool IsPlaying => source != null && (pendingStart || source.isPlaying);
    public static bool IsTransitionActive => ActiveFades.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Tracks.Clear();
        ActiveFades.Clear();
    }

    public static BackgroundMusicTrack Attach(AudioSource audioSource)
    {
        if (audioSource == null) return null;
        foreach (var existing in audioSource.GetComponents<BackgroundMusicTrack>())
        {
            if (existing.source != audioSource) continue;
            Tracks.Add(existing);
            return existing;
        }
        var track = audioSource.gameObject.AddComponent<BackgroundMusicTrack>();
        track.source = audioSource;
        track.mix = GameAudioVolume.Bind(audioSource, GameAudioVolume.Channel.Music);
        Tracks.Add(track);
        return track;
    }

    private void OnEnable() { if (source != null) Tracks.Add(this); }
    private void OnDisable() { CancelFadeIn(); Tracks.Remove(this); }
    private void OnDestroy() { CancelFadeIn(); Tracks.Remove(this); }

    public void PlayLoop(AudioClip clip, float fadeInSeconds, float targetVolume = 1f)
    {
        if (source == null || clip == null || IsTransitionActive) return;
        if (source.clip == clip && IsPlaying) return;
        CancelFadeIn();
        source.Stop();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        mix.Level = 0f;
        pendingStart = true;
        fadeIn = StartCoroutine(PlayWhenLoaded(clip, fadeInSeconds, Mathf.Clamp01(targetVolume)));
    }

    private IEnumerator PlayWhenLoaded(AudioClip clip, float duration, float volume)
    {
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        while (clip.loadState == AudioDataLoadState.Loading) yield return null;
        if (source == null || clip.loadState != AudioDataLoadState.Loaded || IsTransitionActive)
        {
            pendingStart = false;
            fadeIn = null;
            yield break;
        }
        source.Play();
        pendingStart = false;
        float safeDuration = Mathf.Max(0f, duration);
        for (float elapsed = 0f; elapsed < safeDuration; elapsed += Time.unscaledDeltaTime)
        {
            if (source == null) yield break;
            mix.Level = volume * Mathf.SmoothStep(0f, 1f, elapsed / safeDuration);
            yield return null;
        }
        if (source != null) mix.Level = volume;
        fadeIn = null;
    }

    private void CancelFadeIn()
    {
        if (fadeIn != null) StopCoroutine(fadeIn);
        fadeIn = null;
        pendingStart = false;
    }

    public void Stop()
    {
        CancelFadeIn();
        if (source == null) return;
        mix.Level = 0f;
        source.Stop();
    }

    public static ScreenFadeLease BeginScreenFade() => new ScreenFadeLease();

    /// <summary>Owns the outgoing music until the screen transition has finished.</summary>
    public sealed class ScreenFadeLease : IDisposable
    {
        private readonly List<BackgroundMusicTrack> sources = new();
        private readonly List<float> startVolumes = new();
        private bool disposed;

        internal ScreenFadeLease()
        {
            Tracks.RemoveWhere(track => track == null || track.source == null);
            foreach (var track in Tracks)
            {
                track.CancelFadeIn();
                sources.Add(track);
                startVolumes.Add(track.mix.Level);
            }
            ActiveFades.Add(this);
        }

        public void SetProgress(float progress)
        {
            if (disposed) return;
            float remaining = 1f - Mathf.Clamp01(progress);
            for (int i = 0; i < sources.Count; i++)
            {
                var track = sources[i];
                if (track == null) continue;
                track.mix.Level = startVolumes[i] * remaining;
                if (remaining <= 0f) track.source.Stop();
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ActiveFades.Remove(this);
        }
    }
}
