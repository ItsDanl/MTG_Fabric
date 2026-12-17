using System.Collections.Generic;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderHeroIconRowTests
    {
        [Test]
        public void SettingsTilesPaintOnlyTheLocalPinWithoutRebuildingOrChangingTheLabel()
        {
            var saved = new List<string>();
            var profile = new CommanderHeroIconChoice(null, id => { saved.Add(id); return CommanderHeroIconChoice.WriteResult.Saved; });
            var root = Ui.Rect(null, "Badge fixture");
            try
            {
                root.gameObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var row = Ui.Rect(root, "Hero badge icon");
                row.sizeDelta = new Vector2(800, 136);
                int changes = 0;
                CommanderHeroIconRow.Bind(row, profile, () => ++changes);
                var plain = row.Find("Equip Plain").GetComponent<Button>();
                var owl = row.Find("Equip Owl").GetComponent<Button>();
                var preview = owl.transform.Find("Preview/Badge/Owl pin").GetComponent<Image>();
                Assert.IsFalse(preview.raycastTarget);
                Assert.IsNotNull(preview.sprite);

                var hello = new HelloMessage { gameType = "Commander" };
                var state = new StateMessage();
                for (int i = 0; i < 3; ++i) state.players.Add(new PlayerState { id = i });
                var local = new HashSet<int> { 2 };
                var details = Ui.Text(root, Icons.Game(Icons.Cards) + " 7<space=11px>" + Icons.Game(Icons.Book) + " 91", 20);
                var rt = details.rectTransform;
                rt.pivot = new Vector2(0, 1);
                rt.sizeDelta = new Vector2(138, 54);
                details.overflowMode = TextOverflowModes.Overflow;
                var format = typeof(CommanderSeatType).GetMethod("Badge", BindingFlags.Static | BindingFlags.NonPublic);
                var name = (TextMeshProUGUI)format.Invoke(null, new object[] { details, "You" });
                string counts = details.text;
                var badge = new CommanderHeroIcon(details, name, 2);
                void Draw(BoardView view = BoardView.Focus, bool live = true)
                {
                    Canvas.ForceUpdateCanvases();
                    name.ForceMeshUpdate();
                    details.ForceMeshUpdate();
                    badge.Refresh(view, live, hello, state, local, profile.Selected);
                }
                Draw();
                Assert.IsNull(rt.Find("Owl pin"));
                Assert.IsEmpty(saved);
                owl.onClick.Invoke();
                owl.onClick.Invoke();
                Draw();
                var pin = rt.Find("Owl pin").GetComponent<Image>();
                Assert.IsTrue(pin.enabled);
                Assert.IsFalse(pin.raycastTarget);
                Assert.AreSame(preview.sprite, pin.sprite);
                Assert.AreEqual("You", name.text);
                Assert.AreEqual(counts, details.text);
                Assert.AreEqual(new Vector2(138, 54), rt.sizeDelta);

                Draw(BoardView.Table);
                Assert.IsFalse(pin.enabled);
                Draw(BoardView.Windows);
                Assert.IsFalse(pin.enabled);
                Draw(live: false); // an old board may remain visible during rejoin
                Assert.IsFalse(pin.enabled);
                Draw();
                Assert.IsTrue(pin.enabled);
                local.Add(0);
                Draw();
                Assert.IsFalse(pin.enabled);
                local.Remove(0);
                rt.sizeDelta = new Vector2(55, 54);
                Draw();
                Assert.IsFalse(pin.enabled);
                rt.sizeDelta = new Vector2(138, 54);
                Draw();
                Assert.IsTrue(pin.enabled);
                row.gameObject.SetActive(false);
                plain.onClick.Invoke();
                Assert.AreEqual("owl", profile.Selected);
                row.gameObject.SetActive(true);
                plain.onClick.Invoke();
                Draw();
                Assert.IsFalse(pin.enabled);
                CollectionAssert.AreEqual(new[] { "owl", "plain" }, saved);
                Assert.AreEqual(2, changes);

                preview.sprite = null;
                owl.onClick.Invoke();
                Assert.IsFalse(owl.IsInteractable());
                Assert.IsFalse(preview.enabled);
                Assert.AreEqual("plain", profile.Selected);
                Assert.AreEqual(2, saved.Count, "unavailable art must not be saved");
            }
            finally
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
            }
        }
    }
}
