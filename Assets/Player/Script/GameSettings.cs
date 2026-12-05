using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Keys the player may reassign. Movement, jump, dash, walk, interact and inventory stay fixed.</summary>
public enum GameKeyAction { SkillOne, SkillTwo, QuickSlot1, QuickSlot2, QuickSlot3 }

/// <summary>
/// Player options (소리 · 화면 · 조작 · 게임플레이). Stored in PlayerPrefs, never in the save file, so the save
/// format is untouched. Every getter returns the previous hard-coded behaviour until the player changes it.
/// Domain reload is off: statics are reset in SubsystemRegistration and read again on first use.
/// </summary>
public static class GameSettings
{
    private const string Prefix = "BehindTheGear.Settings.";

    /// <summary>Raised after any value changes (and after a reset). Subscribers are dropped on play start.</summary>
    public static event Action Changed;

    public static readonly Vector2Int[] Resolutions =
        { new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440) }; // 16:9 only
    public static readonly int[] FrameLimits = { 0, 30, 60, 120, 144 };       // 0 = no limit
    private static readonly Key[] DefaultKeys = { Key.Q, Key.E, Key.Digit1, Key.Digit2, Key.Digit3 };
    private static readonly float[] DialogueIntervalScales = { 1.6f, 1f, .5f }; // 느림 · 보통 · 빠름

    private static bool loaded;
    private static float master = 1f, music = 1f, sfx = 1f, ambience = 1f;
    private static float baseListenerVolume = 1f;
    private static int resolutionIndex, frameLimitIndex, dialogueSpeed = 1;
    private static bool fullscreen, vSync, defaultVSync, walkToggle;
    private static Vector2Int windowSizeBeforeFullscreen;
    private static bool damageNumbers = true, monsterHealthBars = true, screenEffects = true, gameCursor = true;
    private static readonly Key[] keys = new Key[DefaultKeys.Length];

    /// <summary>Resolution, window mode, v-sync and frame limit are applied only in a built player.</summary>
    public static bool DisplayApplies =>
#if UNITY_STANDALONE && !UNITY_EDITOR
        true;
#else
        false;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { loaded = false; Changed = null; windowSizeBeforeFullscreen = default; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        baseListenerVolume = AudioListener.volume;
        Application.quitting -= RestoreListenerVolume; Application.quitting += RestoreListenerVolume;
        EnsureLoaded(); ApplyAudio(); ApplyDisplay();
    }

    // ---------- Values ----------
    public static float MasterVolume { get { EnsureLoaded(); return master; } }
    public static float MusicVolume { get { EnsureLoaded(); return music; } }
    public static float SfxVolume { get { EnsureLoaded(); return sfx; } }
    public static float AmbienceVolume { get { EnsureLoaded(); return ambience; } }
    public static int ResolutionIndex { get { EnsureLoaded(); return resolutionIndex; } }
    public static bool Fullscreen { get { EnsureLoaded(); return fullscreen; } }
    public static bool VSync { get { EnsureLoaded(); return vSync; } }
    public static int FrameLimitIndex { get { EnsureLoaded(); return frameLimitIndex; } }
    public static bool WalkToggle { get { EnsureLoaded(); return walkToggle; } }
    public static int DialogueSpeed { get { EnsureLoaded(); return dialogueSpeed; } }
    /// <summary>Multiplier for the seconds between typed dialogue characters (1 = authored speed).</summary>
    public static float DialogueIntervalScale { get { EnsureLoaded(); return DialogueIntervalScales[dialogueSpeed]; } }
    public static bool ShowDamageNumbers { get { EnsureLoaded(); return damageNumbers; } }
    public static bool ShowMonsterHealthBars { get { EnsureLoaded(); return monsterHealthBars; } }
    public static bool ScreenEffects { get { EnsureLoaded(); return screenEffects; } }
    public static bool UseGameCursor { get { EnsureLoaded(); return gameCursor; } }

    public static void SetMasterVolume(float value) { EnsureLoaded(); master = Mathf.Clamp01(value); PlayerPrefs.SetFloat(Prefix + "Master", master); ApplyAudio(); Notify(); }
    public static void SetMusicVolume(float value) { EnsureLoaded(); music = Mathf.Clamp01(value); PlayerPrefs.SetFloat(Prefix + "Music", music); Notify(); }
    public static void SetSfxVolume(float value) { EnsureLoaded(); sfx = Mathf.Clamp01(value); PlayerPrefs.SetFloat(Prefix + "Sfx", sfx); Notify(); }
    public static void SetAmbienceVolume(float value) { EnsureLoaded(); ambience = Mathf.Clamp01(value); PlayerPrefs.SetFloat(Prefix + "Ambience", ambience); Notify(); }

    public static void SetResolutionIndex(int value)
    {
        EnsureLoaded();
        value = Mathf.Clamp(value, 0, Resolutions.Length - 1);
        if (!IsResolutionAvailable(value)) return;
        windowSizeBeforeFullscreen = default;
        resolutionIndex = value; PlayerPrefs.SetInt(Prefix + "Resolution", value); ApplyResolution(); Notify();
    }
    public static void SetFullscreen(bool value)
    {
        EnsureLoaded();
        if (fullscreen == value) return;
        if (DisplayApplies && value && !Screen.fullScreen && Screen.width > 0 && Screen.height > 0)
            windowSizeBeforeFullscreen = new Vector2Int(Screen.width, Screen.height);
        fullscreen = value;
        SetBool("Fullscreen", value);
        ApplyResolution();
        Notify();
    }

    public static void SetVSync(bool value) { EnsureLoaded(); vSync = value; SetBool("VSync", value); ApplyFramePacing(); Notify(); }
    public static void SetFrameLimitIndex(int value)
    {
        EnsureLoaded();
        frameLimitIndex = Mathf.Clamp(value, 0, FrameLimits.Length - 1);
        PlayerPrefs.SetInt(Prefix + "FrameLimit", frameLimitIndex); ApplyFramePacing(); Notify();
    }
    public static void SetWalkToggle(bool value) { EnsureLoaded(); walkToggle = value; SetBool("WalkToggle", value); Notify(); }
    public static void SetDialogueSpeed(int value)
    {
        EnsureLoaded();
        dialogueSpeed = Mathf.Clamp(value, 0, DialogueIntervalScales.Length - 1);
        PlayerPrefs.SetInt(Prefix + "DialogueSpeed", dialogueSpeed); Notify();
    }
    public static void SetShowDamageNumbers(bool value) { EnsureLoaded(); damageNumbers = value; SetBool("DamageNumbers", value); Notify(); }
    public static void SetShowMonsterHealthBars(bool value) { EnsureLoaded(); monsterHealthBars = value; SetBool("MonsterHealthBars", value); Notify(); }
    public static void SetScreenEffects(bool value) { EnsureLoaded(); screenEffects = value; SetBool("ScreenEffects", value); Notify(); }
    public static void SetUseGameCursor(bool value) { EnsureLoaded(); gameCursor = value; SetBool("GameCursor", value); Notify(); }

    /// <summary>Writes PlayerPrefs to disk. Called when the settings window closes.</summary>
    public static void Save() => PlayerPrefs.Save();

    // ---------- Display ----------
    /// <summary>The monitor can show this size (windowed needs it to fit the desktop).</summary>
    public static bool IsResolutionAvailable(int index)
    {
        if (index <= 0) return index == 0;
        if (index >= Resolutions.Length) return false;
        var monitor = MonitorSize();
        return Resolutions[index].x <= monitor.x && Resolutions[index].y <= monitor.y;
    }

    private static Vector2Int MonitorSize()
    {
#if UNITY_STANDALONE && !UNITY_EDITOR
        var monitor = Screen.mainWindowDisplayInfo;
        if (monitor.width > 0 && monitor.height > 0) return new Vector2Int(monitor.width, monitor.height);
#endif
        return new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);
    }

    // Request a 16:9 back buffer. Unity scales it uniformly into the full desktop window,
    // including overlay canvases and the input coordinate system. A 1024x768 display can use 1024x576.
    internal static Vector2Int FullscreenRenderSize(Vector2Int preferred, Vector2Int monitor)
    {
        int units = Mathf.Min(preferred.x / 16, preferred.y / 9);
        if (monitor.x >= 16 && monitor.y >= 9)
            units = Mathf.Min(units, Mathf.Min(monitor.x / 16, monitor.y / 9));
        return new Vector2Int(16 * units, 9 * units);
    }

    internal static void EnforceFullscreenResolution()
    {
        var size = FullscreenRenderSize(Resolutions[ResolutionIndex], MonitorSize());
        if (Screen.fullScreenMode != FullScreenMode.FullScreenWindow || Screen.width != size.x || Screen.height != size.y)
            Screen.SetResolution(size.x, size.y, FullScreenMode.FullScreenWindow);
    }

    /// <summary>False when a manually resized window differs from the selected preset.</summary>
    public static bool WindowMatchesResolution
    {
        get
        {
            EnsureLoaded();
            if (!DisplayApplies || fullscreen) return true;
            return Screen.width == Resolutions[resolutionIndex].x && Screen.height == Resolutions[resolutionIndex].y;
        }
    }

    /// <summary>Applies resolution, window mode, v-sync and frame limit. Also the startup call that used to force
    /// 1280x720 windowed (WindowsWindowedStartup); the defaults keep exactly that.</summary>
    public static void ApplyDisplay()
    {
        EnsureLoaded();
        ApplyResolution();
        ApplyFramePacing();
    }

    private static void ApplyResolution()
    {
#if UNITY_STANDALONE && !UNITY_EDITOR
        if (fullscreen) EnforceFullscreenResolution();
        else
        {
            var size = windowSizeBeforeFullscreen.x > 0 ? windowSizeBeforeFullscreen : Resolutions[resolutionIndex];
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
        }
#endif
    }

    private static void ApplyFramePacing()
    {
#if UNITY_STANDALONE && !UNITY_EDITOR
        QualitySettings.vSyncCount = vSync ? 1 : 0;
        Application.targetFrameRate = FrameLimits[frameLimitIndex] > 0 ? FrameLimits[frameLimitIndex] : -1;
#endif
    }

    // 전체 음량 scales the listener level the project started with, and that level is put back when play ends,
    // so playing in the editor never leaves the global volume changed.
    private static void ApplyAudio() => AudioListener.volume = baseListenerVolume * master;
    private static void RestoreListenerVolume() => AudioListener.volume = baseListenerVolume;

    // ---------- Keys ----------
    public static Key KeyFor(GameKeyAction action) { EnsureLoaded(); return keys[(int)action]; }
    public static string KeyLabel(GameKeyAction action) => KeyLabel(KeyFor(action));

    public static string KeyLabel(Key key)
    {
        if (key >= Key.A && key <= Key.Z) return ((char)('A' + (key - Key.A))).ToString();
        if (key >= Key.Digit1 && key <= Key.Digit9) return (1 + (key - Key.Digit1)).ToString();
        if (key == Key.Digit0) return "0";
        if (key >= Key.Numpad0 && key <= Key.Numpad9) return "Num" + (key - Key.Numpad0);
        return key.ToString();
    }

    /// <summary>Letters and number keys only; keys with a fixed job (WASD, F, I, K) cannot be assigned.</summary>
    public static bool IsBindable(Key key)
    {
        if (key == Key.W || key == Key.A || key == Key.S || key == Key.D || key == Key.F || key == Key.I || key == Key.K) return false;
        return (key >= Key.A && key <= Key.Z) || (key >= Key.Digit1 && key <= Key.Digit0) || (key >= Key.Numpad0 && key <= Key.Numpad9);
    }

    /// <summary>Assigns a key. A key already used by another changeable action swaps with it.</summary>
    public static bool TryRebind(GameKeyAction action, Key key)
    {
        EnsureLoaded();
        if (!IsBindable(key)) return false;
        int target = (int)action;
        for (int i = 0; i < keys.Length; i++)
            if (i != target && keys[i] == key) keys[i] = keys[target];
        keys[target] = key;
        SaveKeys(); Notify();
        return true;
    }

    public static bool IsPressed(Keyboard keyboard, GameKeyAction action) => keyboard != null && keyboard[KeyFor(action)].isPressed;
    public static bool WasPressed(Keyboard keyboard, GameKeyAction action) => keyboard != null && keyboard[KeyFor(action)].wasPressedThisFrame;

    /// <summary>Quick slot key. A number-row key also answers to the same number on the numpad (as before),
    /// unless that numpad key was given to another action.</summary>
    public static bool QuickSlotPressed(Keyboard keyboard, int slot)
    {
        if (keyboard == null || slot < 0 || slot > 2) return false;
        Key key = KeyFor(GameKeyAction.QuickSlot1 + slot);
        if (keyboard[key].wasPressedThisFrame) return true;
        Key twin = key >= Key.Digit1 && key <= Key.Digit9 ? Key.Numpad1 + (key - Key.Digit1)
            : key == Key.Digit0 ? Key.Numpad0 : Key.None;
        if (twin == Key.None || Array.IndexOf(keys, twin) >= 0) return false;
        return keyboard[twin].wasPressedThisFrame;
    }

    // ---------- Reset (per tab of the settings window) ----------
    public static void ResetAudio()
    {
        EnsureLoaded();
        master = music = sfx = ambience = 1f;
        foreach (string name in new[] { "Master", "Music", "Sfx", "Ambience" }) PlayerPrefs.DeleteKey(Prefix + name);
        ApplyAudio(); Notify();
    }

    public static void ResetDisplay()
    {
        EnsureLoaded();
        foreach (string name in new[] { "Resolution", "Fullscreen", "VSync", "FrameLimit" }) PlayerPrefs.DeleteKey(Prefix + name);
        windowSizeBeforeFullscreen = default;
        resolutionIndex = 0; fullscreen = false; frameLimitIndex = 0; vSync = defaultVSync;
        ApplyDisplay(); Notify();
    }

    public static void ResetControls()
    {
        EnsureLoaded();
        Array.Copy(DefaultKeys, keys, keys.Length);
        walkToggle = false;
        for (int i = 0; i < keys.Length; i++) PlayerPrefs.DeleteKey(Prefix + "Key" + i);
        PlayerPrefs.DeleteKey(Prefix + "WalkToggle");
        Notify();
    }

    public static void ResetGameplay()
    {
        EnsureLoaded();
        dialogueSpeed = 1; damageNumbers = monsterHealthBars = screenEffects = gameCursor = true;
        foreach (string name in new[] { "DialogueSpeed", "DamageNumbers", "MonsterHealthBars", "ScreenEffects", "GameCursor" })
            PlayerPrefs.DeleteKey(Prefix + name);
        Notify();
    }

    // ---------- Storage ----------
    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        master = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 1f));
        music = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Music", 1f));
        sfx = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Sfx", 1f));
        ambience = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Ambience", 1f));
        resolutionIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Resolution", 0), 0, Resolutions.Length - 1);
        if (!IsResolutionAvailable(resolutionIndex)) resolutionIndex = 0; // e.g. the save came from a larger monitor
        fullscreen = GetBool("Fullscreen", false);
        // Until the player chooses, v-sync stays whatever the build's quality level uses.
        defaultVSync = QualitySettings.vSyncCount > 0; // read before ApplyDisplay ever changes it
        vSync = GetBool("VSync", defaultVSync);
        frameLimitIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "FrameLimit", 0), 0, FrameLimits.Length - 1);
        walkToggle = GetBool("WalkToggle", false);
        dialogueSpeed = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "DialogueSpeed", 1), 0, DialogueIntervalScales.Length - 1);
        damageNumbers = GetBool("DamageNumbers", true);
        monsterHealthBars = GetBool("MonsterHealthBars", true);
        screenEffects = GetBool("ScreenEffects", true);
        gameCursor = GetBool("GameCursor", true);
        LoadKeys();
    }

    private static void LoadKeys()
    {
        bool valid = true;
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = (Key)PlayerPrefs.GetInt(Prefix + "Key" + i, (int)DefaultKeys[i]);
            if (!IsBindable(keys[i])) valid = false;
            for (int j = 0; j < i; j++) if (keys[j] == keys[i]) valid = false;
        }
        // A broken or duplicated stored binding falls back to the defaults for this run; nothing is overwritten.
        if (!valid) Array.Copy(DefaultKeys, keys, keys.Length);
    }

    private static void SaveKeys()
    {
        for (int i = 0; i < keys.Length; i++) PlayerPrefs.SetInt(Prefix + "Key" + i, (int)keys[i]);
    }

    private static bool GetBool(string name, bool fallback) => PlayerPrefs.GetInt(Prefix + name, fallback ? 1 : 0) != 0;
    private static void SetBool(string name, bool value) => PlayerPrefs.SetInt(Prefix + name, value ? 1 : 0);
    private static void Notify() => Changed?.Invoke();
}
