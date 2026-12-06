using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Engine;
using Newtonsoft.Json;

namespace MTGFabric.Campaign
{
    /// <summary>One enemy from content/campaign/enemies.json (Forge Adventure's enemy list).</summary>
    public sealed class Enemy
    {
        public string name;
        public List<string> decks = new List<string>(); // relative to content/campaign
        public int life;
        public string colors = "";
        public bool boss, miniboss;
        public float difficulty;
    }

    public static class Enemies
    {
        static List<Enemy> cache;
        static string cachedRoot;

        public static List<Enemy> Load(string contentRoot)
        {
            if (cache != null && cachedRoot == contentRoot) return cache;
            string path = Path.Combine(contentRoot, "campaign", "enemies.json");
            cache = File.Exists(path) ? JsonConvert.DeserializeObject<List<Enemy>>(File.ReadAllText(path)) : new List<Enemy>();
            cachedRoot = contentRoot;
            return cache;
        }

        public static Enemy Find(string contentRoot, string name) => Load(contentRoot).FirstOrDefault(e => e.name == name);

        /// <summary>
        /// Gives every fight node an enemy, no repeats in a run: early battles easy (life ≤ 15), later battles
        /// tougher (≤ 30), elites from Forge's mini-bosses (or ≤ 45 life), the boss from Forge's bosses.
        /// </summary>
        public static void Assign(RunMap map, List<Enemy> roster, int seed)
        {
            if (roster == null || roster.Count == 0) return;
            var rng = new Random(seed ^ 0x5eed);
            var used = new HashSet<string>();
            Enemy Pick(Func<Enemy, bool> fits)
            {
                var options = roster.Where(e => fits(e) && !used.Contains(e.name)).ToList();
                if (options.Count == 0) options = roster.Where(fits).ToList();
                if (options.Count == 0) options = roster;
                var e = options[rng.Next(options.Count)];
                used.Add(e.name);
                return e;
            }
            foreach (var n in map.nodes.OrderBy(n => n.row))
            {
                if (n.kind == MapNode.Kinds.Battle)
                    n.enemy = n.row < 4 ? Pick(e => !e.boss && !e.miniboss && e.life <= 15).name
                                        : Pick(e => !e.boss && !e.miniboss && e.life > 12 && e.life <= 30).name;
                else if (n.kind == MapNode.Kinds.Elite)
                    n.enemy = Pick(e => !e.boss && (e.miniboss || (e.life > 25 && e.life <= 45))).name;
                else if (n.kind == MapNode.Kinds.Boss)
                    n.enemy = Pick(e => e.boss && e.life >= 30).name;
            }
        }
    }

    /// <summary>Turns a fight node into a game for Forge: every hero vs the node's enemy.</summary>
    public static class CampaignFight
    {
        /// <summary>Boss emblems (content/custom_cards) an elite gets one of, and a boss two.</summary>
        public static readonly string[] Emblems =
        {
            "Boss Emblem - Spirit Ward", "Boss Emblem - Blood Harvest", "Boss Emblem - Swarm Strength",
            "Boss Emblem - Vengeful Overlord", "Boss Emblem - War Drums",
        };

        /// <summary>
        /// The fight's game: heroes (team 1, life = their HP, their current deck, each seat claimed by its hero),
        /// the enemy (team 2), shared turns with individual life. Hero decks are written to <paramref name="deckFolder"/>.
        /// </summary>
        public static GameSetup Build(RunState run, string contentRoot, string deckFolder)
        {
            var node = run.Current;
            var enemy = Enemies.Find(contentRoot, node.enemy) ?? Enemies.Load(contentRoot).First();
            var rng = new Random(run.seed ^ node.id);
            var setup = new GameSetup { mode = "Campaign", turns = "coop" };
            Directory.CreateDirectory(deckFolder);
            foreach (var h in run.heroes)
            {
                string file = Path.Combine(deckFolder, h.id + ".txt");
                File.WriteAllText(file, "Deck\n" + string.Join("\n", h.deck.GroupBy(c => c).Select(g => g.Count() + " " + g.Key)));
                var gear = Items.Of(h, contentRoot).ToList(); // equipment: cards in play / in the command zone
                setup.seats.Add(new GameSetup.Seat
                {
                    deck = file, human = !h.ai, team = 1, life = CampaignRules.StartingLife(h), name = h.name, claim = h.id,
                    battlefield = gear.SelectMany(i => i.battlefield).ToList(),
                    emblems = gear.SelectMany(i => i.command).ToList(),
                });
            }
            int heroes = run.heroes.Count;
            // The enemy's life grows with the team (Forge's numbers are for one adventurer).
            int life = (int)Math.Round(enemy.life * (1 + 0.5 * (heroes - 1)));
            var seat = new GameSetup.Seat
            {
                deck = Path.Combine(contentRoot, "campaign", enemy.decks[rng.Next(enemy.decks.Count)]),
                team = 2, life = life, name = enemy.name,
            };
            int emblems = node.kind == MapNode.Kinds.Boss ? 2 : node.kind == MapNode.Kinds.Elite ? 1 : 0;
            seat.emblems = Emblems.OrderBy(_ => rng.Next()).Take(emblems).ToList();
            setup.seats.Add(seat);
            return setup;
        }
    }
}
