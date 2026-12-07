using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class MonsterSoundTest : MonoBehaviour
{
    [SerializeField] private MonsterFollowController monsterTemplate;
    [SerializeField] private PlayerHealth player;
    [SerializeField] private BoxCollider2D arenaFloor;

    private readonly List<MonsterFollowController> spawned = new();
    private readonly Button[] spawnButtons = new Button[3];
    private TMP_Text status;
    private Vector2 startPosition;
    private int spawnNumber;

    private void Start()
    {
        if (monsterTemplate == null || player == null || arenaFloor == null)
        {
            Debug.LogError("몬스터 전투 테스트 씬의 플레이어, 지면 또는 몬스터 원본 연결이 누락되었습니다.", this);
            return;
        }
        startPosition = player.transform.position;
        player.RestoreHealth(player.MaxHealth);
        BuildControls();
        player.HealthChanged += OnHealthChanged;
        RefreshStatus();
    }

    private void Spawn(MonsterSoundSet kind)
    {
        if (player.IsDead) return;
        spawned.RemoveAll(actor => actor == null);
        Bounds floor = arenaFloor.bounds;
        float left = floor.min.x + 2.5f;
        float right = floor.max.x - 2.5f;
        float playerX = player.transform.position.x;
        float distance = 5.5f + spawnNumber / 2 % 3;
        float direction = spawnNumber % 2 == 0 ? 1f : -1f;
        float x = playerX + direction * distance;
        if (x < left || x > right) x = playerX - direction * distance;
        var position = new Vector3(Mathf.Clamp(x, left, right), floor.max.y + 2.5f, 0f);
        var actor = MonsterSoundTestSpawner.Spawn(kind, monsterTemplate, position, player.transform);
        if (actor == null)
        {
            status.text = "소환에 실패했습니다. 콘솔에서 몬스터 설정을 확인하세요.";
            return;
        }
        spawnNumber++;
        spawned.Add(actor);
        actor.Died += RefreshStatus;
        RefreshStatus();
    }

    private void ResetArena()
    {
        foreach (var actor in spawned)
        {
            if (actor == null) continue;
            actor.Died -= RefreshStatus;
            actor.gameObject.SetActive(false);
            Destroy(actor.gameObject);
        }
        spawned.Clear();
        spawnNumber = 0;
        foreach (var bullet in FindObjectsByType<MonsterBullet>(FindObjectsSortMode.None))
        {
            if (bullet.gameObject.scene != gameObject.scene) continue;
            bullet.gameObject.SetActive(false);
            Destroy(bullet.gameObject);
        }
        var stun = player.GetComponent<PlayerStun>();
        if (stun != null && stun.IsStunned)
        {
            stun.enabled = false;
            stun.enabled = true;
        }
        player.ReviveAfterSceneRestart();
        player.RestoreHealth(player.MaxHealth);
        var body = player.GetComponent<Rigidbody2D>();
        body.position = startPosition;
        body.linearVelocity = Vector2.zero;
        RefreshStatus();
    }

    private void OnHealthChanged(int current, int maximum) => RefreshStatus();

    private void RefreshStatus()
    {
        bool alive = !player.IsDead;
        foreach (var button in spawnButtons) button.interactable = alive;
        int count = 0;
        foreach (var actor in spawned)
            if (actor != null && actor.CurrentHealth > 0) count++;
        status.text = alive ? $"체력 {player.CurrentHealth} / {player.MaxHealth}     몬스터 {count}마리"
            : "쓰러졌습니다. 전투 초기화를 눌러 다시 시작하세요.";
    }

    private void OnDestroy()
    {
        if (player != null) player.HealthChanged -= OnHealthChanged;
        foreach (var actor in spawned)
            if (actor != null) actor.Died -= RefreshStatus;
    }

    private void BuildControls()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var events = new GameObject("Arena Input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(transform, false);
        }

        var root = new GameObject("Arena Controls", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 25;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        var panel = new GameObject("Spawn Panel", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        var rect = panel.rectTransform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-16, -16);
        rect.sizeDelta = new Vector2(365, 124);
        panel.color = new Color32(23, 33, 39, 239);

        Label(panel.transform, "몬스터 소환", new Rect(13, 6, 210, 32), 21);
        AddButton(panel.transform, "Reset", "전투 초기화", new Rect(243, 7, 109, 30),
            new Color32(71, 78, 84, 255), ResetArena);
        var keyColor = new Color32(41, 100, 99, 255);
        spawnButtons[0] = AddButton(panel.transform, "GangB", "갱단원", new Rect(13, 46, 99, 40), keyColor,
            () => Spawn(MonsterSoundSet.Gang));
        spawnButtons[1] = AddButton(panel.transform, "Wildcat", "살쾡이", new Rect(119, 46, 99, 40), keyColor,
            () => Spawn(MonsterSoundSet.Wildcat));
        spawnButtons[2] = AddButton(panel.transform, "Volt", "부두목 볼트", new Rect(225, 46, 127, 40), keyColor,
            () => Spawn(MonsterSoundSet.Volt));
        status = Label(panel.transform, "", new Rect(14, 92, 340, 25), 15);
        status.color = new Color32(190, 216, 214, 255);

        var hint = Label(root.transform, "A / D  이동     Space  점프     좌클릭  공격",
            new Rect(0, 0, 480, 32), 16);
        var hintRect = hint.rectTransform;
        hintRect.anchorMin = hintRect.anchorMax = hintRect.pivot = Vector2.zero;
        hintRect.anchoredPosition = new Vector2(18, 12);
    }

    private static void Place(RectTransform rect, Transform parent, Rect bounds)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(bounds.x, -bounds.y);
        rect.sizeDelta = bounds.size;
    }

    private static TMP_Text Label(Transform parent, string value, Rect bounds, int size)
    {
        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        Place(label.rectTransform, parent, bounds);
        UIFontTheme.Apply(label, size >= 19 ? UIFontTheme.Bold : UIFontTheme.Normal);
        label.text = value;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
        return label;
    }

    private static Button AddButton(Transform parent, string name, string label, Rect bounds, Color color, UnityAction click)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        Place(image.rectTransform, parent, bounds);
        image.color = color;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        // Space remains the player's jump after a button click.
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(click);
        Label(image.transform, label, new Rect(0, 0, bounds.width, bounds.height), 16).alignment = TextAlignmentOptions.Center;
        return button;
    }
}
