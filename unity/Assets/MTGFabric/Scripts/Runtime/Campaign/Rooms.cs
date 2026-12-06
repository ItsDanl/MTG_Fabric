using System;
using System.Collections.Generic;
using System.Linq;

namespace MTGFabric.Campaign
{
    /// <summary>One thing a hero can do at a non-fight node (a button on the room screen).</summary>
    public sealed class RoomOption
    {
        public readonly string id, title, about;
        public RoomOption(string id, string title, string about) { this.id = id; this.title = title; this.about = about; }
    }

    /// <summary>
    /// Rooms between fights: the shop (after every won fight), campfires and events (treasure is a reward screen,
    /// see <see cref="CampaignHost"/>).
    /// Every human hero makes their own choice; the team moves on when everyone is done. AI allies rest at campfires
    /// and skip the rest. Plain rules on <see cref="RunState"/>, so they can be tested without Unity.
    /// </summary>
    public static class Rooms
    {
        public const int RestHeal = 4, TrainMaxHp = 1;
        public const int ShopCardPrice = 12, ShopHealPrice = 10, ShopHeal = 3, ShopShelf = 24, ShopItems = 3;

        /// <summary>A reroll costs more each time in the same shop: 10, 15, 20, ...</summary>
        public static int RerollCost(RunState run) => 10 + 5 * run.rerolls;
        /// <summary>A shop card or item already bought (kept on the shelf so it doesn't shift).</summary>
        public const string SoldPrefix = "sold:";

        static readonly Dictionary<string, RoomOption> Catalogue = new[]
        {
            new RoomOption("rest", "Rest", $"Heal {RestHeal} HP."),
            new RoomOption("train", "Train", $"+{TrainMaxHp} max HP."),
            new RoomOption("heal", "Healer", $"Heal {ShopHeal} HP for {ShopHealPrice} gold."),
            new RoomOption("reroll", "Reroll", "New cards and equipment."),
            new RoomOption("leave", "Leave", "Done here."),
            new RoomOption("glade.rest", "Rest a while", "Heal 3 HP."),
            new RoomOption("glade.forage", "Forage", "+10 gold for the team."),
            new RoomOption("altar.offer", "Offer blood", "Lose 3 HP (never below 1). +30 gold for the team."),
            new RoomOption("hermit.tea", "Share their tea", "Heal 5 HP."),
            new RoomOption("hermit.lesson", "Ask for a lesson", "+1 max HP."),
            new RoomOption("gambler.bet", "Bet 20 gold", "Half the time it comes back doubled."),
        }.ToDictionary(o => o.id);

        /// <summary>Events: a title, what happens, and the choices (every event can be walked away from).</summary>
        public static readonly Dictionary<string, (string title, string text, string[] options)> Events =
            new Dictionary<string, (string, string, string[])>
            {
                ["glade"] = ("Quiet Glade", "A sunlit clearing, far from the fighting.", new[] { "glade.rest", "glade.forage" }),
                ["altar"] = ("Blood Altar", "Coins glint in a basin by an old altar. It wants something back.", new[] { "altar.offer", "leave" }),
                ["hermit"] = ("The Hermit", "An old mage waves you over to their fire.", new[] { "hermit.tea", "hermit.lesson" }),
                ["gambler"] = ("The Gambler", "A goblin shakes a cup of dice. \"Double or nothing?\"", new[] { "gambler.bet", "leave" }),
            };

        public static RoomOption Option(string id) => Catalogue.TryGetValue(id, out var o) ? o : new RoomOption(id, id, "");

        /// <summary>The team arrived at a campfire, shop or event: give every human hero their choices.</summary>
        public static void Enter(RunState run, Random rng)
        {
            var node = run.Current;
            run.choices.Clear();
            run.rewards.Clear();
            run.eventId = null;
            run.room = node?.kind;
            string[] options;
            switch (node?.kind)
            {
                case MapNode.Kinds.Campfire:
                    options = new[] { "rest", "train" };
                    foreach (var ai in run.heroes.Where(h => h.ai)) CampaignRules.Heal(ai, RestHeal);
                    break;
                case MapNode.Kinds.Shop: // old saves had shop nodes
                    OpenShop(run);
                    return;
                case MapNode.Kinds.Event:
                    var ids = Events.Keys.OrderBy(k => k).ToList();
                    run.eventId = ids[rng.Next(ids.Count)];
                    options = Events[run.eventId].options;
                    break;
                default:
                    return;
            }
            foreach (var h in run.heroes.Where(h => !h.ai)) run.choices[h.id] = options.ToList();
            run.status = RunState.Status.Room;
        }

        /// <summary>
        /// The shop after every won fight: one shelf for the team (cards found by the host, see
        /// <see cref="CampaignHost"/>; equipment), the team's gold. Everyone shops; the team moves on when all left.
        /// </summary>
        public static void OpenShop(RunState run)
        {
            run.choices.Clear();
            run.rewards.Clear();
            run.eventId = null;
            run.room = MapNode.Kinds.Shop;
            run.shopCards.Clear();
            run.shopItems.Clear();
            run.rerolls = 0;
            foreach (var h in run.heroes.Where(h => !h.ai)) run.choices[h.id] = new List<string> { "reroll", "heal", "leave" };
            run.status = RunState.Status.Room;
        }

        public static bool IsShop(RunState run) => run.status == RunState.Status.Room && run.room == MapNode.Kinds.Shop;

        /// <summary>A hero picks an option. Everything but the shop's healer and reroll finishes their visit.</summary>
        public static bool Choose(RunState run, string heroId, string optionId, Random rng)
        {
            var hero = run.Hero(heroId);
            if (run.status != RunState.Status.Room || hero == null || !run.choices.TryGetValue(heroId, out var options) ||
                !options.Contains(optionId)) return false;
            switch (optionId)
            {
                case "rest": CampaignRules.Heal(hero, RestHeal); break;
                case "train": CampaignRules.RaiseMaxHp(hero, TrainMaxHp); break;
                case "heal":
                    if (run.gold < ShopHealPrice || hero.hp >= hero.maxHp) return false;
                    run.gold -= ShopHealPrice;
                    CampaignRules.Heal(hero, ShopHeal);
                    return true; // still in the shop
                case "reroll":
                    if (run.gold < RerollCost(run)) return false;
                    run.gold -= RerollCost(run);
                    run.rerolls++;
                    run.shopCards.Clear(); // the host stocks the shelf again
                    run.shopItems.Clear();
                    return true;
                case "glade.rest": CampaignRules.Heal(hero, 3); break;
                case "glade.forage": run.gold += 10; break;
                case "altar.offer": hero.hp = Math.Max(1, hero.hp - 3); run.gold += 30; break;
                case "hermit.tea": CampaignRules.Heal(hero, 5); break;
                case "hermit.lesson": CampaignRules.RaiseMaxHp(hero, 1); break;
                case "gambler.bet":
                    if (run.gold < 20) return false;
                    run.gold += rng.Next(2) == 0 ? 20 : -20;
                    break;
            }
            Done(run, heroId);
            return true;
        }

        /// <summary>Shop: buy a card off the shelf into the team inventory.</summary>
        public static bool Buy(RunState run, string heroId, string card)
        {
            if (!IsShop(run) || !run.choices.ContainsKey(heroId) || card == null || !run.shopCards.Contains(card)) return false;
            if (run.gold < ShopCardPrice) return false;
            run.gold -= ShopCardPrice;
            run.shopCards[run.shopCards.IndexOf(card)] = SoldPrefix + card; // stays on the shelf, marked sold
            run.inventory.Add(card);
            return true;
        }

        /// <summary>Shop: a hero buys a piece of equipment and wears it at once (see <see cref="Items.Equip"/>).</summary>
        public static bool BuyItem(RunState run, string heroId, Item item, string contentRoot)
        {
            var hero = run.Hero(heroId);
            if (!IsShop(run) || hero == null || !run.choices.ContainsKey(heroId) || item == null || !run.shopItems.Contains(item.name)) return false;
            if (run.gold < item.price) return false;
            run.gold -= item.price;
            run.shopItems[run.shopItems.IndexOf(item.name)] = SoldPrefix + item.name;
            Items.Equip(hero, item, contentRoot);
            return true;
        }

        /// <summary>Stocks the shop's equipment: <see cref="ShopItems"/> random items (none the team already wears).</summary>
        public static void StockItems(RunState run, List<Item> all, Random rng)
        {
            var worn = new HashSet<string>(run.heroes.SelectMany(h => h.items));
            run.shopItems = all.Where(i => !worn.Contains(i.name) || i.Stacks).OrderBy(_ => rng.Next()).Take(ShopItems).Select(i => i.name).ToList();
        }

        static void Done(RunState run, string heroId)
        {
            run.choices.Remove(heroId);
            if (run.choices.Count > 0) return;
            if (run.Current != null) run.Current.visited = true;
            run.rewards.Clear();
            run.shopCards.Clear();
            run.shopItems.Clear();
            run.room = null;
            run.status = RunState.Status.Map;
        }
    }
}
