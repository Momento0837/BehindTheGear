using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Presentation only for the confirmation dialog buttons. The Button keeps clicks, submit and navigation.
/// Draws the same rounded copper plate as the menu's 새 게임 / 이어하기 buttons (SaveSlotPlateGraphic, colours as in
/// SaveSlotButtonStyle) instead of the earlier corner-bracket plate; a Danger confirm uses the red 삭제 colouring.
/// </summary>
[RequireComponent(typeof(Button))]
public sealed class SaveConfirmButtonStyle : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler, ISubmitHandler, IMoveHandler
{
    // The dialog pre-selects Cancel for keyboard/gamepad safety; that silent default must not look hovered.
    // Selection is only shown once the player actually navigates with arrows/gamepad.
    private static bool keyboardFocusVisible;
    private Button button;
    private TMP_Text label;
    private SaveSlotPlateGraphic plate;
    private SaveConfirmGraphic.Tone tone;
    private bool hovered, selected, pointerDown, confirmAction;
    private float submitUntil;
    private int previousState = -1;

    public void Configure(TMP_Text text, bool isConfirmAction)
    {
        button = GetComponent<Button>(); label = text; confirmAction = isConfirmAction;
        button.transition = Selectable.Transition.None;
        GetComponent<Image>().color = Color.clear; // Keep the rectangular raycast surface.
        var background = new GameObject("Pixel Metal Plate", typeof(RectTransform), typeof(SaveSlotPlateGraphic));
        background.transform.SetParent(transform, false); background.transform.SetAsFirstSibling();
        plate = background.GetComponent<SaveSlotPlateGraphic>(); plate.raycastTarget = false;
        var rect = plate.rectTransform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        button.targetGraphic = plate;
        label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(20, 2); label.rectTransform.offsetMax = new Vector2(-20, 0);
        label.alignment = TextAlignmentOptions.Center;
        Apply();
    }

    public void SetTone(SaveConfirmGraphic.Tone value) { tone = value; previousState = -1; Apply(); }

    private void LateUpdate() => Apply();

    private void Apply()
    {
        if (plate == null || label == null || button == null) return;
        bool down = pointerDown || Time.unscaledTime < submitUntil;
        bool focus = hovered || (selected && keyboardFocusVisible);
        bool danger = confirmAction && tone == SaveConfirmGraphic.Tone.Danger;
        int state = (down ? 2 : focus ? 1 : 0) + (danger ? 4 : 0);
        if (state == previousState) return;
        previousState = state;
        // Same values as SaveSlotButtonStyle: copper plate, or its destructive (삭제) variant for a Danger confirm.
        Color top = danger ? new Color(.20f, .12f, .105f) : new Color(.23f, .185f, .15f);
        Color bottom = danger ? new Color(.12f, .075f, .065f) : new Color(.125f, .10f, .085f);
        Color rim = danger ? new Color(.38f, .23f, .19f) : new Color(.35f, .28f, .215f);
        Color edge = danger ? new Color(.43f, .285f, .23f) : new Color(.49f, .385f, .27f);
        Color pin = new(.52f, .40f, .27f);
        label.color = new Color(.87f, .80f, .68f);
        if (focus)
        {
            rim = danger ? new Color(.62f, .38f, .29f) : new Color(.91f, .72f, .43f);
            top *= 1.28f; bottom *= 1.15f; edge = rim;
            label.color = danger ? new Color(.94f, .78f, .68f) : new Color(1, .94f, .79f);
        }
        if (down) { (top, bottom) = (bottom * .75f, top * .85f); rim *= .85f; }
        top.a = bottom.a = rim.a = edge.a = 1;
        plate.SetAppearance(rim, top, bottom, edge, pin, down);
        // The plate's lower edge is a darker shadow strip, so the label is lifted to the middle of the lit face.
        label.rectTransform.offsetMin = new Vector2(20, (down ? 0 : 4) + 5);
        label.rectTransform.offsetMax = new Vector2(-20, (down ? -4 : 0) + 5);
    }

    public void OnPointerEnter(PointerEventData data) { hovered = true; keyboardFocusVisible = false; Apply(); }
    public void OnMove(AxisEventData data) { keyboardFocusVisible = true; }
    public void OnPointerExit(PointerEventData data) { hovered = false; pointerDown = false; Apply(); }
    public void OnPointerDown(PointerEventData data) { if (data.button == PointerEventData.InputButton.Left) pointerDown = true; Apply(); }
    public void OnPointerUp(PointerEventData data) { pointerDown = false; Apply(); }
    public void OnSelect(BaseEventData data) { selected = true; Apply(); }
    public void OnDeselect(BaseEventData data) { selected = false; pointerDown = false; Apply(); }
    public void OnSubmit(BaseEventData data) { submitUntil = Time.unscaledTime + .12f; Apply(); }
    private void OnDisable() { hovered = selected = pointerDown = false; submitUntil = 0; keyboardFocusVisible = false; previousState = -1; }
}
