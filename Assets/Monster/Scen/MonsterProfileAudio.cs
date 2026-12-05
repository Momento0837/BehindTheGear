using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum MonsterSoundSet { Gang, Wildcat, Volt }

/// <summary>Only the imported enemy voices; existing player, GangB, UI and ambient audio remain unchanged.</summary>
public static class MonsterProfileAudio
{
    private static readonly Dictionary<string, AudioClip[]> clips = new();
    private static readonly Dictionary<string, int> lastVariant = new();
    private static readonly Dictionary<int, float> lastHit = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { clips.Clear(); lastVariant.Clear(); lastHit.Clear(); }

    public static void PlayMonsterHit(MonsterSoundSet set, Vector3 position, Object owner, bool quiet = false)
    {
        if (owner != null)
        {
            int id = owner.GetInstanceID();
            if (lastHit.TryGetValue(id, out float at) && Time.unscaledTime - at < .12f) return;
            if (lastHit.Count > 64) lastHit.Clear();
            lastHit[id] = Time.unscaledTime;
        }
        Play(set == MonsterSoundSet.Wildcat ? "Wildcat_Hit" : "Volt_Hit", position,
            quiet ? .45f : .8f, set == MonsterSoundSet.Wildcat ? .4f : 1f);
    }

    public static void PlayMonsterDeath(MonsterSoundSet set, Vector3 position) =>
        Play(set == MonsterSoundSet.Wildcat ? "Wildcat_Death" : "Volt_Death", position,
            1f, set == MonsterSoundSet.Wildcat ? .4f : 1f);

    public static void PlayCue(string group, float gain = 1f) =>
        Play(group, PlayerTargetRegistry.Current != null ? PlayerTargetRegistry.Current.position : Vector3.zero, gain, 1f);

    private static void Play(string group, Vector3 position, float gain, float pitch)
    {
        if (!clips.TryGetValue(group, out var pool))
        {
            pool = Resources.LoadAll<AudioClip>("Audio/SFX/Dark")
                .Where(c => c.name == group || c.name.StartsWith(group + "_"))
                .OrderBy(c => c.name).ToArray();
            clips[group] = pool;
        }
        if (pool.Length == 0) return;
        int index = Random.Range(0, pool.Length);
        if (pool.Length > 1 && lastVariant.TryGetValue(group, out int last) && index == last)
            index = (index + 1) % pool.Length;
        lastVariant[group] = index;
        var listener = PlayerTargetRegistry.Current;
        float distance = listener != null ? Vector2.Distance(position, listener.position) : 0f;
        float attenuation = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 18f, distance));
        if (attenuation <= 0f) return;
        var host = new GameObject("Enemy Voice " + group);
        var source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        source.pitch = pitch * Random.Range(.95f, 1.05f);
        source.PlayOneShot(pool[index], Mathf.Clamp01(gain * attenuation * Random.Range(.9f, 1.1f)) * GameSettings.SfxVolume);
        Object.Destroy(host, pool[index].length / Mathf.Max(.01f, source.pitch) + .1f);
    }
}
