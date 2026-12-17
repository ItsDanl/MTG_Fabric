using System.Collections.Generic;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class CommanderBackdropRowTests
    {
        [Test]
        public void TilesPreviewAndResetTheProfileWithoutChangingTheBoundDeck()
        {
            // Deliberately bind an in-memory store rather than touching a player's preferences.
            var saved = new List<string>();
            var profile = new CommanderBackdropChoice("stone", saved.Add);
            var view = Ui.Rect(null, "Test viewport");
            try
            {
                view.sizeDelta = new Vector2(800, 500);
                var tile = Ui.Panel(view, "Commander tabletop", Color.black);
                tile.rectTransform.sizeDelta = new Vector2(800, 164);
                int callbacks = 0;
                tile.gameObject.AddComponent<CommanderBackdropRow>().Bind(profile, view, () => false, () => callbacks++,
                    CommanderDeckBackdrop.Mat.Stone);
                var scope = tile.transform.Find("Scope").GetComponent<TMP_Text>();
                Assert.That(scope.text, Does.Contain("Deck override: Stone"));
                var stone = tile.transform.Find("Equip Stone").GetComponent<Button>();
                var astral = tile.transform.Find("Equip Astral").GetComponent<Button>();
                var draw = typeof(CommanderTableSurface).GetMethod("Backdrop", BindingFlags.Static | BindingFlags.NonPublic);
                Sprite Selected() => (Sprite)draw.Invoke(null, new object[] { profile.Selected });
                Image Preview(Button b) => b.transform.Find("Preview").GetComponent<Image>();
                Assert.That(Preview(stone).raycastTarget || Preview(astral).raycastTarget, Is.False);
                Assert.That(Preview(stone).sprite, Is.Not.Null);
                Assert.That(Preview(astral).sprite, Is.Not.Null.And.Not.SameAs(Preview(stone).sprite));
                Assert.That(Selected(), Is.SameAs(Preview(stone).sprite));
                Assert.That(saved, Is.Empty);
                astral.onClick.Invoke();
                Assert.That(Selected(), Is.SameAs(Preview(astral).sprite));
                Assert.That(scope.text, Does.Contain("Deck override: Stone"));
                Assert.That(astral.GetComponentInChildren<TMP_Text>().text, Does.Contain("Astral default"));
                Assert.That(stone.GetComponentInChildren<TMP_Text>().text, Does.Contain("Reset to Stone"));
                astral.onClick.Invoke();
                tile.gameObject.SetActive(false);
                stone.onClick.Invoke(); // stale click on a filtered row
                Assert.That(profile.Selected, Is.EqualTo("astral"));
                tile.gameObject.SetActive(true);
                stone.onClick.Invoke();
                Assert.That(Selected(), Is.SameAs(Preview(stone).sprite));
                CollectionAssert.AreEqual(new[] { "astral", "stone" }, saved);
                Assert.That(callbacks, Is.EqualTo(2));
            }
            finally
            {
                view.gameObject.SetActive(false);
                Object.Destroy(view.gameObject);
            }
        }
    }
}
