using System;
using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>Built-in library looks. The profile is saved locally; multiplayer can share the selected preset ID.</summary>
    public static class CommanderSleeveRow
    {
        public const string Search = "commander your local library sleeve sleeves card back compass tideweave preview reset default";

        public static void Bind(RectTransform row, CommanderSleeveChoice profile, Action changed,
            RectTransform viewport = null, Func<bool> blocked = null, Button settingsTab = null)
        {
            var title = Ui.Text(row, "Library sleeve", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            var header = Ui.Anchor(title.rectTransform, 0, .62f, .4f, 1);
            header.offsetMin = new Vector2(20, 0);
            header.offsetMax = new Vector2(-8, -10);
            var scope = Ui.Text(row, "", 18, Theme.TextDim, TextAlignmentOptions.TopLeft, "Scope");
            var body = Ui.Anchor(scope.rectTransform, 0, 0, .4f, .62f);
            body.offsetMin = new Vector2(20, 10);
            body.offsetMax = new Vector2(-8, 0);

            header.anchorMax = new Vector2(.34f, 1);
            body.anchorMax = new Vector2(.34f, .62f);
            Button compass = null, tide = null, ember = null, moon = null;
            Button Tile(string name, string id, float left, float right)
            {
                var button = Ui.Button(row, "", () => Choose(id), 18, "Equip " + name);
                var frame = Ui.Anchor((RectTransform)button.transform, left, 0, right, 1);
                frame.offsetMin = new Vector2(9, 12);
                frame.offsetMax = new Vector2(-9, -12);
                var label = Ui.Anchor(button.GetComponentInChildren<TextMeshProUGUI>(true).rectTransform, 0, 0, 1, 0);
                label.offsetMin = new Vector2(5, 4);
                label.offsetMax = new Vector2(-5, 44);
                var preview = Ui.Panel(frame, "Preview", Color.white, false);
                preview.sprite = CommanderSleeveArt.For(id);
                preview.preserveAspect = true;
                Ui.Stretch(preview.rectTransform, 8, 46, 8, 8);
                return button;
            }

            compass = Tile("Compass", CommanderSleeveChoice.Compass, .34f, .505f);
            tide = Tile("Tideweave", CommanderSleeveChoice.Tideweave, .505f, .67f);
            ember = Tile("Emberglass", CommanderSleeveChoice.Emberglass, .67f, .835f);
            moon = Tile("Moonveil", CommanderSleeveChoice.Moonveil, .835f, 1);
            if (viewport != null)
            {
                var keys = row.gameObject.AddComponent<SleeveKeys>();
                keys.view = viewport;
                keys.blocked = blocked;
                keys.tab = settingsTab;
                keys.compass = compass;
                keys.tide = tide;
            }
            Refresh();

            void Style(Button button, string text, bool equipped)
            {
                var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                label.text = text;
                label.enableAutoSizing = true; label.fontSizeMin = 14; label.fontSizeMax = 18;
                label.fontStyle = equipped ? FontStyles.Bold : FontStyles.Normal;
                label.color = equipped ? Theme.Gold : Theme.Text;
                button.GetComponent<Image>().color = equipped ? Theme.PanelActive : Theme.Background;
            }

            const string Uncertain = "Couldn't verify the saved sleeve.\nChoose again to retry.";

            void Refresh()
            {
                bool alternate = profile.Selected != CommanderSleeveChoice.Compass;
                scope.text = profile.SaveUncertain ? Uncertain : "Built-in card back for your library.\nVisible to supported peers."
                    + (viewport != null ? "\nPress 5 or 6 to equip." : "");
                Style(compass, (viewport != null ? "5   " : "") + (alternate ? "Reset to Compass" : "Compass equipped"), !alternate);
                Style(tide, (viewport != null ? "6   " : "") + (profile.Selected == CommanderSleeveChoice.Tideweave ? "Tideweave equipped" : "Tideweave"), profile.Selected == CommanderSleeveChoice.Tideweave);
                Style(ember, profile.Selected == CommanderSleeveChoice.Emberglass ? "Emberglass equipped" : "Emberglass", profile.Selected == CommanderSleeveChoice.Emberglass);
                Style(moon, profile.Selected == CommanderSleeveChoice.Moonveil ? "Moonveil equipped" : "Moonveil", profile.Selected == CommanderSleeveChoice.Moonveil);
            }

            void Choose(string id)
            {
                if (!row.gameObject.activeInHierarchy) return;
                var key = id == CommanderSleeveChoice.Compass ? compass : id == CommanderSleeveChoice.Tideweave ? tide : id == CommanderSleeveChoice.Emberglass ? ember : moon;
                if (key == null || !key.isActiveAndEnabled || !key.IsInteractable()) return;
                if (!profile.TryEquip(id))
                {
                    scope.text = profile.SaveUncertain ? Uncertain : "Couldn't save this sleeve.\nYour equipped sleeve is unchanged.";
                    return;
                }
                Refresh();
                changed?.Invoke();
            }
        }

        // Do not claim the mat's 1/2, the editor's 1–3, gameplay keys, or modified chords.
        public static string Shortcut(Func<KeyCode, bool> down, Func<KeyCode, bool> held)
        {
            bool five = down(KeyCode.Alpha5) || down(KeyCode.Keypad5);
            bool six = down(KeyCode.Alpha6) || down(KeyCode.Keypad6);
            if (five == six) return null;
            bool Active(KeyCode key) => held(key) || down(key);
            if (Active(KeyCode.LeftControl) || Active(KeyCode.RightControl) || Active(KeyCode.LeftAlt) || Active(KeyCode.RightAlt) ||
                Active(KeyCode.LeftShift) || Active(KeyCode.RightShift) || Active(KeyCode.LeftCommand) || Active(KeyCode.RightCommand) ||
                Active(KeyCode.LeftWindows) || Active(KeyCode.RightWindows) || Active(KeyCode.Escape) || Active(KeyCode.Return) ||
                Active(KeyCode.KeypadEnter) || Active(KeyCode.Space) || Active(KeyCode.Tab) || Active(KeyCode.F2) ||
                Active(KeyCode.Mouse0) || Active(KeyCode.Mouse1) || Active(KeyCode.Mouse2)) return null;
            for (int i = 0; i < 10; i++)
                if (i != (five ? 5 : 6) && (Active(KeyCode.Alpha0 + i) || Active(KeyCode.Keypad0 + i))) return null;
            return five ? CommanderSleeveChoice.Compass : CommanderSleeveChoice.Tideweave;
        }

        sealed class SleeveKeys : MonoBehaviour
        {
            public RectTransform view;
            public Button compass, tide, tab;
            public Func<bool> blocked;
            static readonly Func<KeyCode, bool> Down = Input.GetKeyDown, Held = Input.GetKey;

            // Run after the EventSystem's pointer and text handling, not behind a closing popup.
            void LateUpdate()
            {
                var id = Shortcut(Down, Held);
                if (id == null || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2) ||
                    !Application.isFocused || Ui.Typing() || EscapeMenu.HasKeyboard || CardDetails.IsOpen ||
                    PrintingPicker.IsOpen || blocked?.Invoke() == true) return;

                var events = EventSystem.current;
                if (events == null || view == null || !view.gameObject.activeInHierarchy) return;
                var focus = events.currentSelectedGameObject;
                // Menu navigation lives beside the page. Nothing else (even a search
                // field whose caret just went away) may surrender focus to this row.
                if (focus != null && (focus.GetComponentInParent<TMP_InputField>(true) != null ||
                    (focus.activeInHierarchy && focus != compass.gameObject && focus != tide.gameObject &&
                    (tab == null || focus != tab.gameObject)))) return;

                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(view, transform);
                if (bounds.min.y < view.rect.yMin || bounds.max.y > view.rect.yMax ||
                    bounds.min.x < view.rect.xMin || bounds.max.x > view.rect.xMax) return;
                var hits = new List<RaycastResult>();
                var pointer = new PointerEventData(events);
                bool OnTop(Button button)
                {
                    if (!button.isActiveAndEnabled || !button.IsInteractable()) return false;
                    var rect = (RectTransform)button.transform;
                    pointer.position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                    events.RaycastAll(pointer, hits);
                    return hits.Count > 0 && hits[0].gameObject == button.gameObject;
                }

                if (!OnTop(compass) || !OnTop(tide)) return;
                var target = id == CommanderSleeveChoice.Compass ? compass : tide;
                target.Select();
                if (events.currentSelectedGameObject == target.gameObject) target.onClick.Invoke();
            }
        }
    }
}
