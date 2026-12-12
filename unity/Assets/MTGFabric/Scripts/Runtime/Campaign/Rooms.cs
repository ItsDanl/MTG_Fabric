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
        public const int ShopHealPrice = 10, ShopHeal = 3; // stall sizes and card prices: RunState.Shop (ShopRules)

        /// <summary>
        /// The shop's card stalls, one per card type: (key, Scryfall filter). Each holds
        /// <see cref="ShopRules.cardsPerStall"/> Standard cards of that type; the Equipment stall (campaign gear) is
        /// <see cref="RunState.shopItems"/>.
        /// </summary>
        public static readonly (string key, string filter)[] Stalls =
        {
            ("Creatures", "t:creature"),
            ("Instants", "t:instant"),
            ("Sorceries", "t:sorcery"),
            ("Artifacts", "t:artifact -t:creature"),
            ("Enchantments", "t:enchantment -t:creature"),
            ("Lands", "t:land -t:basic"),
            ("Planeswalkers", "t:planeswalker"),
        };

        /// <summary>
        /// Puts found cards (name, Scryfall rarity) on a stall: the first <see cref="ShopRules.cardsPerStall"/> after a
        /// shuffle, each priced by its rarity (with a small wobble) in <see cref="RunState.prices"/>.
        /// </summary>
        public static void Stock(RunState run, string stall, IEnumerable<(string name, string rarity)> found, Random rng)
        {
            var picked = found.GroupBy(f => f.name).Select(g => g.First()).OrderBy(_ => rng.Next()).Take(run.Shop.cardsPerStall).ToList();
            run.shelves[stall] = picked.Select(f => f.name).ToList();
            foreach (var (name, rarity) in picked) run.prices[name] = run.Shop.CardPrice(rarity, rng);
        }

        /// <summary>What a card on the stalls costs (a card stocked before prices existed: the uncommon price).</summary>
        public static int CardPrice(RunState run, string card) =>
            card != null && run.prices.TryGetValue(card, out int price) ? price : run.Shop.CardPrice(null);

        /// <summary>What a piece of equipment costs here (its price, after any shop discount).</summary>
        public static int ItemPrice(RunState run, Item item) => run.Shop.Discounted(item.price);

        /// <summary>A card on any stall (sold or not): which stall's shelf holds it, or null.</summary>
        public static List<string> ShelfOf(RunState run, string card) =>
            run.shelves.Values.FirstOrDefault(shelf => shelf.Contains(card));
        public const int HoardGold = 25, HoardCurse = 4, ArmoryCost = 2, WellPrice = 15, SeerPrice = 10;

        /// <summary>A reroll costs more each time in the same shop: 10, 15, 20, ...</summary>
        public static int RerollCost(RunState run) => 10 + 5 * run.rerolls;
        /// <summary>A shop card or item already bought (kept on the shelf so it doesn't shift).</summary>
        public const string SoldPrefix = "sold:";

        static readonly Dictionary<string, RoomOption> Catalogue = new[]
        {
            new RoomOption("rest", "Rest", $"Heal {RestHeal} HP"),
            new RoomOption("train", "Train", $"+{TrainMaxHp} max HP"),
            new RoomOption("heal", "Healer", $"+{ShopHeal} HP · {ShopHealPrice} gold"),
            new RoomOption("reroll", "Reroll", ""),
            new RoomOption("leave", "Leave", ""),
            new RoomOption("back", "Back to shop", "Changed your mind? Shop some more"),
            new RoomOption("glade.rest", "Rest a while", "Heal 3 HP"),
            new RoomOption("glade.forage", "Forage", "+10 gold"),
            new RoomOption("altar.offer", "Offer blood", "−3 HP, +30 gold"),
            new RoomOption("hermit.tea", "Share their tea", "Heal 5 HP"),
            new RoomOption("hermit.lesson", "Ask for a lesson", "+1 max HP"),
            new RoomOption("gambler.bet", "Bet 20 gold", "50%: +20 gold, else −20"),
            new RoomOption("hoard.take", "Fill your pockets", $"+{HoardGold} gold, next enemy +{HoardCurse} life"),
            new RoomOption("armory.take", "Take the gear", $"Random equipment, −{ArmoryCost} HP"),
            new RoomOption("well.wish", "Make a wish", $"−{WellPrice} gold, +1 max HP"),
            new RoomOption("sparring.fight", "Step into the ring", "−3 HP, +2 max HP"),
            new RoomOption("sparring.watch", "Watch and learn", "Heal 2 HP"),
            new RoomOption("seer.read", "Have your fortune read", $"−{SeerPrice} gold, next floor deals 5 cards"),
        }.ToDictionary(o => o.id);

        /// <summary>Events: a title, what happens, and the choices (every event can be walked away from).</summary>
        public static readonly Dictionary<string, (string title, string text, string[] options)> Events =
            new Dictionary<string, (string, string, string[])>
            {
                ["glade"] = ("Quiet Glade", "A sunlit clearing, far from the fighting.", new[] { "glade.rest", "glade.forage" }),
                ["altar"] = ("Blood Altar", "Coins glint in a basin by an old altar. It wants something back.", new[] { "altar.offer", "leave" }),
                ["hermit"] = ("The Hermit", "An old mage waves you over to their fire.", new[] { "hermit.tea", "hermit.lesson" }),
                ["gambler"] = ("The Gambler", "A goblin shakes a cup of dice. \"Double or nothing?\"", new[] { "gambler.bet", "leave" }),
                ["hoard"] = ("Cursed Hoard", "A dragon's gold, unguarded. Too easy.", new[] { "hoard.take", "leave" }),
                ["armory"] = ("Abandoned Armory", "Rusted racks, and one piece still worth wearing. Something bites.", new[] { "armory.take", "leave" }),
                ["well"] = ("Wishing Well", "Coins glitter at the bottom. Some wishes come true.", new[] { "well.wish", "leave" }),
                ["sparring"] = ("Sparring Ring", "Veterans trade blows for practice. They don't hold back.", new[] { "sparring.fight", "sparring.watch" }),
                ["seer"] = ("The Seer", "\"I see many roads ahead of you. For a price, I'll show you another.\"", new[] { "seer.read", "leave" }),
            };

        public static RoomOption Option(string id) => Catalogue.TryGetValue(id, out var o) ? o : new RoomOption(id, id, "");

        /// <summary>The team arrived at a campfire or event: give every human hero their choices.</summary>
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
                case Encounter.Kinds.Campfire:
                    options = new[] { "rest", "train" };
                    // AI allies choose by themselves: train when at full health, else rest.
                    foreach (var ai in run.heroes.Where(h => h.ai))
                        if (ai.hp >= ai.maxHp) CampaignRules.RaiseMaxHp(ai, TrainMaxHp); else CampaignRules.Heal(run, ai, RestHeal);
                    break;
                case Encounter.Kinds.Event:
                    if (node.eventId == null || !Events.ContainsKey(node.eventId))
                    {
                        var ids = Events.Keys.OrderBy(k => k).ToList();
                        node.eventId = ids[rng.Next(ids.Count)];
                    }
                    run.eventId = node.eventId;
                    options = Events[run.eventId].options;
                    break;
                default:
                    return;
            }
            foreach (var h in run.heroes.Where(h => !h.ai)) run.choices[h.id] = options.ToList();
            run.status = RunState.Status.Room;
        }

        /// <summary>
        /// The shop after every won fight (the host also deals the next floor's cards at once, so heroes can look ahead
        /// from the shop and come back, Slay the Spire style): one shelf for the team (cards found by the host, see
        /// <see cref="CampaignHost"/>; equipment). Everyone shops with their own gold; the team moves on when all left.
        /// </summary>
        public static void OpenShop(RunState run)
        {
            run.choices.Clear();
            run.rewards.Clear();
            run.eventId = null;
            run.room = Encounter.Kinds.Shop;
            run.shelves.Clear();
            run.prices.Clear();
            run.shopCards.Clear();
            run.shopItems.Clear();
            run.rerolls = 0;
            foreach (var h in run.heroes.Where(h => !h.ai)) run.choices[h.id] = new List<string> { "reroll", "heal", "leave" };
            run.status = RunState.Status.Room;
        }

        public static bool IsShop(RunState run) => run.status == RunState.Status.Room && run.room == Encounter.Kinds.Shop;

        /// <summary>Whether a hero could pick this option right now (gold, HP...): the button is greyed out if not.</summary>
        public static bool CanChoose(RunState run, Hero hero, string optionId)
        {
            switch (optionId)
            {
                case "heal": return Gold(hero) >= ShopHealPrice && hero != null && hero.hp < hero.maxHp;
                case "reroll": return Gold(hero) >= RerollCost(run) && run.shelves.Count > 0;
                case "gambler.bet": return Gold(hero) >= 20;
                case "well.wish": return Gold(hero) >= WellPrice;
                case "seer.read": return Gold(hero) >= SeerPrice && run.foresight == 0;
                default: return true;
            }
        }

        /// <summary>A hero's own gold (0 for nobody).</summary>
        public static int Gold(Hero hero) => hero?.gold ?? 0;

        /// <summary>
        /// Shop: a hero who pressed Leave comes back in, as long as someone else is still shopping (the shop is still
        /// open). Sent as the option "back", so no new message is needed.
        /// </summary>
        public static bool BackToShop(RunState run, string heroId)
        {
            var hero = run.Hero(heroId);
            if (!IsShop(run) || hero == null || hero.ai || run.choices.ContainsKey(heroId)) return false;
            run.choices[heroId] = new List<string> { "reroll", "heal", "leave" };
            return true;
        }

        /// <summary>A hero picks an option. Prices come out of that hero's own gold. Everything but the shop's healer and reroll finishes their visit.</summary>
        public static bool Choose(RunState run, string heroId, string optionId, Random rng, IList<Item> items = null, string contentRoot = null)
        {
            if (optionId == "back") return BackToShop(run, heroId);
            var hero = run.Hero(heroId);
            if (run.status != RunState.Status.Room || hero == null || !run.choices.TryGetValue(heroId, out var options) ||
                !options.Contains(optionId)) return false;
            switch (optionId)
            {
                case "rest": CampaignRules.Heal(run, hero, RestHeal); break;
                case "train": CampaignRules.RaiseMaxHp(hero, TrainMaxHp); break;
                case "heal":
                    if (hero.hp >= hero.maxHp || !CampaignRules.Spend(run, hero, ShopHealPrice)) return false;
                    CampaignRules.Heal(run, hero, ShopHeal);
                    return true; // still in the shop
                case "reroll":
                    if (!CampaignRules.Spend(run, hero, RerollCost(run))) return false; // whoever rerolls pays
                    run.stats.rerolls++;
                    run.rerolls++;
                    run.shelves.Clear(); // the host stocks every stall again
                    run.prices.Clear();
                    run.shopCards.Clear();
                    run.shopItems.Clear();
                    return true;
                case "glade.rest": CampaignRules.Heal(run, hero, 3); break;
                case "glade.forage": hero.gold += 10; run.stats.goldEarned += 10; break;
                case "altar.offer": hero.hp = Math.Max(1, hero.hp - 3); hero.gold += 30; run.stats.goldEarned += 30; break;
                case "hermit.tea": CampaignRules.Heal(run, hero, 5); break;
                case "hermit.lesson": CampaignRules.RaiseMaxHp(hero, 1); break;
                case "gambler.bet":
                    if (hero.gold < 20) return false;
                    bool win = rng.Next(2) == 0;
                    hero.gold += win ? 20 : -20;
                    if (win) run.stats.goldEarned += 20; else run.stats.goldSpent += 20;
                    break;
                case "hoard.take": hero.gold += HoardGold; run.stats.goldEarned += HoardGold; run.curse += HoardCurse; break;
                case "armory.take":
                {
                    var owned = new HashSet<string>(hero.items.Concat(hero.gear));
                    var pool = (items ?? new List<Item>()).Where(i => !i.Stacks && !owned.Contains(i.name) && i.price <= 120).ToList();
                    if (pool.Count == 0) return false;
                    var found = pool[rng.Next(pool.Count)];
                    Items.Remember(found);
                    hero.gear.Add(found.name); // into the hero's gear: equip it in the deck builder
                    hero.hp = Math.Max(1, hero.hp - ArmoryCost);
                    break;
                }
                case "well.wish":
                    if (!CampaignRules.Spend(run, hero, WellPrice)) return false;
                    CampaignRules.RaiseMaxHp(hero, 1);
                    break;
                case "sparring.fight": hero.hp = Math.Max(1, hero.hp - 3); CampaignRules.RaiseMaxHp(hero, 2); break;
                case "sparring.watch": CampaignRules.Heal(run, hero, 2); break;
                case "seer.read":
                    if (run.foresight > 0 || !CampaignRules.Spend(run, hero, SeerPrice)) return false;
                    run.foresight = 1;
                    break;
            }
            Done(run, heroId);
            return true;
        }

        /// <summary>Shop: buy a card off the shelf into the buyer's own cards (they can share it).</summary>
        public static bool Buy(RunState run, string heroId, string card)
        {
            var shelf = card == null ? null : ShelfOf(run, card);
            if (!IsShop(run) || !run.choices.ContainsKey(heroId) || shelf == null) return false;
            int price = CardPrice(run, card);
            if (!CampaignRules.Spend(run, run.Hero(heroId), price)) return false; // the buyer's own gold
            run.stats.cardsBought++;
            run.stats.Of(heroId).cardsBought++;
            shelf[shelf.IndexOf(card)] = SoldPrefix + card; // stays on the shelf, marked sold
            (run.Hero(heroId)?.cards ?? run.inventory).Add(card);
            return true;
        }

        /// <summary>Shop: a hero buys a piece of equipment into their gear (they equip it in the deck builder).</summary>
        public static bool BuyItem(RunState run, string heroId, Item item, string contentRoot)
        {
            var hero = run.Hero(heroId);
            if (!IsShop(run) || hero == null || !run.choices.ContainsKey(heroId) || item == null || !run.shopItems.Contains(item.name)) return false;
            int price = ItemPrice(run, item);
            if (!CampaignRules.Spend(run, hero, price)) return false; // the buyer's own gold
            run.stats.itemsBought++;
            run.stats.Of(heroId).itemsBought++;
            run.shopItems[run.shopItems.IndexOf(item.name)] = SoldPrefix + item.name;
            Items.Remember(item);
            hero.gear.Add(item.name);
            return true;
        }

        /// <summary>Stocks the shop's equipment: up to <see cref="ShopRules.itemsShown"/> random items (none the team already owns).</summary>
        public static void StockItems(RunState run, List<Item> all, Random rng)
        {
            var owned = new HashSet<string>(run.heroes.SelectMany(h => h.items.Concat(h.gear)).Concat(run.teamItems));
            run.shopItems = all.Where(i => !owned.Contains(i.name) || i.Stacks).OrderBy(_ => rng.Next()).Take(run.Shop.itemsShown).Select(i => i.name).ToList();
        }

        static void Done(RunState run, string heroId)
        {
            run.choices.Remove(heroId);
            if (run.choices.Count > 0) return;
            run.rewards.Clear();
            run.shelves.Clear();
            run.prices.Clear();
            run.shopCards.Clear();
            run.shopItems.Clear();
            run.room = null;
            run.status = RunState.Status.Map;
        }
    }
}
