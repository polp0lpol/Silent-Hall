using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Main menu entry look: three distinct states on top of the button's own colour tint of <see cref="glow"/>.
/// Mouse hover lights the warm glow and the caption; keyboard/gamepad selection adds the candle mark at the left edge;
/// pressing deepens the glow, turns the caption ember-coloured and nudges the entry in.
/// </summary>
[DisallowMultipleComponent]
public sealed class MenuButtonFx : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    public enum State { Normal, Hover, Selected, Pressed }

    public TMP_Text caption;
    public Graphic marker;
    public Color normalText = new Color32(205, 192, 164, 255);
    public Color hoverText = new Color32(255, 228, 176, 255);
    public Color pressedText = new Color32(255, 178, 96, 255);
    public float pressedOffset = 6f;

    bool m_Hover, m_Selected, m_Pressed;
    float m_BaseMargin = float.NaN;

    void OnEnable()
    {
        m_Hover = m_Pressed = false;
        m_Selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        Apply();
    }

    void OnDisable()
    {
        m_Hover = m_Pressed = m_Selected = false;
        Apply();
    }

    public void OnPointerEnter(PointerEventData e) { m_Hover = true; Apply(); }
    public void OnPointerExit(PointerEventData e) { m_Hover = false; m_Pressed = false; Apply(); }
    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { m_Pressed = true; Apply(); } }
    public void OnPointerUp(PointerEventData e) { m_Pressed = false; Apply(); }
    public void OnSelect(BaseEventData e) { m_Selected = true; Apply(); }
    public void OnDeselect(BaseEventData e) { m_Selected = false; m_Pressed = false; Apply(); }

    /// <summary>Keyboard submit: show the pressed look for a moment.</summary>
    public void FlashPressed()
    {
        m_Pressed = true;
        Apply();
        CancelInvoke(nameof(Release));
        Invoke(nameof(Release), 0.12f);
    }

    void Release() { m_Pressed = false; Apply(); }

    public State Current => m_Pressed ? State.Pressed : m_Hover ? State.Hover : m_Selected ? State.Selected : State.Normal;

    /// <summary>Static look for previews and screenshots (edit mode).</summary>
    public void ShowState(State state)
    {
        m_Pressed = state == State.Pressed;
        m_Hover = state == State.Hover;
        m_Selected = state == State.Selected;
        Apply();
        var button = GetComponent<Button>();
        if (button != null && button.targetGraphic != null)
        {
            var c = button.colors;
            var tint = state switch
            {
                State.Hover => c.highlightedColor,
                State.Selected => c.selectedColor,
                State.Pressed => c.pressedColor,
                _ => c.normalColor
            };
            button.targetGraphic.canvasRenderer.SetColor(tint * c.colorMultiplier);
        }
    }

    void Apply()
    {
        var state = Current;
        if (caption != null)
            caption.color = state switch
            {
                State.Pressed => pressedText,
                State.Hover or State.Selected => hoverText,
                _ => normalText
            };
        if (marker != null)
            marker.enabled = m_Selected;
        if (caption != null)
        {
            var margin = caption.margin;
            if (float.IsNaN(m_BaseMargin))
                m_BaseMargin = margin.x;
            margin.x = m_BaseMargin + (state == State.Pressed ? pressedOffset : 0f);
            caption.margin = margin;
        }
    }
}
