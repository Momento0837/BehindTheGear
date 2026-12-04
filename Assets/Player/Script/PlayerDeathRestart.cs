using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(PlayerHealth))]
public sealed class PlayerDeathRestart : MonoBehaviour
{
    [SerializeField, Min(.01f)] private float fadeDuration = 1.5f;

    private PlayerHealth playerHealth;
    private int deathLandingMask;

    private void Awake() => playerHealth = GetComponent<PlayerHealth>();

    private void OnEnable() => playerHealth.Died += RestartScene;

    private void OnDisable()
    {
        if (playerHealth != null) playerHealth.Died -= RestartScene;
    }

    // Dead.anim supplies contact ID (0/1) and its independent volume (0.5/1).
    public void OnDeathLanding(AnimationEvent contact)
    {
        if (playerHealth == null || !playerHealth.IsDead || contact.intParameter < 0 || contact.intParameter > 1) return;
        int bit = 1 << contact.intParameter;
        if ((deathLandingMask & bit) != 0) return;
        deathLandingMask |= bit;
        GameSoundService.PlayDeathLanding(contact.floatParameter);
    }

    private void RestartScene()
    {
        deathLandingMask = 0;
        DeathFadeTransition.Restart(fadeDuration, playerHealth);
    }
}

internal sealed class DeathFadeTransition : MonoBehaviour
{
    private static DeathFadeTransition instance;
    private Image fadeImage;
    private bool running;
    private BackgroundMusicTrack.ScreenFadeLease musicFade;

    public static void RevealCheckpoint()
    {
        if (instance == null) return;
        instance.StopReveal();
        instance.SetAlpha(0f);
        instance.running = false;
    }

    /// <summary>The death screen is still (partly) black after the reload.</summary>
    public static bool Covering => instance != null && instance.fadeImage != null && instance.fadeImage.color.a > 0f;

    /// <summary>Lifts the death screen over `seconds` (real time) instead of at once; the restart finishes when it is clear.
    /// Yield it to wait for the reveal. Clear already: returns at once.</summary>
    public static IEnumerator RevealCheckpointSlowly(float seconds)
    {
        if (!Covering) { RevealCheckpoint(); yield break; }
        instance.StopReveal();
        instance.reveal = instance.StartCoroutine(instance.RevealRoutine(seconds));
        while (instance != null && instance.reveal != null) yield return null;
    }

    private Coroutine reveal;

    private IEnumerator RevealRoutine(float seconds)
    {
        yield return Fade(fadeImage.color.a, 0f, seconds); // the music lease is untouched: released as before, when clear
        reveal = null;
        running = false;
    }

    private void StopReveal()
    {
        if (reveal != null) StopCoroutine(reveal);
        reveal = null;
    }

    public static void Restart(float fadeDuration, PlayerHealth player)
    {
        if (instance == null) Create();
        if (!instance.running) instance.StartCoroutine(instance.RestartRoutine(fadeDuration, player));
    }

    private static void Create()
    {
        GameObject root = new GameObject("Death Fade Transition", typeof(Canvas), typeof(CanvasScaler), typeof(DeathFadeTransition));
        instance = root.GetComponent<DeathFadeTransition>();
        Object.DontDestroyOnLoad(root);

        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);

        GameObject panel = new GameObject("Black Fade", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(root.transform, false);
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        instance.fadeImage = panel.GetComponent<Image>();
        instance.fadeImage.color = new Color(0f, 0f, 0f, 0f);
        instance.fadeImage.raycastTarget = false;
    }

    private IEnumerator RestartRoutine(float fadeDuration, PlayerHealth player)
    {
        running = true;
        Camera.main?.GetComponent<PlayerCameraFollow2D>()?.BeginDeathFocus(player.transform);
        var animator = player.GetComponent<Animator>();
        int dead = Animator.StringToHash("Base Layer.Dead");
        if (animator != null && animator.HasState(0, dead))
        {
            animator.Play(dead, 0, 0f);
            yield return null;
            while (animator != null && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == dead
                && animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f) yield return null;
        }
        yield return new WaitForSecondsRealtime(.5f);
        musicFade = BackgroundMusicTrack.BeginScreenFade();
        try
        {
            yield return Fade(0f, 1f, fadeDuration, progress => musicFade?.SetProgress(progress));
            RoomDropCache.Clear();
            // Died to 볼트 in 녹슨 제재소: reload the mill (his short entrance), not the Forest opening.
            if (SceneManager.GetActiveScene().name == RustMillScene.SceneName && ForestVoltEncounter.RetryPending)
                yield return SceneManager.LoadSceneAsync(RustMillScene.SceneName);
            // Died in #6 숲 (on the way to the mill): back to #6's entrance with its pack, not the Forest opening.
            else if (StorySceneFlow.TryBeginWorldMapRetry(out string retryScene))
                yield return SceneManager.LoadSceneAsync(retryScene);
            else
            {
                StorySceneFlow.RestartAtCombat = true;
                yield return SceneManager.LoadSceneAsync("Forest");
            }
            // The opening quest presentation takes over the black screen before revealing combat.
            while (running) yield return null;
        }
        finally
        {
            musicFade?.Dispose();
            musicFade = null;
        }
    }

    private IEnumerator Fade(float from, float to, float duration, System.Action<float> onProgress = null)
    {
        float elapsed = 0f;
        float safeDuration = Mathf.Max(.01f, duration);
        onProgress?.Invoke(0f);
        while (elapsed < safeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / safeDuration);
            SetAlpha(Mathf.Lerp(from, to, progress));
            onProgress?.Invoke(progress);
            yield return null;
        }
        SetAlpha(to);
        onProgress?.Invoke(1f);
    }

    private void SetAlpha(float alpha)
    {
        Color color = fadeImage.color;
        color.a = alpha;
        fadeImage.color = color;
    }

    private void OnDestroy()
    {
        musicFade?.Dispose();
        musicFade = null;
        if (instance == this) instance = null;
    }
}
