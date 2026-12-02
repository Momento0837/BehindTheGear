using System.Collections.Generic;
using UnityEngine;

/// <summary>Which voice set a monster uses for its hit / death sounds (MonsterProfile.soundSet).</summary>
public enum MonsterSoundSet { Gang, Wildcat, Volt }

/// <summary>
/// The dark-tone effects in Resources/Audio/SFX/Dark (made by Tools/Audio/synth_sfx_dark.py): monster hits and deaths,
/// pickups, level up, the Volt cutscene's ricochet / casing, and the reveal sting.
/// Plan: Docs/ForestVoltEntrance_Music_Sfx_Plan.md section C.
/// Each play picks a variant that is not the previous one, with pitch +-5% and volume +-10%.
/// Monster sounds fade with distance from the view centre the same way monster footsteps do (3 .. 18 units).
/// </summary>
public sealed class DarkSoundCues : MonoBehaviour
{
    private const string Folder = "Audio/SFX/Dark";
    private const int Voices = 10;
    private const float HitInterval = .12f;      // one monster never stacks hit voices closer than this
    private const float ChainReset = .6f;        // pickups this close together climb the scale
    private static readonly int[] MinorSteps = { 0, 2, 3, 5, 7 }; // D E F G A - natural minor, never a major run

    private static DarkSoundCues instance;
    private readonly Dictionary<string, AudioClip[]> groups = new();
    private readonly Dictionary<string, int> lastVariant = new();
    private readonly Dictionary<int, float> lastHitAt = new();
    private AudioSource[] voices;
    private AudioSource stingSource;
    private int nextVoice;
    private float lastPickupAt = -10f;
    private int pickupChain;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    private static DarkSoundCues Ensure()
    {
        if (instance == null && Application.isPlaying)
            new GameObject("Dark Sound Cues").AddComponent<DarkSoundCues>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        var byGroup = new Dictionary<string, List<AudioClip>>();
        foreach (var clip in Resources.LoadAll<AudioClip>(Folder))
        {
            string key = GroupOf(clip.name);
            if (!byGroup.TryGetValue(key, out var list)) byGroup[key] = list = new List<AudioClip>();
            list.Add(clip);
        }
        foreach (var pair in byGroup)
        {
            pair.Value.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            groups[pair.Key] = pair.Value.ToArray();
            foreach (var clip in pair.Value) if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        }
        voices = new AudioSource[Voices];
        for (int i = 0; i < Voices; i++) voices[i] = CreateSource("Voice " + i, 100);
        stingSource = CreateSource("Sting", 60);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private AudioSource CreateSource(string label, int priority)
    {
        var child = new GameObject(label);
        child.transform.SetParent(transform, false);
        var source = child.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        source.priority = priority;
        return source;
    }

    // "Gang_Hit_03" -> "Gang_Hit"; "Volt_Death" -> "Volt_Death"
    private static string GroupOf(string clipName)
    {
        int cut = clipName.LastIndexOf('_');
        return cut > 0 && int.TryParse(clipName.Substring(cut + 1), out _) ? clipName.Substring(0, cut) : clipName;
    }

    // ------------------------------------------------------------------ public cues

    /// <summary>A monster is hit (not the killing blow: that plays only the death). quiet: poison ticks and other
    /// non-impact damage use a softer voice.</summary>
    public static void PlayMonsterHit(MonsterSoundSet set, Vector3 position, Object owner, bool quiet = false)
    {
        var cues = Ensure();
        if (cues == null) return;
        if (owner != null)
        {
            int id = owner.GetInstanceID();
            if (cues.lastHitAt.TryGetValue(id, out float at) && Time.unscaledTime - at < HitInterval) return;
            cues.lastHitAt[id] = Time.unscaledTime;
            if (cues.lastHitAt.Count > 64) cues.lastHitAt.Clear();
        }
        string group = set switch { MonsterSoundSet.Wildcat => "Wildcat_Hit", MonsterSoundSet.Volt => "Volt_Hit", _ => "Gang_Hit" };
        cues.Play(group, (quiet ? .45f : .8f) * DistanceGain(position), 1f);
    }

    public static void PlayMonsterDeath(MonsterSoundSet set, Vector3 position)
    {
        string group = set switch { MonsterSoundSet.Wildcat => "Wildcat_Death", MonsterSoundSet.Volt => "Volt_Death", _ => "Gang_Death" };
        Ensure()?.Play(group, DistanceGain(position), 1f);
    }

    /// <summary>Coin / EXP picked up in quick succession step up D minor (D E F G A); a 0.6 s gap starts over.</summary>
    public static void PlayPickup(RewardPickup.Kind kind, Vector3 position)
    {
        var cues = Ensure();
        if (cues == null) return;
        if (kind == RewardPickup.Kind.ActionPoint) { cues.Play("AP_Pickup", .7f, 1f); return; }
        float now = Time.unscaledTime;
        cues.pickupChain = now - cues.lastPickupAt <= ChainReset ? Mathf.Min(cues.pickupChain + 1, MinorSteps.Length - 1) : 0;
        cues.lastPickupAt = now;
        float pitch = Mathf.Pow(2f, MinorSteps[cues.pickupChain] / 12f);
        cues.Play(kind == RewardPickup.Kind.Coin ? "Coin_Pickup" : "Exp_Pickup", .65f, pitch, jitter: false);
    }

    public static void PlayLevelUp() => Ensure()?.Play("Level_Up", 1f, 1f, jitter: false);

    /// <summary>Cutscene one-shots heard in full: "Bullet_Ricochet", "Shell_Casing".</summary>
    public static void PlayCue(string group, float volume = 1f) => Ensure()?.Play(group, volume, 1f);

    /// <summary>The title-card sting is music: it follows the music volume setting.</summary>
    public static void PlayVoltRevealSting()
    {
        var cues = Ensure();
        if (cues == null) return;
        var library = Resources.Load<GameSoundLibrary>("Audio/GameSoundLibrary");
        if (library == null || library.voltRevealSting == null) return;
        cues.stingSource.Stop();
        cues.stingSource.PlayOneShot(library.voltRevealSting, library.voltRevealStingVolume * GameSettings.MusicVolume);
    }

    // ------------------------------------------------------------------ playback

    private void Play(string group, float volume, float pitch, bool jitter = true)
    {
        if (volume <= 0f || !groups.TryGetValue(group, out var clips) || clips.Length == 0) return;
        int pick = 0;
        if (clips.Length > 1)
        {
            int previous = lastVariant.TryGetValue(group, out int last) ? last : -1;
            pick = Random.Range(0, clips.Length - (previous >= 0 ? 1 : 0));
            if (previous >= 0 && pick >= previous) pick++; // never the same variant twice in a row
        }
        lastVariant[group] = pick;
        var source = voices[nextVoice];
        nextVoice = (nextVoice + 1) % voices.Length;
        source.Stop();
        source.pitch = pitch * (jitter ? Random.Range(.95f, 1.05f) : 1f);
        source.PlayOneShot(clips[pick], Mathf.Clamp01(volume * (jitter ? Random.Range(.9f, 1.1f) : 1f)) * GameSettings.SfxVolume);
    }

    // Same curve as MonsterFollowController.PlayMovementSound, measured from the view centre (where 이든 is).
    private static float DistanceGain(Vector3 position)
    {
        var view = Camera.main;
        if (view == null) return 1f;
        float distance = Vector2.Distance(position, view.transform.position);
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 18f, distance));
    }
}
