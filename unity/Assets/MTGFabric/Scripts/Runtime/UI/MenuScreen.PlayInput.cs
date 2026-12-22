using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    public sealed partial class MenuScreen
    {
        MoveDirection heldPlayDirection;
        float nextPlayMove;
        bool playTypingPreviousFrame;

        // Do not turn on EventSystem navigation globally: Submit includes Space, which already advances matches.
        RectTransform ActivePlaySurface()
        {
            if (!root.gameObject.activeInHierarchy || deckChooser != null ||
                (importPopup != null && importPopup.gameObject.activeSelf) ||
                EscapeMenu.HasKeyboard || PrintingPicker.IsOpen)
                return null;
            if (audienceHub.gameObject.activeSelf) return audienceHub;
            if (modeHub.gameObject.activeSelf) return modeHub;
            if (playPage.gameObject.activeSelf) return playPage;
            if (campaignPage.gameObject.activeSelf) return campaignPage;
            return standardPage != null && standardPage.gameObject.activeSelf ? standardPage : null;
        }

        Button InitialPlayFocus(RectTransform page)
        {
            if (page == audienceHub) return mode.WithFriends ? multiAudience : singleAudience;
            if (page == modeHub)
            {
                var card = modeCards[mode.Mode];
                return card.gameObject.activeInHierarchy ? card : modeCards[PlayKind.Commander];
            }
            if (page == playPage)
            {
                if (!mode.IsTable) return setupBack;
                var row = mode.WithFriends ? hostFriendsRow : overlord ? difficultyRow : countRow;
                return CurrentSetupChoice(row) ?? setupBack;
            }
            if (page == campaignPage) return firstCampaignResume != null ? firstCampaignResume : newRun.interactable ? newRun : campaignBack;
            return standardQuickPlay?.InitialFocus;
        }

        // The selected chip is input-safe: submitting it again only reaffirms the current value.
        static Button CurrentSetupChoice(RectTransform row)
        {
            Button first = null;
            foreach (var b in row.GetComponentsInChildren<Button>())
            {
                if (!b.isActiveAndEnabled || !b.IsInteractable()) continue;
                if (b.TryGetComponent<ChosenMark>(out var mark) && mark.On) return b;
                if (first == null) first = b;
            }
            return first;
        }

        void TickPlayNavigation()
        {
            var es = EventSystem.current;
            var current = es == null ? null : es.currentSelectedGameObject;
            bool wasTyping = playTypingPreviousFrame;
            bool typing = current != null && current.GetComponent<TMPro.TMP_InputField>() is TMPro.TMP_InputField text && text.isFocused;
            bool active = ActivePlaySurface() != null;
            playTypingPreviousFrame = active && typing;
            if (!active || typing || wasTyping || UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                heldPlayDirection = MoveDirection.None;
                return;
            }

            float x = UnityEngine.Input.GetAxisRaw("Horizontal"), y = UnityEngine.Input.GetAxisRaw("Vertical");
            var direction = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) < .55f ? MoveDirection.None
                : Mathf.Abs(x) >= Mathf.Abs(y) ? (x < 0 ? MoveDirection.Left : MoveDirection.Right)
                                              : (y < 0 ? MoveDirection.Down : MoveDirection.Up);
            float now = Time.unscaledTime;
            bool move = direction != MoveDirection.None && (heldPlayDirection != direction || now >= nextPlayMove);
            if (move) nextPlayMove = now + (heldPlayDirection == direction ? .13f : .35f);
            heldPlayDirection = direction;

            if (move) HandlePlayNavigation(direction, false);
            else if (UnityEngine.Input.GetButtonDown("Submit")) HandlePlayNavigation(MoveDirection.None, true);
        }

        // The app's frame input and the test fixture dispatch through the same scoped, mounted controls.
        internal bool HandlePlayNavigation(MoveDirection direction, bool submit)
        {
            var es = EventSystem.current;
            var page = ActivePlaySurface();
            if (es == null || page == null) return false;
            var selected = es.currentSelectedGameObject;
            if (selected != null && selected.GetComponent<TMPro.TMP_InputField>() is TMPro.TMP_InputField field && field.isFocused)
                return false;
            if (!InsidePlaySurface(selected, page))
            {
                // A pointer click can clear focus. Restore it on the first key, but don't launch anything.
                var initial = InitialPlayFocus(page);
                FocusModeControl(initial);
                RevealPlayFocus(initial);
                return initial != null;
            }

            if (submit)
            {
                var siblings = selected.transform.parent;
                string name = selected.name;
                bool handled = ExecuteEvents.Execute(selected, new BaseEventData(es), ExecuteEvents.submitHandler);
                if (siblings != null && page == ActivePlaySurface() && !InsidePlaySurface(es.currentSelectedGameObject, page))
                {
                    foreach (Transform peer in siblings)
                    {
                        if (peer.name != name || !InsidePlaySurface(peer.gameObject, page)) continue;
                        es.SetSelectedGameObject(peer.gameObject);
                        break;
                    }
                }
                return handled;
            }
            if (direction == MoveDirection.None) return false;
            var current = selected.GetComponent<Selectable>();
            if (current == null) return false;
            // An obvious Up path to return from the landing control in the setup pages.
            if (direction == MoveDirection.Up && selected == InitialPlayFocus(page)?.gameObject &&
                (page == playPage || page == campaignPage || page == standardPage))
            {
                var back = page == playPage ? setupBack : page == campaignPage ? campaignBack : standardBack;
                if (back != current) { FocusModeControl(back); return true; }
            }
            var next = direction == MoveDirection.Left ? current.FindSelectableOnLeft()
                : direction == MoveDirection.Right ? current.FindSelectableOnRight()
                : direction == MoveDirection.Up ? current.FindSelectableOnUp()
                : current.FindSelectableOnDown();
            if (next == null || !InsidePlaySurface(next.gameObject, page)) return false;
            var move = new AxisEventData(es) { moveDir = direction, selectedObject = selected };
            ExecuteEvents.Execute(selected, move, ExecuteEvents.moveHandler);
            RevealPlayFocus(next);
            return es.currentSelectedGameObject == next.gameObject;
        }

        static bool InsidePlaySurface(GameObject target, RectTransform page)
        {
            if (target == null || !target.activeInHierarchy || !target.transform.IsChildOf(page)) return false;
            var selectable = target.GetComponent<Selectable>();
            return selectable != null && selectable.isActiveAndEnabled && selectable.IsInteractable();
        }

        static void RevealPlayFocus(Selectable selectable)
        {
            if (selectable == null) return;
            var scroll = selectable.GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.viewport == null || !scroll.vertical || scroll.content == null) return;
            float range = scroll.content.rect.height - scroll.viewport.rect.height;
            if (range <= 0) return;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, selectable.transform);
            var view = scroll.viewport.rect;
            float delta = bounds.max.y > view.yMax ? bounds.max.y - view.yMax
                : bounds.min.y < view.yMin ? bounds.min.y - view.yMin : 0;
            if (Mathf.Abs(delta) > .1f)
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + delta / range);
            }
        }

        void LinkModeCards()
        {
            var commander = modeCards[PlayKind.Commander];
            var overlordCard = modeCards[PlayKind.Overlord];
            var campaign = modeCards[PlayKind.Campaign];
            var standard = modeCards[PlayKind.Standard];
            var test = modeCards[PlayKind.Test];
            bool hasStandard = standard.gameObject.activeSelf, hasTest = test.gameObject.activeSelf;
            var leftBottom = hasStandard ? standard : hasTest ? test : null;
            var middleBottom = hasStandard && hasTest ? test : null;
            Link(modeBack, null, commander, null, null);
            Link(commander, modeBack, leftBottom, null, overlordCard);
            Link(overlordCard, modeBack, middleBottom, commander, campaign);
            Link(campaign, modeBack, null, overlordCard, null);
            Link(standard, commander, null, null, hasTest ? test : null);
            Link(test, hasStandard ? overlordCard : commander, null, hasStandard ? standard : null, null);
        }

        static void Link(Button control, Selectable up, Selectable down, Selectable left, Selectable right)
        {
            control.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down,
                selectOnLeft = left, selectOnRight = right
            };
        }
    }
}
