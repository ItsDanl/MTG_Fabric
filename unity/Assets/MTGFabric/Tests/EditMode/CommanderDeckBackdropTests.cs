using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json;
using NUnit.Framework;
using Mat = MTGFabric.Game.CommanderDeckBackdrop.Mat;

namespace MTGFabric.Tests
{
    public sealed class CommanderDeckBackdropTests
    {
        // These are synthetic names only: no deck, PlayerPrefs, network or Unity objects are opened.
        static readonly string Folder = Path.GetFullPath("DeckSlotsFixture");
        static readonly string Mine = Path.Combine(Folder, "Copper Finch.txt");
        static readonly string Other = Path.Combine(Folder, "Stonefish.txt");
        Dictionary<string, string> prefs;
        CommanderDeckBackdrop slots;
        GameSession session;

        CommanderDeckBackdrop Open() => new CommanderDeckBackdrop(Folder,
            key => prefs.TryGetValue(key, out var value) ? value : "",
            (key, value) => { if (value == null) prefs.Remove(key); else prefs[key] = value; });

        // The production GameSession constructor reads unrelated native yield and auto-pass preferences.
        // This fixture needs only its three inert fields: local choice, lobby identity, join payload.
        static GameSession EmptySession() => (GameSession)System.Runtime.Serialization.FormatterServices
            .GetUninitializedObject(typeof(GameSession));

        [SetUp]
        public void Setup()
        {
            prefs = new Dictionary<string, string>();
            slots = Open();
            session = EmptySession();
        }

        static GameSetup Solo(string file) => GameSetup.Commander(file, new[] { Other, Other });
        string Resolve(string profile = "stone") => CommanderDeckBackdrop.Resolve(session, profile);

        [Test]
        public void OnlyAChosenDeckOverridesAndResetRestoresLiveProfile()
        {
            slots.BindLocal(session, Solo(Mine));
            Assert.AreEqual("astral", Resolve("astral"));
            Assert.AreEqual("stone", Resolve());
            Assert.IsTrue(slots.Set(Mine, Mat.Astral));
            Assert.IsTrue(slots.Set(Other, Mat.Stone));
            slots = Open();
            slots.BindLocal(session, Solo(Mine));
            Assert.AreEqual("astral", Resolve());
            slots.BindLocal(session, Solo(Other));
            Assert.AreEqual("stone", Resolve("astral"));
            Assert.IsTrue(slots.Set(Other, null));
            slots = Open();
            slots.BindLocal(session, Solo(Other));
            Assert.AreEqual("astral", Resolve("astral"));
            Assert.AreEqual("stone", Resolve());
            Assert.AreEqual(Mat.Astral, slots.Read(Mine));
        }

        [TestCase("Astral")]
        [TestCase("astral ")]
        [TestCase("https://invalid.example")]
        [TestCase("../stone")]
        [TestCase("")]
        [TestCase(null)]
        public void UnknownDataNeverBecomesAnAssetOrForcesAnOverride(string corrupt)
        {
            slots.Set(Mine, Mat.Stone);
            prefs[prefs.Keys.Single()] = corrupt;
            Assert.IsNull(slots.Read(Mine));
            Assert.IsFalse(slots.Set(Mine, (Mat)42));
            slots.BindLocal(session, Solo(Mine));
            Assert.AreEqual("astral", Resolve("astral"));
            Assert.AreEqual("stone", Resolve(corrupt));
        }

        [Test]
        public void OnlyDirectLocalSlotsCanOwnMetadata()
        {
            foreach (string invalid in new[] { null, "", "Copper Finch.txt", Path.Combine(Folder, "data.json"),
                Path.Combine(Folder, ".txt"), Path.Combine(Folder, "a", "test.txt"),
                Path.Combine(Folder, "..", "other.txt"), Folder + "-copy" + Path.DirectorySeparatorChar + "test.txt",
                Path.Combine(Folder, "bad.txt") + '\0', @"\\example\decks\back.txt" })
            {
                Assert.IsNull(slots.Read(invalid));
                Assert.IsFalse(slots.Set(invalid, Mat.Astral));
            }
            Assert.AreEqual(0, prefs.Count);
        }

        [Test]
        public void SlotIdentityIgnoresTheDeckListAndFollowsPlatformPathCase()
        {
            slots.Set(Mine, Mat.Astral);
            string key = prefs.Keys.Single();
            Assert.That(key, Does.Match(@"^commanderBackdrop\.deck\.v1\.[A-F0-9]{64}$"));
            Assert.AreEqual("astral", prefs[key]);
            Assert.AreEqual(Mat.Astral, Open().Read(Path.Combine(Folder, ".", "Copper Finch.txt")));
            var differentCase = Path.Combine(Folder, "COPPER FINCH.txt");
            if (Path.DirectorySeparatorChar == '\\') Assert.AreEqual(Mat.Astral, slots.Read(differentCase));
            else Assert.IsNull(slots.Read(differentCase));
        }

        [Test]
        public void OrdinaryEditsKeepChoiceAndVerifiedRenameMovesItOnce()
        {
            slots.Set(Mine, Mat.Astral);
            slots.Saved(Mine, Mine, existed: true, renamed: false);
            Assert.AreEqual(Mat.Astral, slots.Read(Mine));
            slots.Saved(Mine, Other, existed: false, renamed: true);
            slots = Open();
            Assert.AreEqual(Mat.Astral, slots.Read(Other));
            Assert.IsNull(slots.Read(Mine));
            Assert.AreEqual(1, prefs.Count);
        }

        [Test]
        public void CopiesImportsDeletesAndRenameCollisionsStartFresh()
        {
            slots.Set(Mine, Mat.Astral);
            slots.Set(Other, Mat.Stone);
            slots.Saved(Mine, Other, existed: false, renamed: false); // copy over orphaned metadata
            Assert.AreEqual(Mat.Astral, slots.Read(Mine));
            Assert.IsNull(slots.Read(Other));
            slots.Set(Other, Mat.Stone);
            slots.Saved(Mine, Other, existed: true, renamed: true); // merge conflict: neither wins
            Assert.AreEqual(0, prefs.Count);
            slots.Set(Mine, Mat.Stone);
            slots.Saved(null, Mine, existed: true, renamed: false);
            Assert.IsNull(slots.Read(Mine));
            slots.Set(Other, Mat.Astral);
            slots.Set(Other, null);
            Assert.IsNull(Open().Read(Other));
        }

        [Test]
        public void BindingDoesNotAmendSetupOrRememberDeckPathsInTheSession()
        {
            var setup = Solo(Mine);
            string before = JsonConvert.SerializeObject(setup);
            slots.Set(Mine, Mat.Astral);
            slots.BindLocal(session, setup);
            Assert.AreEqual(before, JsonConvert.SerializeObject(setup));
            Assert.AreEqual("astral", Resolve());
            Assert.AreEqual("stone", CommanderDeckBackdrop.Resolve(EmptySession(), "stone"));
            Assert.AreEqual("astral", CommanderDeckBackdrop.Resolve(null, "astral"));
            Assert.IsNull(session.JoinMessage);
        }

        [Test]
        public void NoFallbackToAiLastDeckCampaignDeveloperOrOnlineHostSetup()
        {
            slots.Set(Other, Mat.Astral);
            var absent = Solo(Mine);
            var ai = Solo(Other);
            ai.seats[0].human = false;
            var dev = Solo(Other);
            dev.dev = true;
            var campaign = Solo(Other);
            campaign.HostPort = 1;
            var legacy = Solo(Other);
            legacy.mode = "Standard";
            foreach (var setup in new[] { absent, ai, dev, campaign, legacy, null,
                GameSetup.Commander(Other, new[] { Mine }), GameSetup.Commander(Other, new[] { Mine }, 1) })
            {
                slots.BindLocal(session, Solo(Other));
                Assert.AreEqual("astral", Resolve());
                slots.BindLocal(session, setup);
                Assert.AreEqual("stone", Resolve());
            }
        }

        [Test]
        public void LobbyUsesOnlyItsOwnSuccessfulCurrentSubmissionAndClearsStaleChoices()
        {
            slots.Set(Mine, Mat.Astral);
            var lobby = new LobbyMessage { mode = "Commander", you = 2 };
            lobby.seats.Add(new LobbySeat { seat = 1, connected = true, deckName = "Copper Finch" });
            lobby.seats.Add(new LobbySeat { seat = 2, connected = true });
            lobby.seats.Add(new LobbySeat { seat = 3, ai = true });
            var current = typeof(GameSession).GetProperty("Lobby");
            current.SetValue(session, lobby);
            string before = JsonConvert.SerializeObject(lobby);
            slots.BindLobby(session, lobby, Other, true);
            Assert.AreEqual("stone", Resolve(), "opponent deck name is not a local ID");
            slots.BindLobby(session, lobby, Mine, true);
            Assert.AreEqual("astral", Resolve());
            Assert.AreEqual(before, JsonConvert.SerializeObject(lobby));
            slots.BindLobby(session, lobby, Other, false);
            Assert.AreEqual("stone", Resolve());
            slots.BindLobby(session, lobby, Mine, true);
            current.SetValue(session, new LobbyMessage());
            slots.BindLobby(session, lobby, Mine, true);
            Assert.AreEqual("stone", Resolve(), "stale lobby");
            current.SetValue(session, lobby);
            foreach (Action invalidate in new Action[] { () => lobby.seats[1].ai = true,
                () => lobby.seats[1].connected = false, () => lobby.mode = "Overlord",
                () => lobby.you = -1, () => lobby.seats.RemoveAt(2) })
            {
                slots.BindLobby(session, lobby, Mine, true);
                Assert.AreEqual("astral", Resolve());
                invalidate();
                slots.BindLobby(session, lobby, Mine, true);
                Assert.AreEqual("stone", Resolve());
                lobby.seats[1].ai = false;
                lobby.seats[1].connected = true;
                lobby.mode = "Commander";
                lobby.you = 2;
            }
        }
    }
}
