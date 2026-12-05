using UnityEngine;

/// <summary>Composes a track's authored level (including fades) with the player's channel setting.</summary>
public sealed class GameAudioVolume : MonoBehaviour
{
    public enum Channel { Music, Ambience, Effects }

    private AudioSource source;
    private Channel channel;
    private float level;
    public float Level
    {
        get => level;
        set { level = Mathf.Clamp01(value); Apply(); }
    }

    public static GameAudioVolume Bind(AudioSource source, Channel channel)
    {
        foreach (var existing in source.GetComponents<GameAudioVolume>())
            if (existing.source == source) return existing;
        var binding = source.gameObject.AddComponent<GameAudioVolume>();
        binding.source = source;
        binding.channel = channel;
        binding.Level = source.volume;
        return binding;
    }

    private void OnEnable() { GameSettings.Changed += Apply; Apply(); }
    private void OnDisable() => GameSettings.Changed -= Apply;

    private void Apply()
    {
        if (source == null) return;
        float multiplier = channel switch
        {
            Channel.Music => GameSettings.MusicVolume,
            Channel.Ambience => GameSettings.AmbienceVolume,
            _ => GameSettings.SfxVolume
        };
        source.volume = level * multiplier;
    }
}
