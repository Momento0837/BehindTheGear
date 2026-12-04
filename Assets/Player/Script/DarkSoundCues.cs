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
    /// <summary>Playback pitch of the wildcat's hit / death voices (1 = the WAV as recorded). Below 1 sounds lower and
    /// less cute; the usual +-5% variation still applies on top. The WAV files are not changed.</summary>
    public static float WildcatPitch = .4f;

    private static DarkSoundCues instance;
    private readonly Dictionary<string, AudioClip[]> groups = new();
    private readonly Dictionary<string, int> lastVariant = new();
    private readonly Dictionary<int, float> lastHitAt = new();
    private AudioSource[] voices;
    private AudioSource stingSource;
    private AudioSource finaleSource;   // 볼트's death: its own source, so pickup / hit voices never cut the rifle drop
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
        finaleSource = CreateSource("Finale", 50);
        levelUpSource = CreateSource("Level Up", 40);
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
        cues.Play(group, (quiet ? .45f : .8f) * DistanceGain(position), set == MonsterSoundSet.Wildcat ? WildcatPitch : 1f);
    }

    public static void PlayMonsterDeath(MonsterSoundSet set, Vector3 position)
    {
        var cues = Ensure();
        if (cues == null) return;
        if (set == MonsterSoundSet.Volt)
        {
            // The end of the fight: always heard (at least 75 %), on a source nothing else uses.
            if (cues.groups.TryGetValue("Volt_Death", out var clips) && clips.Length > 0)
                cues.finaleSource.PlayOneShot(clips[0], Mathf.Max(.75f, DistanceGain(position)) * GameSettings.SfxVolume);
            return;
        }
        cues.Play(set == MonsterSoundSet.Wildcat ? "Wildcat_Death" : "Gang_Death", DistanceGain(position),
            set == MonsterSoundSet.Wildcat ? WildcatPitch : 1f);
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
        cues.Play(kind == RewardPickup.Kind.Coin ? "Coin_Pickup" : "Exp_Pickup", .65f * cues.PickupDuck(now), pitch, jitter: false);
    }

    /// <summary>Level up. Its own source (like 볼트's death), so a burst of pickups never cuts it; the coin / EXP
    /// pickups right after it are played softer for a moment (LevelUpDuck) so the level-up is not buried under them.</summary>
    public static void PlayLevelUp()
    {
        var cues = Ensure();
        if (cues == null || !cues.groups.TryGetValue("Level_Up", out var clips) || clips.Length == 0) return;
        cues.levelUpAt = Time.unscaledTime;
        cues.levelUpSource.Stop();
        cues.levelUpSource.PlayOneShot(clips[0], GameSettings.SfxVolume);
    }

    private const float LevelUpDuckSeconds = .9f, LevelUpDuck = .35f;
    private float levelUpAt = -10f;
    private AudioSource levelUpSource;
    // 0.35 right after a level-up, easing back to 1 over LevelUpDuckSeconds.
    private float PickupDuck(float now) => Mathf.Lerp(LevelUpDuck, 1f, Mathf.Clamp01((now - levelUpAt) / LevelUpDuckSeconds));

    // Inventory window (Tools/Audio/synth_sfx_ui.py): stat "+" / "-", equipping, and the upgrade count-up.
    public static void PlayStatUp() => Ensure()?.Play("UI_Stat_Up", .7f, 1f);
    public static void PlayStatDown() => Ensure()?.Play("UI_Stat_Down", .6f, 1f);
    public static void PlayEquip() => Ensure()?.Play("UI_Equip", .8f, 1f);
    public static void PlayUnequip() => Ensure()?.Play("UI_Unequip", .7f, 1f);
    /// <summary>One tick per number while a stat value counts up; step raises the pitch a little each time.</summary>
    public static void PlayCountTick(int step) => Ensure()?.Play("UI_Count_Tick", .55f, Mathf.Pow(2f, Mathf.Min(step, 7) / 12f), jitter: false);
    public static void PlayUpgradeChime() => Ensure()?.Play("UI_Upgrade_Chime", .8f, 1f, jitter: false);
    /// <summary>"쭈룩": the number wheel spun once when a stat value changes, rising (up) or sinking (down); step 1 is
    /// the sound as made, higher steps lift the pitch a little.</summary>
    public static void PlayCountRoll(bool up, int step) =>
        Ensure()?.Play(up ? "UI_Count_Up" : "UI_Count_Down", .95f, Mathf.Pow(2f, (up ? 1 : -1) * Mathf.Min(step - 1, 6) / 12f), jitter: false);
    /// <summary>The pointer passing over an inventory / equipment slot: a soft, short tick. Sweeping across many slots
    /// quickly plays at most one every 45 ms, and the pitch wanders a little so a sweep does not sound like a buzz.</summary>
    public static void PlaySlotHover()
    {
        var cues = Ensure();
        if (cues == null || Time.unscaledTime - cues.lastHoverAt < .045f) return;
        cues.lastHoverAt = Time.unscaledTime;
        cues.Play("UI_Hover", .45f, Random.Range(.96f, 1.06f), jitter: false);
    }
    private float lastHoverAt = -10f;

    /// <summary>Putting on (on = true) or taking off an item: cloth pieces (the worn cloak, Tattered_Cloak / "망토")
    /// sound like fabric swung round the shoulders and settling; everything else like leather.</summary>
    public static void PlayEquipFor(InventoryItemDefinition item, bool on)
    {
        bool cloth = item != null && ((item.ItemId != null && item.ItemId.IndexOf("Cloak", System.StringComparison.OrdinalIgnoreCase) >= 0)
            || (item.DisplayName != null && item.DisplayName.Contains("망토")));
        if (cloth) Ensure()?.Play(on ? "UI_Equip_Cloth" : "UI_Unequip_Cloth", on ? .9f : .8f, 1f);
        else if (on) PlayEquip();
        else PlayUnequip();
    }

    /// <summary>Stat "-": two muted brass notes falling, the sad twin of the upgrade chime.</summary>
    public static void PlayDowngrade() => Ensure()?.Play("UI_Downgrade", .8f, 1f, jitter: false);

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
