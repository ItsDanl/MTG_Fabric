using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MTGFabric.Campaign;
using MTGFabric.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MTGFabric.Tests
{
    /// <summary>The actual campaign UI, with an in-memory host snapshot; no campaign, save, remote service or Forge process.</summary>
    public class CampaignMerchantViewTest
    {
        [UnityTest]
        public IEnumerator InspectAndSearchWithoutBuyingThenExplicitlyBuyAtTheCurrentPrice()
        {
            var layer = new GameObject("Merchant smoke", typeof(RectTransform), typeof(Canvas));
            layer.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var host = new ShopHost();
            var view = new CampaignScreen(layer.transform, host, null, () => null, () => { });
            try
            {
                Button("Button Equipment", prefix: true).onClick.Invoke();
                var input = Active<TMP_InputField>("Search this stall");
                input.text = "costly boots";
                yield return new WaitForSecondsRealtime(0.18f);
                view.Tick();
                Assert.IsNull(Find<Button>("Inspect " + host.Pendant.name), "only matches remain on the shelf");
                Button("Inspect " + host.Boots.name).onClick.Invoke();
                Assert.IsFalse(Button("Buy inspected equipment").interactable, "unaffordable gear remains inspectable");
                Assert.AreEqual(0, host.Orders);

                input.text = "hunter beast";
                yield return new WaitForSecondsRealtime(0.18f);
                view.Tick();
                Assert.IsNull(Find<Button>("Inspect " + host.Boots.name));
                Button("Inspect " + host.Pendant.name).onClick.Invoke();
                var oldQuote = Button("Buy inspected equipment");
                Assert.IsTrue(oldQuote.interactable);
                Assert.AreEqual(0, host.Orders, "inspection is not a purchase");
                Assert.AreEqual(40, host.Me.gold);
                Assert.IsEmpty(host.Me.gear);

                host.Run.shop.discountPercent = 25;
                oldQuote.onClick.Invoke();
                Assert.AreEqual(0, host.Orders, "do not send an order for a price the UI has not shown");
                var buy = Button("Buy inspected equipment");
                StringAssert.Contains("15 gold", buy.GetComponentInChildren<TextMeshProUGUI>().text);
                buy.onClick.Invoke();
                Assert.AreEqual(1, host.Orders, "one explicit click sends exactly one order");
                Assert.AreEqual(25, host.Me.gold);
                Assert.AreEqual(new[] { host.Pendant.name }, host.Me.gear);

                Button("Inspect " + host.Pendant.name).onClick.Invoke();
                buy = Button("Buy inspected equipment");
                Assert.IsFalse(buy.interactable, "sold stock stays inspectable");
                StringAssert.Contains("Sold", buy.GetComponentInChildren<TextMeshProUGUI>().text);
            }
            finally
            {
                view.Destroy();
                Object.Destroy(layer);
            }

            T Find<T>(string name, bool prefix = false) where T : Component =>
                layer.GetComponentsInChildren<T>().FirstOrDefault(c => prefix ? c.name.StartsWith(name, StringComparison.Ordinal) : c.name == name);

            T Active<T>(string name, bool prefix = false) where T : Component
            {
                var c = Find<T>(name, prefix);
                Assert.IsNotNull(c, "merchant control: " + name);
                return c;
            }

            Button Button(string name, bool prefix = false) => Active<Button>(name, prefix);
        }

        sealed class ShopHost : ICampaignSession
        {
            public RunState Run { get; } = new RunState
            {
                status = RunState.Status.Room,
                room = Encounter.Kinds.Shop,
                current = new Encounter { id = 12 },
            };
            public string MyHeroId => Me.id;
            public bool IsHost => false;
            public string Problem => null;
            public event Action Changed;
            public int Orders { get; private set; }
            public readonly Hero Me = new Hero { id = "merchant-smoke", name = "Shopper", gold = 40 };
            public readonly Item Pendant = new Item { name = "Smoke Hunter Pendant", slot = "Neck", price = 20, about = "Starts with a Beast." };
            public readonly Item Boots = new Item { name = "Smoke Costly Boots", slot = "Boots", price = 60, about = "Travel quickly." };

            public ShopHost()
            {
                Items.Remember(Pendant);
                Items.Remember(Boots);
                Run.heroes.Add(Me);
                Run.shelves["Creatures"] = new List<string>();
                Run.shopItems.Add(Pendant.name);
                Run.shopItems.Add(Boots.name);
                Run.choices[Me.id] = new List<string> { "leave" };
            }

            public void BuyItem(string item)
            {
                Orders++;
                if (Rooms.BuyItem(Run, Me.id, Items.Find(null, item), null)) Changed?.Invoke();
            }

            public void Dispose() { }
            public void Pump() { }
            public void ChooseStarter(string starter) { }
            public void Vote(int nodeId) { }
            public void Rename(string heroId, string name) { }
            public void PickReward(string card) { }
            public void Choose(string option) { }
            public void Buy(string card) { }
            public void MoveCard(string card, bool toDeck) { }
            public void Share(string kind, string what) { }
            public void Grab(string kind, string what) { }
            public void OpenPack(string packId) { }
            public void Equip(string item) { }
            public void Unequip(string item) { }
        }
    }
}
