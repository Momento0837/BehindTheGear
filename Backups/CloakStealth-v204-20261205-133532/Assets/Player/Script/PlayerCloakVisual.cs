using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class PlayerCloakVisual : MonoBehaviour
{
    private PlayerInventory inventory;
    private PlayerSkills skills;
    private SpriteRenderer body, cloak;
    private Animator source, follower;
    private PlayerCloakLibrary library;
    private Vector3 authoredPosition;
    public bool Equipped { get; private set; }
    public float OffsetY => cloak != null ? cloak.transform.localPosition.y : 0f;
    private float nextPreviewScan;

    private void Awake()
    {
        library = Resources.Load<PlayerCloakLibrary>("PlayerSkills/PlayerCloakLibrary");
        inventory = GetComponent<PlayerInventory>(); body = GetComponent<SpriteRenderer>(); source = GetComponent<Animator>();
        var existing = transform.Find("Cloak");
        if (existing == null)
        {
            existing = new GameObject("Cloak").transform;
            existing.SetParent(transform, false);
            existing.gameObject.layer = gameObject.layer;
            existing.localPosition = Vector3.zero;
            cloak = existing.gameObject.AddComponent<SpriteRenderer>();
            cloak.sharedMaterial = body.sharedMaterial;
        }
        else cloak = existing.GetComponent<SpriteRenderer>();
        if (cloak == null) cloak = existing.gameObject.AddComponent<SpriteRenderer>();
        // Keep the authored local alignment for the matching body and cloak canvases.
        var position = existing.localPosition;
        position.z = 0;
        existing.localPosition = position;
        authoredPosition = position;
        follower = existing.GetComponent<Animator>();
        if (follower == null) follower = existing.gameObject.AddComponent<Animator>();
        if (library != null) follower.runtimeAnimatorController = library.controller;
        follower.speed = 0; follower.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        existing.gameObject.SetActive(false);
    }
    private void Start() => skills = GetComponent<PlayerSkills>();
    private void OnEnable() { if (inventory != null) { inventory.Changed += RefreshEquipment; RefreshEquipment(); } }
    private void OnDisable() { if (inventory != null) inventory.Changed -= RefreshEquipment; }
    private void RefreshEquipment()
    {
        Equipped = false;
        foreach (InventoryItemDefinition.EquipmentSlot slot in System.Enum.GetValues(typeof(InventoryItemDefinition.EquipmentSlot)))
            if (inventory.GetEquipped(slot)?.ItemId == "Tattered_Cloak") { Equipped = true; break; }
        if (cloak != null) cloak.gameObject.SetActive(Equipped && library != null);
    }
    private void LateUpdate()
    {
        if (library == null) return;
        if (Equipped && cloak != null)
        {
            if (source.runtimeAnimatorController != null && follower.runtimeAnimatorController != null)
            {
                var state = source.GetCurrentAnimatorStateInfo(0);
                if (source.IsInTransition(0) && source.GetAnimatorTransitionInfo(0).normalizedTime >= .5f)
                    state = source.GetNextAnimatorStateInfo(0);
                if (follower.HasState(0, state.fullPathHash)) { follower.Play(state.fullPathHash, 0, state.normalizedTime); follower.Update(0); }
            }
            // Sprite reference matching also covers hit-stop and discrete transition frames exactly.
            cloak.sprite = library.Frame(body.sprite);
            // Both sprite sets share the same canvas and pivot; no preview offset is needed.
            cloak.transform.localPosition = authoredPosition;
            cloak.flipX = body.flipX; cloak.flipY = body.flipY;
            cloak.sortingLayerID = body.sortingLayerID;
            cloak.sortingOrder = body.sortingOrder + 1;
            var tint = body.color;
            if (skills != null && skills.IsStealthed) tint.a = skills.BodyAlphaBeforeStealth;
            cloak.color = tint;
            cloak.enabled = body.enabled; cloak.forceRenderingOff = body.forceRenderingOff;
        }
        if (Time.unscaledTime < nextPreviewScan) return;
        nextPreviewScan = Time.unscaledTime + .5f;
        foreach (var animator in FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (animator.GetComponent<UnityEngine.UI.Image>() == null || animator.runtimeAnimatorController == null) continue;
            bool standing = false;
            foreach (var clip in animator.runtimeAnimatorController.animationClips) if (clip.name == "PlayerStand") standing = true;
            if (!standing) continue;
            var preview = animator.GetComponent<InventoryCloakPreview>();
            if (preview == null) preview = animator.gameObject.AddComponent<InventoryCloakPreview>();
            preview.Bind(this, library);
        }
    }
}
