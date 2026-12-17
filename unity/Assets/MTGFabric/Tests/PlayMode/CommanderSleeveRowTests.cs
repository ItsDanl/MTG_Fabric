using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Result = MTGFabric.Game.CommanderSleeveChoice.WriteResult;

namespace MTGFabric.Tests
{
    public sealed class CommanderSleeveRowTests
    {
        [Test]
        public void LibraryPreviewsAndResetKeepStockBackUnchanged()
        {
            var writes = new List<string>();
            var profile = new CommanderSleeveChoice(null, id => { writes.Add(id); return writes.Count != 2 ? Result.Saved : Result.NotSaved; });
            var view = Ui.Rect(null, "Sleeve viewport");
            var row = Ui.Rect(view, "Sleeve test");
            var stock = TableArt.CardBack;
            try
            {
                row.sizeDelta = new Vector2(800, 164);
                int equipped = 0;
                CommanderSleeveRow.Bind(row, profile, () => equipped++, view, () => false);
                var first = row.Find("Equip Compass").GetComponent<Button>();
                var second = row.Find("Equip Tideweave").GetComponent<Button>();
                Image Preview(Button button) => button.transform.Find("Preview").GetComponent<Image>();
                Assert.That(first.GetComponentInChildren<TMP_Text>().text, Does.StartWith("5"));
                Assert.That(second.GetComponentInChildren<TMP_Text>().text, Does.StartWith("6"));
                Assert.That(row.Find("Scope").GetComponent<TMP_Text>().text, Does.Contain("5 or 6"));
                Assert.That(Preview(first).sprite, Is.SameAs(stock));
                Assert.That(Preview(first).raycastTarget || Preview(second).raycastTarget, Is.False);
                second.onClick.Invoke();
                Assert.That(Preview(second).sprite, Is.SameAs(CommanderSleeveArt.For(profile.Selected)).And.Not.SameAs(stock));
                Assert.That(first.GetComponentInChildren<TMP_Text>().text, Does.Contain("Reset"));
                Assert.That(TableArt.CardBack, Is.SameAs(stock));
                row.gameObject.SetActive(false);
                first.onClick.Invoke();
                Assert.That(writes.Count, Is.EqualTo(1));
                row.gameObject.SetActive(true);
                first.onClick.Invoke(); // memory store refuses the second write
                Assert.That(row.Find("Scope").GetComponent<TMP_Text>().text, Does.Contain("unchanged"));
                Assert.That(equipped, Is.EqualTo(1));
                Assert.That(profile.Selected, Is.EqualTo("tideweave"));
                first.onClick.Invoke();
                Assert.That(CommanderSleeveArt.For(profile.Selected), Is.SameAs(stock));
                Assert.That(equipped, Is.EqualTo(2));
            }
            finally
            {
                view.gameObject.SetActive(false);
                Object.Destroy(view.gameObject);
            }
        }
    }
}
