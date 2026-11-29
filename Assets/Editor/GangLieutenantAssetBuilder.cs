using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Builds the gang lieutenant's animation clips, its 8-state controller and its MonsterProfile from the sprite sheets
/// written by Tools/GangLieutenantArt/lieutenant_import.py. Menu: Tools/Monster/Build Gang Lieutenant Assets.
/// Safe to run again: existing assets are updated in place (their GUIDs and any tuned profile values are kept).
/// State and clip names are exactly Idle/Walk/Attack/Damaged/Dead/Aim/Fire/Reload/Guard: MonsterFollowController plays
/// states by name and looks clip lengths up by clip name. Clip timing follows the GangB clips (60 fps).
/// Plan: Docs/GangLieutenantPlan.md §3.1.
/// </summary>
public static class GangLieutenantAssetBuilder
{
    private const string Folder = "Assets/!Animation/GangLieutenant";
    private const string SheetFolder = Folder + "/SpriteSheet";
    private const string ControllerPath = Folder + "/GangLieutenant.controller";
    private const string ProfilePath = "Assets/Resources/Monsters/GangLieutenant.asset";
    private const string RifleProfilePath = "Assets/Resources/Monsters/GangLieutenantRifle.asset";

    private sealed class ClipSpec
    {
        public string State;
        public bool Loop;
        public (float time, int sprite)[] Keys;      // the last key repeats the final sprite and sets the clip length
        public (float time, string function, float value)[] Events = System.Array.Empty<(float, string, float)>();
    }

    private static readonly ClipSpec[] Specs =
    {
        new() { State = "Idle", Loop = true, Keys = new[] { (0f, 0), (14 / 60f, 1), (28 / 60f, 2), (42 / 60f, 2) } },
        new() { State = "Walk", Loop = true, Keys = new[] { (0f, 0), (42 / 60f, 1), (85 / 60f, 1) },
            Events = new[] { (0f, "OnFootstepContact", 0f), (42 / 60f, "OnFootstepContact", 0f) } },
        // 0 knife drawn, 1 raised, 2 thrust (hit) - same timing as the gang's punch
        new() { State = "Attack", Keys = new[] { (0f, 0), (14 / 60f, 1), (34 / 60f, 2), (51 / 60f, 2) },
            Events = new[] { (34 / 60f, "ApplyAttackHit", 0f) } },
        new() { State = "Damaged", Keys = new[] { (0f, 0), (12 / 60f, 1), (24 / 60f, 2), (40 / 60f, 2) } },
        new() { State = "Dead", Keys = new[] { (0f, 0), (8 / 60f, 1), (17 / 60f, 2), (23 / 60f, 3), (32 / 60f, 4), (40 / 60f, 5), (79 / 60f, 5) },
            Events = new[] { (32 / 60f, "OnDeathLanding", 1f) } },
        new() { State = "Aim", Loop = true, Keys = new[] { (0f, 0), (30 / 60f, 0) } },
        // 0 muzzle flash, 1 recoil + smoke
        new() { State = "Fire", Keys = new[] { (0f, 0), (4 / 60f, 1), (18 / 60f, 1) } },
        // 0 bolt open (casing out), 1 bolt home
        new() { State = "Reload", Keys = new[] { (0f, 0), (36 / 60f, 1), (72 / 60f, 1) } },
        // 0 braced, 1 the blow lands (rifle knocked back, spark), back to braced
        new() { State = "Guard", Keys = new[] { (0f, 1), (6 / 60f, 0), (21 / 60f, 0) } },
    };

    [MenuItem("Tools/Monster/Build Gang Lieutenant Assets")]
    public static void Build()
    {
        var problems = new List<string>();
        var clips = new Dictionary<string, AnimationClip>();
        foreach (var spec in Specs)
        {
            var clip = BuildClip(spec, problems);
            if (clip != null) clips[spec.State] = clip;
        }
        if (problems.Count > 0)
        {
            Debug.LogError("[Lieutenant] 에셋을 만들지 못했습니다:\n - " + string.Join("\n - ", problems));
            return;
        }
        var controller = BuildController(clips);
        var profile = BuildProfile(controller);
        if (AssetDatabase.LoadAssetAtPath<MonsterRifleProfile>(RifleProfilePath) == null)   // keep tuned values
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<MonsterRifleProfile>(), RifleProfilePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Lieutenant] 빌드 완료: 클립 {clips.Count}개, 컨트롤러 상태 {controller.layers[0].stateMachine.states.Length}개, "
            + $"프로필 '{profile.displayName}' (rank {profile.rank}, HP bar {profile.healthBarWidthPixels}x{profile.healthBarHeightPixels})");
    }

    private static Sprite[] LoadSprites(string state)
    {
        string path = $"{SheetFolder}/GangLieutenant_{state}.png";
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
            .OrderBy(s => int.Parse(s.name.Substring(s.name.LastIndexOf('_') + 1))).ToArray();
    }

    private static AnimationClip BuildClip(ClipSpec spec, List<string> problems)
    {
        var sprites = LoadSprites(spec.State);
        int needed = spec.Keys.Max(k => k.sprite) + 1;
        if (sprites.Length < needed)
        {
            problems.Add($"{spec.State}: 스프라이트 {sprites.Length}개 (필요 {needed}개). lieutenant_import.py 실행 후 Unity가 임포트했는지 확인");
            return null;
        }
        string path = $"{Folder}/{spec.State}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        bool created = clip == null;
        if (created) clip = new AnimationClip();
        clip.ClearCurves();
        clip.frameRate = 60f;
        var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
        var keys = spec.Keys.Select(k => new ObjectReferenceKeyframe { time = k.time, value = sprites[k.sprite] }).ToArray();
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = spec.Loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AnimationUtility.SetAnimationEvents(clip, spec.Events
            .Select(e => new AnimationEvent { time = e.time, functionName = e.function, floatParameter = e.value }).ToArray());
        if (created) AssetDatabase.CreateAsset(clip, path);
        else EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        var machine = controller.layers[0].stateMachine;
        float y = 0f;
        foreach (var spec in Specs)
        {
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == spec.State);
            if (state == null) state = machine.AddState(spec.State, new Vector3(300f, y, 0f));
            state.motion = clips[spec.State];
            state.writeDefaultValues = true;
            if (spec.State == "Idle") machine.defaultState = state;
            y += 60f;
        }
        EditorUtility.SetDirty(controller);
        return controller;
    }

    // Starting values from the plan (§3.3). An existing profile keeps whatever was tuned in the Inspector;
    // only the controller reference is refreshed.
    private static MonsterProfile BuildProfile(AnimatorController controller)
    {
        var profile = AssetDatabase.LoadAssetAtPath<MonsterProfile>(ProfilePath);
        if (profile != null)
        {
            profile.animatorController = controller;
            EditorUtility.SetDirty(profile);
            return profile;
        }
        profile = ScriptableObject.CreateInstance<MonsterProfile>();
        profile.displayName = "갱단 부두목 볼트";
        profile.rank = MonsterRank.Elite;
        profile.maxHealth = 80;            // fallback when the player's damage is unknown
        profile.playerHitsToKill = 8;      // gang x2 -> lieutenant x8
        profile.attackPower = 13;          // knife: player defence 11 -> 2 damage
        profile.moveSpeed = 4.2f;
        profile.attackRecovery = .8f;
        profile.lunge = false;
        profile.animatorController = controller;
        profile.visualScale = 1f;          // never a fractional scale on top of the gang's own
        profile.showHealthBar = true;
        profile.healthBarWidthPixels = 24;
        profile.healthBarHeightPixels = 2;
        profile.healthBarRankMark = true;
        profile.sortingOrder = 1;          // same as the gang; wildcats (10) draw in front
        profile.keepSpacing = true;
        profile.spacing = 1.6f;
        // Body and ranges are the Forest gang's own (Monster_1): body 4.03 x 4. The knife reaches 2.2 units
        // (4.9 wide on a 0.9-scaled monster = +-2.2).
        profile.bodySize = new Vector2(4.0253906f, 4f);
        profile.bodyOffset = Vector2.zero;
        profile.attackRangeSize = new Vector2(4.9f, 4f);
        profile.attackRangeOffset = Vector2.zero;
        profile.fieldCount = 0;            // not placed by WildcatFieldSpawner
        profile.packSize = 1;
        AssetDatabase.CreateAsset(profile, ProfilePath);
        return profile;
    }
}
