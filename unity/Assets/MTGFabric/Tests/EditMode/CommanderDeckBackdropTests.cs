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

        static LobbyMessage Lobby(double at, string name, int own = 2, bool connected = true, bool ready = false)
        {
            var message = new LobbyMessage { ReceivedAt = at, mode = "Commander", you = own };
            message.seats.Add(new LobbySeat { seat = 1, connected = true, deckName = "Copper Finch" });
            message.seats.Add(new LobbySeat { seat = 2, connected = true, deckName = "Copper Finch" });
            message.seats.Add(new LobbySeat { seat = 3, ai = true });
            var me = message.seats.First(s => s.seat == own);
            me.deckName = name;
            me.connected = connected;
            me.ready = ready;
            return message;
        }

        const System.Reflection.BindingFlags InstancePrivate = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic;
        static void ApplyLobby(GameSession target, LobbyMessage lobby) =>
            typeof(GameSession).GetMethod("Apply", InstancePrivate).Invoke(target, new object[] { lobby });

        void Queue(LobbyMessage lobby, string file, string name, bool sent, double at, bool fromSetup = false) =>
            typeof(CommanderDeckBackdrop).GetMethod("BindLobby", InstancePrivate)
                .Invoke(slots, new object[] { session, lobby, file, name, sent, at, fromSetup });

        bool TakeHostSlot(string file) =>
            (bool)typeof(CommanderDeckBackdrop).GetMethod("TakeInitialHostSlot", InstancePrivate)
                .Invoke(slots, new object[] { session, file });

        [Test]
        public void EditorEquipAndInheritArePendingUntilSaveAndReopenDropsDrafts()
        {
            var edit = new CommanderDeckBackdrop.EditChoice();
            edit.Open(false, Mat.Astral);
            Assert.IsNull(edit.Selected);
            Assert.IsFalse(edit.Select(Mat.Stone), "unsaved, demo, or nonlocal copy");
            edit.Open(true, null);
            Assert.IsTrue(edit.Select(Mat.Astral));
            Assert.IsTrue(edit.Dirty);
            Assert.IsNull(slots.Read(Mine));
            Assert.IsTrue(slots.Saved(Mine, Mine, true, false, edit.Dirty, edit.Selected));
            edit.Open(true, Open().Read(Mine));
            Assert.AreEqual(Mat.Astral, edit.Saved);
            Assert.IsFalse(edit.Dirty);
            Assert.IsTrue(edit.Select(null));
            Assert.IsTrue(edit.Dirty);
            Assert.AreEqual(Mat.Astral, slots.Read(Mine)); // hasn't been saved yet
            edit.Open(true, slots.Read(Mine));
            Assert.IsFalse(edit.Dirty);
            Assert.AreEqual(Mat.Astral, edit.Selected);
            Assert.IsTrue(edit.Select(null));
            Assert.IsTrue(slots.Saved(Mine, Mine, true, false, edit.Dirty, edit.Selected));
            Assert.IsNull(Open().Read(Mine));
        }

        [Test]
        public void FailedRenameWriteLeavesSourceChoiceAndKeepsEditorDraftForRetry()
        {
            slots.Set(Mine, Mat.Astral);
            string source = prefs.Keys.Single();
            var failing = new CommanderDeckBackdrop(Folder,
                key => prefs.TryGetValue(key, out var id) ? id : null, (key, id) =>
                {
                    Assert.AreNotEqual(source, key, "the original is not deleted after the failed write");
                    throw new UnityEngine.PlayerPrefsException("test-only store failure");
                });
            var edit = new CommanderDeckBackdrop.EditChoice();
            edit.Open(true, slots.Read(Mine));
            edit.Select(Mat.Stone);
            Assert.IsFalse(failing.Saved(Mine, Other, false, true, edit.Dirty, edit.Selected));
            Assert.AreEqual(Mat.Astral, slots.Read(Mine));
            Assert.IsNull(slots.Read(Other));
            edit.RetainAfterFailure(Mat.Stone);
            Assert.IsTrue(edit.Failed);
            Assert.IsTrue(edit.Dirty);
            Assert.AreEqual(Mat.Stone, edit.Selected);
            Assert.IsTrue(slots.Saved(Mine, Other, false, true, edit.Dirty, edit.Selected));
            edit.Open(true, slots.Read(Other));
            Assert.IsFalse(edit.Failed || edit.Dirty);
            Assert.AreEqual(Mat.Stone, slots.Read(Other));
            Assert.IsNull(slots.Read(Mine));
        }

        [Test]
        public void GuestWaitsForNewerOwnSeatEchoBeforePaintAndRejectsStaleOrFailedSends()
        {
            slots.Set(Mine, Mat.Astral);
            var before = Lobby(1, "Old deck");
            ApplyLobby(session, before);
            string wire = JsonConvert.SerializeObject(before);
            Queue(before, Mine, "Copper Finch", true, at: 3);
            Assert.AreEqual("stone", Resolve(), "queued isn't received");
            Assert.AreEqual(wire, JsonConvert.SerializeObject(before), "source lobby message wasn't modified");
            ApplyLobby(session, Lobby(2, "Copper Finch"));
            Assert.AreEqual("stone", Resolve(), "a packet received before the send isn't confirmation");
            ApplyLobby(session, Lobby(3, "Copper Finch"));
            Assert.AreEqual("stone", Resolve(), "equal-time receive is uncertain");
            ApplyLobby(session, Lobby(4, "Copper Finch", ready: true));
            Assert.AreEqual("stone", Resolve(), "a changed deck is acknowledged not ready");
            var ownEcho = Lobby(5, "Copper Finch");
            ApplyLobby(session, ownEcho);
            Assert.AreEqual("astral", Resolve());
            ApplyLobby(session, Lobby(6, "Copper Finch", ready: true));
            Assert.AreEqual("astral", Resolve());
            Queue(ownEcho, Mine, "Copper Finch", true, at: 7); // mismatched latest lobby object
            Assert.AreEqual("stone", Resolve());
            var now = Lobby(8, "Other");
            ApplyLobby(session, now);
            Queue(now, Mine, "Copper Finch", false, 9);
            ApplyLobby(session, Lobby(10, "Copper Finch"));
            Assert.AreEqual("stone", Resolve());
        }

        [TestCase("same-name")]
        [TestCase("repeated-in-flight")]
        [TestCase("seat-changed")]
        [TestCase("disconnected")]
        [TestCase("too-few")]
        [TestCase("not-commander")]
        public void AmbiguousAuthorityAlwaysInherits(string condition)
        {
            slots.Set(Mine, Mat.Astral);
            var before = Lobby(1, condition == "same-name" ? "Copper Finch" : "Before");
            ApplyLobby(session, before);
            Queue(before, Mine, "Copper Finch", true, 2);
            if (condition == "repeated-in-flight")
            {
                Queue(before, Other, "Different", true, 2.1);
                Queue(before, Mine, "Copper Finch", true, 2.2);
            }
            var echoed = Lobby(3, "Copper Finch", condition == "seat-changed" ? 1 : 2,
                connected: condition != "disconnected");
            if (condition == "too-few") echoed.seats.RemoveAt(2);
            if (condition == "not-commander") echoed.mode = "Overlord";
            ApplyLobby(session, echoed);
            Assert.AreEqual("stone", Resolve());
        }

        [Test]
        public void ExactHostSetupSlotCanRetainChoiceWithoutUnrelatedNameEcho()
        {
            slots.Set(Mine, Mat.Astral);
            var setup = GameSetup.Commander(Mine, new[] { Other }, 1);
            slots.BindLocal(session, setup);
            Assert.AreEqual("stone", Resolve(), "no lobby identity yet");
            Assert.IsFalse(TakeHostSlot(Other));
            Assert.IsFalse(TakeHostSlot(Mine), "first different slot consumed the exemption");
            slots.BindLocal(session, setup);
            Assert.IsTrue(TakeHostSlot(Mine), "opaque setup slot matches exactly");
            Assert.IsFalse(TakeHostSlot(Mine), "never applies to a later ambiguous submission");
            var before = Lobby(1, "Copper Finch", own: 1);
            ApplyLobby(session, before);
            Queue(before, Mine, "Copper Finch", true, 2, fromSetup: true);
            Assert.AreEqual("astral", Resolve());
            var later = Lobby(3, "Copper Finch", own: 1);
            ApplyLobby(session, later);
            Assert.AreEqual("astral", Resolve());
            Queue(later, Mine, "Copper Finch", true, 4, fromSetup: false);
            ApplyLobby(session, Lobby(5, "Copper Finch", own: 1));
            Assert.AreEqual("stone", Resolve(), "a later same-name send doesn't inherit the trusted setup slot");
        }

        [Test]
        public void ReceivedUnknownChoiceKeepsProfileDynamicAndDoesNotReviveOldOverride()
        {
            slots.Set(Mine, Mat.Astral);
            var initial = Lobby(1, "");
            ApplyLobby(session, initial);
            Queue(initial, Mine, "Copper Finch", true, 2);
            var first = Lobby(3, "Copper Finch");
            ApplyLobby(session, first);
            Assert.AreEqual("astral", Resolve());
            Queue(first, Other, "Stonefish", true, 4);
            Assert.AreEqual("stone", Resolve());
            ApplyLobby(session, Lobby(5, "Stonefish"));
            Assert.AreEqual("stone", Resolve());
            Assert.AreEqual("astral", Resolve("astral"));
            ApplyLobby(session, Lobby(6, "Copper Finch"));
            Assert.AreEqual("stone", Resolve());
        }

        static void SyntheticDecks(Action<string, string, string> test)
        {
            string root = Path.Combine(Path.GetTempPath(), "MTGFabric Deck Playmat " + Guid.NewGuid().ToString("N"));
            string a = Path.Combine(root, "Original.txt"), b = Path.Combine(root, "Renamed.txt");
            Directory.CreateDirectory(root);
            try { test(root, a, b); }
            finally
            {
                if (File.Exists(a)) File.Delete(a);
                if (File.Exists(b)) File.Delete(b);
                Directory.Delete(root);
            }
        }

        static CommanderDeckBackdrop MemorySlots(string root, Dictionary<string, string> store) =>
            new CommanderDeckBackdrop(root, key => store.TryGetValue(key, out var value) ? value : null,
                (key, value) => { if (value == null) store.Remove(key); else store[key] = value; });

        [Test]
        public void CosmeticSaveAndResetKeepImportedBytesAndLegalityFingerprint()
        {
            SyntheticDecks((root, deck, _) =>
            {
                const string text = "// import comment\r\nCommander\r\n1 Sample Commander (TEST) 1 *F*\r\n\r\n" +
                    "Deck\r\n2  Forest (TST) 2\r\nthis source-only notation is not round tripped";
                File.WriteAllText(deck, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                byte[] before = File.ReadAllBytes(deck);
                using var sha = System.Security.Cryptography.SHA256.Create();
                byte[] digest = sha.ComputeHash(before);
                var local = MemorySlots(root, new Dictionary<string, string>());
                var snapshot = CommanderDeckBackdrop.FileRevision.Read(deck);
                Assert.AreEqual(text, snapshot.Text);
                Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Saved, local.SaveOnly(deck, snapshot, Mat.Astral));
                Assert.AreEqual(Mat.Astral, local.Read(deck));
                Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Saved, local.SaveOnly(deck, snapshot, null));
                Assert.IsNull(local.Read(deck));
                CollectionAssert.AreEqual(before, File.ReadAllBytes(deck));
                CollectionAssert.AreEqual(digest, sha.ComputeHash(File.ReadAllBytes(deck)));
            });
        }

        [Test]
        public void ExternallyChangedRawContentsAreNeverOverwrittenOrRebound()
        {
            SyntheticDecks((root, deck, _) =>
            {
                File.WriteAllText(deck, "// first import\nDeck\n1 Forest");
                var snapshot = CommanderDeckBackdrop.FileRevision.Read(deck);
                var local = MemorySlots(root, new Dictionary<string, string>());
                local.Set(deck, Mat.Stone);
                var draft = new CommanderDeckBackdrop.EditChoice();
                draft.Open(true, local.Read(deck));
                draft.Select(Mat.Astral);
                const string replacement = "// external edit with the same parsed cards\nDeck\n1 Forest";
                File.WriteAllText(deck, replacement);
                var bytes = File.ReadAllBytes(deck);
                Assert.IsFalse(snapshot.IsCurrent(deck));
                Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Changed, local.SaveOnly(deck, snapshot, draft.Selected));
                Assert.IsTrue(draft.Dirty);
                Assert.AreEqual(Mat.Astral, draft.Selected);
                Assert.AreEqual(Mat.Stone, local.Read(deck));
                CollectionAssert.AreEqual(bytes, File.ReadAllBytes(deck));
            });
        }

        [Test]
        public void MissingDeckAndUnavailableReadCannotWriteASelection()
        {
            SyntheticDecks((root, deck, wrongSlot) =>
            {
                File.WriteAllText(deck, "Deck\n1 Forest");
                var local = MemorySlots(root, new Dictionary<string, string>());
                var before = CommanderDeckBackdrop.FileRevision.Read(deck);
                using (new FileStream(deck, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Unavailable, local.SaveOnly(deck, before, Mat.Astral));
                File.Delete(deck);
                Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Unavailable, local.SaveOnly(deck, before, Mat.Astral));
                Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Unavailable, local.SaveOnly(wrongSlot, null, Mat.Astral));
                Assert.IsNull(local.Read(deck));
            });
        }

        [Test]
        public void ReopenRestoresActualFilenameInsteadOfARejectedRenameDraft()
        {
            SyntheticDecks((root, deck, destination) =>
            {
                File.WriteAllText(deck, "Deck\n1 Forest");
                var original = CommanderDeckBackdrop.FileRevision.Read(deck);
                string discardedName = "Mistaken rename";
                Assert.IsTrue(original.ReuseEditor(CommanderDeckBackdrop.FileRevision.Read(deck), deck, deck,
                    "Deck\n1 Forest", "Deck\n1 Forest", out string restoredName));
                Assert.AreEqual("Original", restoredName);
                Assert.AreNotEqual(discardedName, restoredName);
                Assert.IsFalse(original.ReuseEditor(original, deck, destination, "model", "model", out _));
                Assert.IsFalse(original.ReuseEditor(original, deck, deck, "model", "changed cards", out _));
                File.AppendAllText(deck, "\n// edited outside, same parsed deck");
                Assert.IsFalse(original.ReuseEditor(CommanderDeckBackdrop.FileRevision.Read(deck), deck, deck, "model", "model", out _));
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RetiredRenameKeyIsCleanedOnlyAfterRetryAndOnlyIfTheOldPathStaysEmpty(bool reused)
        {
            SyntheticDecks((root, oldFile, newFile) =>
            {
                File.WriteAllText(oldFile, "Deck\n1 Forest");
                var store = new Dictionary<string, string>();
                var local = MemorySlots(root, store);
                local.Set(oldFile, Mat.Stone);
                var pending = new CommanderDeckBackdrop.Retirements();
                File.Move(oldFile, newFile); // the existing file-save flow completed, its preference write did not
                var failing = new CommanderDeckBackdrop(root,
                    key => store.TryGetValue(key, out var id) ? id : null, (_, __) =>
                        throw new UnityEngine.PlayerPrefsException("synthetic failing store"));
                Assert.IsFalse(failing.Saved(oldFile, newFile, false, true, true, Mat.Astral, pending));
                Assert.AreEqual(Mat.Stone, local.Read(oldFile));
                Assert.IsNull(local.Read(newFile));
                if (reused) File.WriteAllText(oldFile, "// reused slot\nDeck\n1 Island");
                var stable = CommanderDeckBackdrop.FileRevision.Read(newFile);
                Assert.AreEqual(CommanderDeckBackdrop.PreferenceSave.Saved, local.SaveOnly(newFile, stable, Mat.Astral, pending));
                Assert.AreEqual(Mat.Astral, local.Read(newFile));
                Assert.AreEqual(reused ? Mat.Stone : (Mat?)null, local.Read(oldFile));
                Assert.IsTrue(stable.IsCurrent(newFile));
            });
        }

    }
}
