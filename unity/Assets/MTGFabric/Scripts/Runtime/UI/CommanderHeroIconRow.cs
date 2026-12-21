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
            RectTransform shortcutViewport = null, Func<bool> allowShortcuts = null, Button settingsTab = null)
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
                row.gameObject.AddComponent<KeyboardPick>().Bind(shortcutViewport, allowShortcuts, plain, owl, settingsTab);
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
                    : "A badge for your seat.\nVisible to supported peers.";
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

        // A second digit (including a held tabletop/sleeve key) or a modified key
        // must not equip an icon. Keypad and keyboard digits are equivalent.
        public static string Shortcut(Func<KeyCode, bool> down, Func<KeyCode, bool> held)
        {
            bool seven = down(KeyCode.Alpha7) || down(KeyCode.Keypad7);
            bool eight = down(KeyCode.Alpha8) || down(KeyCode.Keypad8);
            if (seven == eight) return null;
            bool Active(KeyCode key) => held(key) || down(key);
            if (Active(KeyCode.LeftControl) || Active(KeyCode.RightControl) || Active(KeyCode.LeftAlt) || Active(KeyCode.RightAlt) ||
                Active(KeyCode.LeftShift) || Active(KeyCode.RightShift) || Active(KeyCode.LeftCommand) || Active(KeyCode.RightCommand) ||
                Active(KeyCode.LeftWindows) || Active(KeyCode.RightWindows) || Active(KeyCode.Escape) || Active(KeyCode.Return) ||
                Active(KeyCode.KeypadEnter) || Active(KeyCode.Space) || Active(KeyCode.Tab) || Active(KeyCode.F2) ||
                Active(KeyCode.Mouse0) || Active(KeyCode.Mouse1) || Active(KeyCode.Mouse2)) return null;
            for (int i = 0; i < 10; i++)
                if (i != (seven ? 7 : 8) && (Active(KeyCode.Alpha0 + i) || Active(KeyCode.Keypad0 + i))) return null;
            return seven ? CommanderHeroIconChoice.Plain : CommanderHeroIconChoice.Owl;
        }

        public static bool AllowsShortcutFocus(bool editable, bool active, bool isOwnTile, bool isSettingsTab) =>
            !editable && (!active || isOwnTile || isSettingsTab);

        // The menu's row alone owns these shortcuts. No event-system or game-input changes.
        sealed class KeyboardPick : MonoBehaviour
        {
            readonly List<RaycastResult> hits = new();
            RectTransform viewport;
            Func<bool> permitted;
            Button plain, owl, settingsTab;
            static readonly Func<KeyCode, bool> Down = Input.GetKeyDown, Held = Input.GetKey;

            internal void Bind(RectTransform viewport, Func<bool> permitted, Button plain, Button owl, Button settingsTab)
            {
                this.viewport = viewport;
                this.permitted = permitted;
                this.plain = plain;
                this.owl = owl;
                this.settingsTab = settingsTab;
            }

            // Read the selected control after this frame's pointer/text routing.
            void LateUpdate()
            {
                var id = Shortcut(Down, Held);
                if (id == null || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2) ||
                    !Application.isFocused || viewport == null || !viewport.gameObject.activeInHierarchy ||
                    permitted?.Invoke() != true || Ui.Typing() || EscapeMenu.HasKeyboard || CardDetails.IsOpen || PrintingPicker.IsOpen)
                    return;

                var button = id == CommanderHeroIconChoice.Plain ? plain : owl;
                var events = EventSystem.current;
                if (events == null || button == null || !button.isActiveAndEnabled || !button.IsInteractable()) return;
                var selected = events.currentSelectedGameObject;
                if (selected != null && !AllowsShortcutFocus(selected.GetComponentInParent<TMP_InputField>(true) != null,
                    selected.activeInHierarchy, selected == plain.gameObject || selected == owl.gameObject,
                    settingsTab != null && selected == settingsTab.gameObject)) return;
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, transform);
                var clip = viewport.rect;
                if (bounds.min.y < clip.yMin || bounds.max.y > clip.yMax ||
                    bounds.min.x < clip.xMin || bounds.max.x > clip.xMax) return;
                var rect = (RectTransform)button.transform;
                var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                events.RaycastAll(new PointerEventData(events) { position = point }, hits);
                if (hits.Count == 0 || hits[0].gameObject != button.gameObject) return;
                button.Select();
                if (events.currentSelectedGameObject == button.gameObject) button.onClick.Invoke();
            }
        }
    }
}