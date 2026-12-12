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
    }

    /// <summary>Turns a fight card into a game for Forge: every hero vs the card's enemy.</summary>
    public static class CampaignFight
    {
        /// <summary>Boss emblems (content/custom_cards) an elite gets one of, and a boss two.</summary>
        public static readonly string[] Emblems =
        {
            "Boss Emblem - Spirit Ward", "Boss Emblem - Blood Harvest", "Boss Emblem - Swarm Strength",
            "Boss Emblem - Vengeful Overlord", "Boss Emblem - War Drums",
        };

        static Dictionary<string, string> emblemText;

        /// <summary>A boss emblem's rules text (the Oracle line of its script in content/custom_cards), or "".</summary>
        public static string EmblemText(string contentRoot, string name)
        {
            if (emblemText == null)
            {
                emblemText = new Dictionary<string, string>();
                string folder = contentRoot == null ? null : Path.Combine(contentRoot, "custom_cards");
                if (folder != null && Directory.Exists(folder))
                    foreach (string file in Directory.GetFiles(folder, "*.txt"))
                    {
                        string n = null, oracle = null;
                        foreach (string line in File.ReadLines(file))
                        {
                            if (line.StartsWith("Name:")) n = line.Substring(5).Trim();
                            else if (line.StartsWith("Oracle:")) oracle = line.Substring(7).Trim().Replace("\\n", "\n");
                        }
                        if (n != null) emblemText[n] = oracle ?? "";
                    }
            }
            return name != null && emblemText.TryGetValue(name, out string t) ? t : "";
        }

        /// <summary>
        /// The fight's game: heroes (team 1, life = their HP, their current deck, each seat claimed by its hero),
        /// the enemy (team 2). Normal Magic turns: each hero takes their own turn in seat order, then the enemy; life
        /// is individual and only the attacked hero can block. Hero decks are written to <paramref name="deckFolder"/>.
        /// </summary>
        public static GameSetup Build(RunState run, string contentRoot, string deckFolder)
        {
            var node = run.Current;
            var enemy = Enemies.Find(contentRoot, node.enemy) ?? Enemies.Load(contentRoot).First();
            var rng = new Random(run.seed ^ node.id);
            var setup = new GameSetup { mode = "Campaign", turns = "normal" };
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
            // The card already says the enemy's life (scaled to the team) and its emblems: the fight keeps its word.
            int life = node.life > 0 ? node.life : Balance.EnemyLife(enemy.life, node.kind, node.floor, run.heroes.Count);
            life += Math.Max(0, run.curse); // the Cursed Hoard
            string deck = node.deck ?? enemy.decks[rng.Next(enemy.decks.Count)];
            var seat = new GameSetup.Seat
            {
                deck = Path.Combine(contentRoot, "campaign", deck),
                team = 2, life = life, name = node.enemy ?? enemy.name, // a rival (first fight) isn't in the roster
            };
            seat.emblems = node.emblems != null && node.emblems.Count > 0
                ? node.emblems.ToList()
                : Emblems.OrderBy(_ => rng.Next()).Take(Balance.Emblems(node.kind, run.heroes.Count)).ToList();
            setup.seats.Add(seat);
            return setup;
        }
    }
}
