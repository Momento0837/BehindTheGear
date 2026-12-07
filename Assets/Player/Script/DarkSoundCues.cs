using System.Collections.Generic;
using UnityEngine;

/// <summary>Inventory, stat upgrade, and experience sounds.</summary>
public sealed class DarkSoundCues : MonoBehaviour
{
    private const string Folder = "Audio/SFX/Dark";
    private const int Voices = 10;
    private static DarkSoundCues instance;
    private readonly Dictionary<string, AudioClip[]> groups = new();
    private readonly Dictionary<string, int> lastVariant = new();
    private AudioSource[] voices;
    private int nextVoice;
    private static readonly int[] PickupSemitones = { 0, 2, 3, 5, 7 };
    private int pickupStep;
    private float lastPickupAt = -10f;
    private float levelUpAt = -10f;
    private AudioSource levelUpSource;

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
            if (!key.StartsWith("UI_", System.StringComparison.Ordinal) && key != "Exp_Pickup" && key != "Level_Up") continue;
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

    // Numbered variants share a cue (UI_Hover_03 -> UI_Hover).
    private static string GroupOf(string clipName)
    {
        int cut = clipName.LastIndexOf('_');
        return cut > 0 && int.TryParse(clipName.Substring(cut + 1), out _) ? clipName.Substring(0, cut) : clipName;
    }

    public static void PlayExperiencePickup()
    {
        var cues = Ensure();
        if (cues == null) return;
        float now = Time.unscaledTime;
        cues.pickupStep = now - cues.lastPickupAt <= .6f ? Mathf.Min(cues.pickupStep + 1, PickupSemitones.Length - 1) : 0;
        cues.lastPickupAt = now;
        float pitch = Mathf.Pow(2f, PickupSemitones[cues.pickupStep] / 12f);
        float volume = Mathf.Lerp(.35f, 1f, (now - cues.levelUpAt) / .9f);
        cues.Play("Exp_Pickup", .65f * volume, pitch, jitter: false);
    }

    public static void PlayLevelUp()
    {
        var cues = Ensure();
        if (cues == null || !cues.groups.TryGetValue("Level_Up", out var clips) || clips.Length == 0) return;
        cues.levelUpAt = Time.unscaledTime;
        cues.levelUpSource.Stop();
        cues.levelUpSource.PlayOneShot(clips[0], GameSettings.SfxVolume);
    }

    // Inventory window (Tools/Audio/synth_sfx_ui.py): stat "+" / "-", equipping, and the upgrade count-up.
    public static void PlayStatUp() => Ensure()?.Play("UI_Stat_Up", .7f, 1f);
    public static void PlayStatDown() => Ensure()?.Play("UI_Stat_Down", .6f, 1f);
    private static void PlayEquip() => Ensure()?.Play("UI_Equip", .8f, 1f);
    private static void PlayUnequip() => Ensure()?.Play("UI_Unequip", .7f, 1f);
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

}
