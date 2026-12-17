using System;
using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>The same two local choices in Settings and in the in-game Settings overlay.</summary>
    public sealed class CommanderBackdropRow : MonoBehaviour
    {
        CommanderBackdropChoice profile;
        RectTransform viewport;
        Func<bool> requestOpen;
        Action changed;
        Button stone, astral;
        TextMeshProUGUI hint;
        bool hasStone, hasAstral;
        CommanderDeckBackdrop.Mat? deckOverride;

        public void Bind(CommanderBackdropChoice choice, RectTransform view, Func<bool> blocked, Action onChanged,
            CommanderDeckBackdrop.Mat? deckOverride = null)
        {
            profile = choice;
            viewport = view;
            requestOpen = blocked;
            changed = onChanged;
            // The session chooses its local deck before a match. Settings only describes that choice.
            this.deckOverride = deckOverride;

            var title = Ui.Text(transform, "Profile tabletop default", 22, Theme.Text, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            var head = Ui.Anchor(title.rectTransform, 0, .62f, .4f, 1);
            head.offsetMin = new Vector2(20, 0);
            head.offsetMax = new Vector2(-8, -10);
            hint = Ui.Text(transform, "", 18, Theme.TextDim, TextAlignmentOptions.TopLeft, "Scope");
            var body = Ui.Anchor(hint.rectTransform, 0, 0, .4f, .62f);
            body.offsetMin = new Vector2(20, 10);
            body.offsetMax = new Vector2(-8, 0);

            var first = CommanderTableSurface.Stone;
            var second = CommanderTableSurface.Astral;
            hasStone = first != null;
            hasAstral = second != null;
            stone = Tile("Stone", first, .4f, .7f, () => Choose(stone, CommanderBackdropChoice.Stone));
            astral = Tile("Astral", second, .7f, 1, () => Choose(astral, CommanderBackdropChoice.Astral));
            Refresh();
        }

        Button Tile(string title, Sprite surface, float left, float right, UnityEngine.Events.UnityAction equip)
        {
            var button = Ui.Button(transform, "", equip, 18, "Equip " + title);
            var frame = Ui.Anchor((RectTransform)button.transform, left, 0, right, 1);
            frame.offsetMin = new Vector2(9, 12);
            frame.offsetMax = new Vector2(-9, -12);
            var label = Ui.Anchor(button.GetComponentInChildren<TextMeshProUGUI>().rectTransform, 0, 0, 1, 0);
            label.offsetMin = new Vector2(6, 4);
            label.offsetMax = new Vector2(-6, 39);
            var picture = Ui.Panel(frame, "Preview", Color.white, false);
            picture.sprite = surface;
            picture.enabled = surface != null;
            picture.preserveAspect = true;
            Ui.Stretch(picture.rectTransform, 8, 41, 8, 8);
            return button;
        }

        // "In Focus" is conditional: the overlay can also be open in Table or Windows view.
        public static string Scope(string profile, CommanderDeckBackdrop.Mat? deck, bool hasStone, bool hasAstral)
        {
            var specific = deck switch
            {
                CommanderDeckBackdrop.Mat.Stone => CommanderBackdropChoice.Stone,
                CommanderDeckBackdrop.Mat.Astral => CommanderBackdropChoice.Astral,
                _ => null,
            };
            string requested = specific ?? profile;
            string effective = CommanderBackdropChoice.Effective(requested, hasStone, hasAstral);
            string owner = specific == null ? "For decks that inherit."
                : specific == CommanderBackdropChoice.Astral ? "Deck override: Astral." : "Deck override: Stone.";
            string detail = effective == null ? "Usual table in Focus.\nBuilt-in mats unavailable."
                : requested == CommanderBackdropChoice.Astral && effective != requested
                    ? "Stone fallback in Focus.\nAstral art unavailable."
                    : "Commander Focus (3+).\n1 / 2 set the default.";
            return owner + "\n" + detail;
        }

        void Refresh()
        {
            bool pickedAstral = profile.Selected == CommanderBackdropChoice.Astral;
            hint.text = Scope(profile.Selected, deckOverride, hasStone, hasAstral);
            stone.interactable = hasStone || pickedAstral; // reset a saved Astral even without the assets
            astral.interactable = hasAstral;
            Style(stone, pickedAstral ? "1   Reset to Stone" : hasStone ? "1   Stone default" : "Stone default", !pickedAstral);
            Style(astral, pickedAstral ? hasAstral ? "2   Astral default" : "Astral default"
                : hasAstral ? "2   Astral" : "Astral unavailable", pickedAstral);
        }

        static void Style(Button button, string text, bool selected)
        {
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.text = text;
            label.color = selected ? Theme.Gold : Theme.Text;
            label.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
            button.GetComponent<Image>().color = selected ? Theme.PanelActive : Theme.Background;
        }

        void Choose(Button button, string id)
        {
            if (!isActiveAndEnabled || !button.IsInteractable() || !profile.Equip(id)) return;
            Refresh(); // don't rebuild the list or lose the query / scroll position
            changed?.Invoke();
        }

        void Update()
        {
            // Global EventSystem navigation is off. Only use the advertised keys when the
            // full row is visible, not when typing/searching or behind a modal.
            bool one = Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1);
            bool two = Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2);
            if (one == two || viewport == null || Ui.Typing() || EscapeMenu.HasKeyboard || requestOpen?.Invoke() == true ||
                CardDetails.IsOpen || PrintingPicker.IsOpen || Input.GetKeyDown(KeyCode.Escape) ||
                Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return;
            var button = one ? stone : astral;
            if (HasKeyboardTarget(button))
                Choose(button, one ? CommanderBackdropChoice.Stone : CommanderBackdropChoice.Astral);
        }

        bool HasKeyboardTarget(Button button)
        {
            var events = EventSystem.current;
            if (events == null || !isActiveAndEnabled || !button.IsInteractable()) return false;
            var focus = events.currentSelectedGameObject;
            if (focus != null && focus.GetComponentInParent<TMP_InputField>() != null) return false;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, transform);
            if (bounds.min.y < viewport.rect.yMin || bounds.max.y > viewport.rect.yMax) return false;

            // Settings uses the app's overlay canvas. A modal layer or another window
            // covering the tile must win just as it does for a pointer click.
            var rect = (RectTransform)button.transform;
            var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = point }, hits);
            return hits.Count != 0 && hits[0].gameObject == button.gameObject;
        }
    }
}
