using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Drop receiver and reversible, centre-based equipment-slot emphasis.</summary>
public sealed class EquipmentSlotDropTarget : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    private InventoryUI owner;
    private int index;
    private RectTransform rect;
    private Vector3 scale;
    private Vector3 position;
    private Image frame;
    private Material originalMaterial;
    private Material highlightMaterial;
    private float strength;
    private bool emphasized;
    private InventoryGoldHighlight gold;
    public void Bind(InventoryUI ui, int slotIndex)
    {
        owner = ui;
        index = slotIndex;
        rect = (RectTransform)transform;
        scale = rect.localScale;
        position = rect.localPosition;
        frame = GetComponent<Image>();
        if (frame != null)
        {
            frame.raycastTarget = true;
            originalMaterial = frame.material;
            var shader = Shader.Find("BehindTheGear/UI/HotbarItemFlash");
            if (shader != null) highlightMaterial = new Material(shader);
        }
    }
    public void SetEmphasized(bool value) => emphasized = value;
    public void OnPointerEnter(PointerEventData data)
    {
        owner?.SetEquipmentHovered(index, true);
        if (owner != null && !data.dragging) DarkSoundCues.PlaySlotHover(); // same tick as the bag slots
    }
    public void OnPointerExit(PointerEventData data) => owner?.SetEquipmentHovered(index, false);
    public void OnDrop(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left && owner != null
            && data.pointerDrag != null && data.pointerDrag.GetComponent<InventorySlotUI>() != null)
            owner.DropEquipment(index);
    }
    private void LateUpdate()
    {
        if (rect == null) return;
        strength = Mathf.MoveTowards(strength, emphasized ? 1f : 0f, Time.unscaledDeltaTime / .12f);
        float factor = 1f + .05f * strength;
        rect.localScale = scale * factor;
        // Compensate non-centred authored pivots without modifying the prefab layout.
        Vector3 centre = Vector3.Scale((Vector3)rect.rect.center, scale);
        rect.localPosition = position + rect.localRotation * (centre * (1f - factor));
        // Gold rim + breathing gold halo (InventoryGoldHighlight) instead of the former white flash.
        if (gold == null) gold = InventoryGoldHighlight.On(this);
        gold.SetTarget(emphasized ? 1f : 0f);
    }
    private void OnDisable()
    {
        strength = 0f;
        emphasized = false;
        if (rect != null) { rect.localScale = scale; rect.localPosition = position; }
        if (frame != null) frame.material = originalMaterial;
    }
    private void OnDestroy() { if (highlightMaterial != null) Destroy(highlightMaterial); }
}
