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
    private Coroutine fadeIn;
    private bool pendingStart;
    private float settledVolume = -1f; // authored level once the fade-in has finished; -1 while fading or stopped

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
        Tracks.Add(track);
        return track;
    }

    private void OnEnable() { if (source != null) Tracks.Add(this); GameSettings.Changed -= ApplyVolumeSetting; GameSettings.Changed += ApplyVolumeSetting; }
    private void OnDisable() { CancelFadeIn(); Tracks.Remove(this); GameSettings.Changed -= ApplyVolumeSetting; }
    private void OnDestroy() { CancelFadeIn(); Tracks.Remove(this); GameSettings.Changed -= ApplyVolumeSetting; }

    // 설정 > 소리 > 배경음: a track that has finished fading in follows the slider at once.
    private void ApplyVolumeSetting()
    {
        if (source != null && settledVolume >= 0f && !IsTransitionActive) source.volume = settledVolume * GameSettings.MusicVolume;
    }

    public void PlayLoop(AudioClip clip, float fadeInSeconds, float targetVolume = 1f)
    {
        if (source == null || clip == null || IsTransitionActive) return;
        if (source.clip == clip && IsPlaying) return;
        CancelFadeIn();
        source.Stop();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.volume = 0f;
        settledVolume = -1f;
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
            source.volume = volume * GameSettings.MusicVolume * Mathf.SmoothStep(0f, 1f, elapsed / safeDuration);
            yield return null;
        }
        if (source != null) { source.volume = volume * GameSettings.MusicVolume; settledVolume = volume; }
        fadeIn = null;
    }

    private void CancelFadeIn()
    {
        if (fadeIn != null) StopCoroutine(fadeIn);
        fadeIn = null;
        pendingStart = false;
        if (fadeOut != null) StopCoroutine(fadeOut);
        fadeOut = null;
    }

    private Coroutine fadeOut;
    public bool IsFadingOut => fadeOut != null;

    /// <summary>Fades the playing song to silence and stops it (Forest -> Volt fight and back). Calling it again while
    /// it runs does nothing. Unscaled time: it also runs during the cutscene's slow motion.</summary>
    public void FadeOut(float seconds)
    {
        if (source == null || fadeOut != null || !IsPlaying || IsTransitionActive) return;
        if (fadeIn != null) StopCoroutine(fadeIn);
        fadeIn = null;
        pendingStart = false;
        settledVolume = -1f;
        fadeOut = StartCoroutine(FadeOutRoutine(Mathf.Max(.01f, seconds)));
    }

    private IEnumerator FadeOutRoutine(float seconds)
    {
        float from = source.volume;
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
        {
            if (source == null) yield break;
            source.volume = from * (1f - Mathf.SmoothStep(0f, 1f, elapsed / seconds));
            yield return null;
        }
        fadeOut = null;
        if (source == null) yield break;
        source.volume = 0f;
        source.Stop();
    }

    public void Stop()
    {
        CancelFadeIn();
        settledVolume = -1f;
        if (source == null) return;
        source.volume = 0f;
        source.Stop();
    }

    public static ScreenFadeLease BeginScreenFade() => new ScreenFadeLease();

    /// <summary>Owns the outgoing music until the screen transition has finished.</summary>
    public sealed class ScreenFadeLease : IDisposable
    {
        private readonly List<AudioSource> sources = new();
        private readonly List<float> startVolumes = new();
        private bool disposed;

        internal ScreenFadeLease()
        {
            Tracks.RemoveWhere(track => track == null || track.source == null);
            foreach (var track in Tracks)
            {
                track.CancelFadeIn();
                track.settledVolume = -1f; // the screen fade owns the level from here
                sources.Add(track.source);
                startVolumes.Add(track.source.volume);
            }
            ActiveFades.Add(this);
        }

        public void SetProgress(float progress)
        {
            if (disposed) return;
            float remaining = 1f - Mathf.Clamp01(progress);
            for (int i = 0; i < sources.Count; i++)
            {
                var audioSource = sources[i];
                if (audioSource == null) continue;
                audioSource.volume = startVolumes[i] * remaining;
                if (remaining <= 0f) audioSource.Stop();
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
