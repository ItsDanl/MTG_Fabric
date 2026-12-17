using System;
using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    public static class CommanderHeroIconRow
    {
        public const string Search = "commander focus local hero badge icon avatar mascot owl pin plain preview reset default";

        public static void Bind(RectTransform row, CommanderHeroIconChoice profile, Action changed,
            RectTransform shortcutViewport = null, Func<bool> allowShortcuts = null)
        {
            var title = Ui.Text(row, "Hero badge icon", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            var head = Ui.Anchor(title.rectTransform, 0, .61f, .4f, 1);
            head.offsetMin = new Vector2(20, 0);
            head.offsetMax = new Vector2(-8, -8);
            var hint = Ui.Text(row, "", 18, Theme.TextDim, TextAlignmentOptions.TopLeft, "Scope");
            var body = Ui.Anchor(hint.rectTransform, 0, 0, .4f, .61f);
            body.offsetMin = new Vector2(20, 8);
            body.offsetMax = new Vector2(-8, 0);

            Button plain = null, owl = null;
            Image previewPin = null;
            bool shortcuts = shortcutViewport != null && allowShortcuts != null;
            plain = Tile("Plain", CommanderHeroIconChoice.Plain, .4f, .7f);
            owl = Tile("Owl", CommanderHeroIconChoice.Owl, .7f, 1);
            if (shortcuts)
                row.gameObject.AddComponent<KeyboardPick>().Bind(shortcutViewport, allowShortcuts, plain, owl);
            Refresh();

            bool HasOwl() => previewPin != null && previewPin.sprite != null && previewPin.sprite.texture != null;

            Button Tile(string title, string id, float left, float right)
            {
                var button = Ui.Button(row, "", null, 18, "Equip " + title);
                button.onClick.AddListener(() => Choose(button, id));
                var frame = Ui.Anchor((RectTransform)button.transform, left, 0, right, 1);
                frame.offsetMin = new Vector2(9, 12);
                frame.offsetMax = new Vector2(-9, -12);
                var label = Ui.Anchor(button.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, 1, 0);
                label.offsetMin = new Vector2(6, 4);
                label.offsetMax = new Vector2(-6, 40);

                // Same pin and same size as the table. No session or live identity needed.
                var plate = Ui.Round(Ui.Panel(frame, "Preview", Theme.Panel, false)).rectTransform;
                plate.anchorMin = plate.anchorMax = new Vector2(.5f, .67f);
                plate.sizeDelta = new Vector2(100, 34);
                var name = Ui.Text(plate, "You", 24, Theme.Text, TextAlignmentOptions.MidlineLeft, "Seat name");
                name.fontStyle = FontStyles.Bold;
                Ui.Stretch(name.rectTransform, 8, 0, 0, 0);
                if (id == CommanderHeroIconChoice.Owl)
                    previewPin = CommanderHeroIcon.Pin(Ui.Anchor(Ui.Rect(plate, "Badge"), 0, 0, 1, 1, 4));
                return button;
            }

            void Style(Button button, string caption, bool selected)
            {
                var label = button.transform.Find("Label").GetComponent<TextMeshProUGUI>();
                label.text = caption;
                label.color = selected ? Theme.Gold : Theme.Text;
                label.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
                button.GetComponent<Image>().color = selected ? Theme.PanelActive : Theme.Background;
            }

            const string Uncertain = "Couldn't confirm the saved icon.\nChoose again to retry.";

            void Refresh()
            {
                bool hasOwl = HasOwl(), picked = profile.Selected == CommanderHeroIconChoice.Owl;
                hint.text = profile.SaveUncertain ? Uncertain : !hasOwl ? "Owl art unavailable.\nUsing Plain."
                    : "Focus view, 3+ players.\nOnly visible to you.";
                if (previewPin != null) previewPin.enabled = hasOwl;
                owl.interactable = hasOwl;
                Style(plain, (shortcuts ? "7   " : "") + (picked ? "Reset to Plain" : "Plain equipped"), !picked || !hasOwl);
                Style(owl, !hasOwl ? "Owl unavailable" : (shortcuts ? "8   " : "") + (picked ? "Owl equipped" : "Owl"),
                    picked && hasOwl);
            }

            void Choose(Button button, string id)
            {
                if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) return;
                if (id == CommanderHeroIconChoice.Owl && !HasOwl()) { Refresh(); return; }
                bool changedOrRetried = profile.Selected != id || profile.SaveUncertain;
                if (!profile.TryEquip(id, HasOwl()))
                {
                    hint.text = profile.SaveUncertain ? Uncertain : "Couldn't save the icon.\nYour choice hasn't changed.";
                    return;
                }
                Refresh();
                if (changedOrRetried) changed?.Invoke();
            }
        }

        // The menu's row alone owns these shortcuts. No event-system or game-input changes.
        sealed class KeyboardPick : MonoBehaviour
        {
            readonly List<RaycastResult> hits = new();
            RectTransform viewport;
            Func<bool> permitted;
            Button plain, owl;

            internal void Bind(RectTransform viewport, Func<bool> permitted, Button plain, Button owl)
            {
                this.viewport = viewport;
                this.permitted = permitted;
                this.plain = plain;
                this.owl = owl;
            }

            void Update()
            {
                bool seven = Input.GetKeyDown(KeyCode.Alpha7) || Input.GetKeyDown(KeyCode.Keypad7);
                bool eight = Input.GetKeyDown(KeyCode.Alpha8) || Input.GetKeyDown(KeyCode.Keypad8);
                if (seven == eight || !Application.isFocused || viewport == null || permitted?.Invoke() != true ||
                    Ui.Typing() || EscapeMenu.HasKeyboard || CardDetails.IsOpen || PrintingPicker.IsOpen ||
                    Input.GetKeyDown(KeyCode.Escape) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                    Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                    Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return;

                var button = seven ? plain : owl;
                var events = EventSystem.current;
                if (events == null || button == null || !button.isActiveAndEnabled || !button.IsInteractable()) return;
                var selected = events.currentSelectedGameObject;
                if (selected != null && selected.GetComponentInParent<TMP_InputField>() != null) return;
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, transform);
                var clip = viewport.rect;
                if (bounds.min.y < clip.yMin || bounds.max.y > clip.yMax ||
                    bounds.min.x < clip.xMin || bounds.max.x > clip.xMax) return;
                var rect = (RectTransform)button.transform;
                var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                events.RaycastAll(new PointerEventData(events) { position = point }, hits);
                if (hits.Count != 0 && hits[0].gameObject == button.gameObject) button.onClick.Invoke();
            }
        }
    }
}