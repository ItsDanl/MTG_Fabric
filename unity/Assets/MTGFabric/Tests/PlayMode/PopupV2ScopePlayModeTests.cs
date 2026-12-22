using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class PopupV2ScopePlayModeTests
    {
        sealed class MountedPopup
        {
            internal readonly GameObject Canvas;
            internal readonly EventSystem Events;
            readonly GameObject ownedEvents;
            readonly GameObject priorSelected;
            readonly bool priorNavigation;

            internal MountedPopup()
            {
                Canvas = new GameObject("Synthetic popup navigation", typeof(RectTransform),
                    typeof(Canvas), typeof(GraphicRaycaster));
                Canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                Events = EventSystem.current;
                if (Events == null)
                {
                    ownedEvents = new GameObject("Synthetic popup events", typeof(EventSystem));
                    Events = ownedEvents.GetComponent<EventSystem>();
                }
                priorSelected = Events.currentSelectedGameObject;
                priorNavigation = Events.sendNavigationEvents;
                Events.sendNavigationEvents = false;
                Events.SetSelectedGameObject(null);
            }

            internal RectTransform Host(Vector2 size)
            {
                var host = Ui.Panel(Canvas.transform, "Synthetic popup host", Color.clear, false).rectTransform;
                host.anchorMin = host.anchorMax = host.pivot = Vector2.one * .5f;
                host.sizeDelta = size;
                return host;
            }

            internal void Dispose()
            {
                if (Events != null)
                {
                    Events.SetSelectedGameObject(priorSelected);
                    Events.sendNavigationEvents = priorNavigation;
                }
                Object.DestroyImmediate(Canvas);
                if (ownedEvents != null) Object.DestroyImmediate(ownedEvents);
            }
        }

        static object Navigator()
        {
            var type = typeof(Stage).Assembly.GetType("MTGFabric.UI.PopupNavigation");
            Assert.NotNull(type);
            return System.Activator.CreateInstance(type, nonPublic: true);
        }

        static object Navigate(object navigation, string method, params object[] args)
        {
            var seam = navigation.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(seam);
            return seam.Invoke(navigation, args);
        }

        [UnityTest, Explicit("Mounted synthetic popup keyboard only, on separately approved disposable Unity host.")]
        public IEnumerator LiveQuestionOnlySubmitsTheExplicitlyFocusedAnswer()
        {
            var mount = new MountedPopup();
            try
            {
                var host = mount.Host(new Vector2(740, 450));
                int backdropCalls = 0, noCalls = 0, yesCalls = 0;
                var backdrop = Ui.Button(host, "Behind modal", () => backdropCalls++);
                const string name = "Asmoranomardicadaistinaculdacar, Commander of the Far Shore";
                var choices = Stage.Question(host, "Move commander?", "The displayed answer is still your choice.", name);
                var no = Ui.Button(choices, "Leave it", () => noCalls++);
                var yes = Ui.Button(choices, "Command zone", () => yesCalls++);
                Stage.Answer(no, false);
                Stage.Answer(yes, true);
                var scope = (RectTransform)host.Find("Question");
                Assert.NotNull(scope);
                Assert.IsTrue(choices.IsChildOf(scope));
                yield return null;
                mount.Events.SetSelectedGameObject(backdrop.gameObject);
                var nav = Navigator();
                var decorative = Ui.Clickable(Ui.Rect(scope, "Pointer shield").gameObject, () => backdropCalls++);
                decorative.navigation = new Navigation { mode = Navigation.Mode.None };

                Navigate(nav, "Dispatch", scope, MoveDirection.None, false, false, true, no);
                Assert.AreSame(no.gameObject, mount.Events.currentSelectedGameObject);
                Assert.That((backdropCalls, noCalls, yesCalls), Is.EqualTo((0, 0, 0)));

                yield return null;
                Navigate(nav, "Dispatch", scope, MoveDirection.None, false, false, true, no);
                Assert.That((backdropCalls, noCalls, yesCalls), Is.EqualTo((0, 1, 0)));
                Navigate(nav, "Dispatch", scope, MoveDirection.None, true, false, false, no);
                Assert.AreSame(yes.gameObject, mount.Events.currentSelectedGameObject);
                Navigate(nav, "Dispatch", scope, MoveDirection.None, true, false, false, no);
                Assert.AreSame(no.gameObject, mount.Events.currentSelectedGameObject, "Tab must skip the pointer-only shield.");
                Assert.That((backdropCalls, noCalls, yesCalls), Is.EqualTo((0, 1, 0)));
                Assert.IsFalse(mount.Events.sendNavigationEvents, "Popup navigation must remain local.");
            }
            finally { mount.Dispose(); }
        }

        [UnityTest, Explicit("Mounted synthetic transfer text focus only, on separately approved disposable Unity host.")]
        public IEnumerator TransferScopeDoesNotSubmitFromScrimOrBehindAFocusedDraft()
        {
            var mount = new MountedPopup();
            try
            {
                var host = mount.Host(new Vector2(540, 540));
                int dismiss = 0, apply = 0, reads = 0;
                var build = typeof(DeckEditor).GetMethod("BuildTransferPopup", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.NotNull(build);
                object[] args = { host, "Import", 640f, (System.Action)(() => dismiss++), null, null, 840f };
                var overlay = (RectTransform)build.Invoke(null, args);
                var box = (RectTransform)args[4];
                var footer = (RectTransform)args[5];
                var field = DeckPasteControl.Build(box, "Synthetic draft", out _, () => { reads++; return ""; });
                const string draft = "1 Original draft card";
                field.text = draft;
                footer.SetAsLastSibling();
                Ui.Size(footer, -1, 52, -1, 0);
                Ui.HRow(footer, 10, 0, TextAnchor.MiddleRight);
                var cancel = Ui.Button(footer, "Cancel", () => dismiss++);
                var replace = Ui.Button(footer, "Replace Deck", () => apply++);
                Ui.Size(cancel, 170, 52);
                Ui.Size(replace, 220, 52);
                yield return null;
                Canvas.ForceUpdateCanvases();
                // The frame must fit; a field's scroll content can legitimately exceed its mask.
                var corners = new Vector3[4];
                box.GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    var relative = (Vector2)host.InverseTransformPoint(corner);
                    Assert.IsTrue(host.rect.Contains(relative), "Transfer frame must stay inside its narrow host.");
                }
                var scrim = overlay.Find("Dismiss backdrop").GetComponent<Button>();
                Assert.NotNull(scrim);
                Assert.AreEqual(Navigation.Mode.None, scrim.navigation.mode);
                var nav = Navigator();

                // This production dialog scopes button movement to the panel, not its sibling dismissal scrim.
                mount.Events.SetSelectedGameObject(scrim.gameObject);
                Navigate(nav, "Dispatch", box, MoveDirection.None, false, false, true, cancel);
                Assert.AreSame(cancel.gameObject, mount.Events.currentSelectedGameObject);
                Assert.That((dismiss, apply, reads), Is.EqualTo((0, 0, 0)));

                mount.Events.SetSelectedGameObject(field.gameObject);
                field.ActivateInputField();
                yield return null;
                Assert.IsTrue(field.isFocused, "The fixture must exercise the actual active TMP editor gate.");
                Navigate(nav, "Dispatch", box, MoveDirection.None, false, false, true, cancel);
                Assert.AreSame(field.gameObject, mount.Events.currentSelectedGameObject);
                Assert.AreEqual(draft, field.text);
                Assert.That((dismiss, apply, reads), Is.EqualTo((0, 0, 0)));
            }
            finally { mount.Dispose(); }
        }

        [UnityTest, Explicit("Mounted synthetic request search, with no sockets/profile, on separately approved disposable Unity host.")]
        public IEnumerator RequestSearchSubmitDoesNotBypassPopupOwnershipOrReuseStaleRoot()
        {
            var mount = new MountedPopup();
            try
            {
                // Synthetic connected flag only. No Connect call, open socket, Forge process, or profile load.
                using var connection = new ForgeConnection();
                typeof(ForgeConnection).GetField("status", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(connection, ConnectionStatus.Connected);
                var session = (GameSession)System.Activator.CreateInstance(typeof(GameSession),
                    BindingFlags.Instance | BindingFlags.NonPublic, null,
                    new object[] { connection, new GameSession.YieldOptions(), false, false }, null);
                var request = new RequestMessage { requestId = 12, options = { new RequestOption { index = 7 }, new RequestOption { index = 9 } } };
                var pending = typeof(GameSession).GetProperty("PendingRequest").GetSetMethod(true);
                pending.Invoke(session, new object[] { request });
                bool top = true;
                var dialog = new RequestDialog(mount.Host(new Vector2(720, 520)), session, _ => { }, requestOnTop: () => top);
                dialog.Root.gameObject.SetActive(true);
                var col = Stage.Column(dialog.Root, null);
                var peek = dialog.Root.GetComponent<CanvasGroup>();
                var first = Ui.Button(col, "Visible", () => Assert.Fail("The search dispatches the request index, not a UIButton."));
                var second = Ui.Button(col, "Alternate", () => { });
                const string one = "matching";
                var items = new List<(GameObject go, string text)>
                {
                    (first.gameObject, one + "\u0001" + 7), (second.gameObject, "another\u0001" + 9)
                };
                var picks = new List<int>();
                var build = typeof(RequestDialog).GetMethod("SearchBox", BindingFlags.Instance | BindingFlags.NonPublic);
                var input = (TMP_InputField)build.Invoke(dialog, new object[] { col, request, items, (System.Action<int>)picks.Add });
                var focus = typeof(RequestDialog).GetMethod("TryFocusSearch", BindingFlags.Instance | BindingFlags.NonPublic);
                object[] focusArgs = { request, col, input };
                input.text = one;
                Assert.AreEqual(one, input.text);
                Assert.IsFalse(second.gameObject.activeSelf);
                mount.Events.SetSelectedGameObject(input.gameObject);
                top = false;
                input.onSubmit.Invoke(input.text);
                Assert.IsFalse((bool)focus.Invoke(dialog, focusArgs));
                top = true;
                peek.alpha = 0;
                input.onSubmit.Invoke(input.text);
                Assert.IsFalse((bool)focus.Invoke(dialog, focusArgs));
                peek.alpha = 1;
                first.interactable = false;
                input.onSubmit.Invoke(input.text);
                Assert.IsEmpty(picks);
                first.interactable = true;
                input.onSubmit.Invoke(input.text);
                Assert.That(picks, Is.EqualTo(new[] { 7 }));

                // Same protocol request number, a different live instance in the same reused root.
                // Let the prior frame's valid submission expire; freshness must reject it independently.
                pending.Invoke(session, new object[] { new RequestMessage { requestId = 12 } });
                yield return null;
                input.onSubmit.Invoke(input.text);
                Assert.IsFalse((bool)focus.Invoke(dialog, focusArgs));
                Assert.That(picks, Is.EqualTo(new[] { 7 }));
                Assert.AreEqual(one, input.text);
            }
            finally { mount.Dispose(); }
            yield return null; // let any scheduled former-field callback observe a destroyed scope
        }

        [UnityTest, Explicit("Mounted synthetic scroll geometry only, on separately approved disposable Unity host.")]
        public IEnumerator FocusRevealMakesBothAxesVisibleWithoutActivatingAClippedChoice()
        {
            var mount = new MountedPopup();
            try
            {
                var host = mount.Host(new Vector2(500, 450));
                var view = Ui.Panel(host, "Scrollable choices", new Color(0, 0, 0, .001f)).rectTransform;
                view.anchorMin = view.anchorMax = view.pivot = Vector2.one * .5f;
                view.sizeDelta = new Vector2(210, 160);
                view.gameObject.AddComponent<RectMask2D>();
                var scroll = view.gameObject.AddComponent<ScrollRect>();
                scroll.viewport = view;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.horizontal = scroll.vertical = true;
                var content = Ui.Rect(view, "Content");
                content.anchorMin = content.anchorMax = content.pivot = new Vector2(0, 1);
                content.sizeDelta = new Vector2(620, 460);
                scroll.content = content;
                int clicks = 0;
                var target = Ui.Button(content, "Last visible choice", () => clicks++);
                var tr = (RectTransform)target.transform;
                tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0, 1);
                tr.anchoredPosition = new Vector2(468, -371);
                tr.sizeDelta = new Vector2(132, 56);
                yield return null;
                Canvas.ForceUpdateCanvases();
                scroll.normalizedPosition = new Vector2(0, 1);
                var before = RectTransformUtility.CalculateRelativeRectTransformBounds(view, tr);
                Assert.Greater(before.min.x, view.rect.xMax);
                Assert.Less(before.max.y, view.rect.yMin);
                mount.Events.SetSelectedGameObject(target.gameObject);

                Navigate(Navigator(), "Reveal", host, tr);
                Canvas.ForceUpdateCanvases();
                var after = RectTransformUtility.CalculateRelativeRectTransformBounds(view, tr);
                Assert.That(after.min.x, Is.GreaterThanOrEqualTo(view.rect.xMin - 1));
                Assert.That(after.max.x, Is.LessThanOrEqualTo(view.rect.xMax + 1));
                Assert.That(after.min.y, Is.GreaterThanOrEqualTo(view.rect.yMin - 1));
                Assert.That(after.max.y, Is.LessThanOrEqualTo(view.rect.yMax + 1));
                Assert.AreSame(target.gameObject, mount.Events.currentSelectedGameObject);
                Assert.AreEqual(0, clicks);
            }
            finally { mount.Dispose(); }
        }
    }
}
