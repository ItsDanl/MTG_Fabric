using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using Newtonsoft.Json;
using NUnit.Framework;
using Revision = MTGFabric.Game.CommanderDeckBackdrop.FileRevision;
using Result = MTGFabric.Game.CommanderDeckSleeve.Result;

namespace MTGFabric.Tests
{
    public sealed class CommanderDeckSleeveTests
    {
        const string Tide = CommanderSleeveChoice.Tideweave, Compass = CommanderSleeveChoice.Compass;
        const string Deck = "// import comment\r\nCommander\r\n1 Synthetic Commander\r\nDeck\r\n2  Forest [keep decoration]";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        // All files are disposable synthetic fixtures. No profile, Unity frame, socket or Forge client.
        sealed class Fixture : IDisposable
        {
            public readonly string Folder = Path.Combine(Path.GetTempPath(), "MTGFabric-D41-" + Guid.NewGuid().ToString("N"));
            public CommanderDeckSleeve Store => new CommanderDeckSleeve(Folder);
            public string At(string name) => Path.Combine(Folder, name + ".txt");
            public Fixture() { Directory.CreateDirectory(Folder); }
            public string FileAt(string name = "Original")
            {
                string file = At(name);
                File.WriteAllText(file, Deck, new UTF8Encoding(true));
                return file;
            }
            public Result Pin(string file, string sleeve) => Store.SaveOnly(file, Revision.Read(file), sleeve);
            public string Save(string name, string text, bool fresh, bool copyOnly, out bool existed)
            {
                var method = typeof(DeckLibrary).GetMethod(fresh ? "SaveFreshIn" : "SaveIn",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.NotNull(method);
                object[] args = { Folder, name, text, copyOnly, null, false };
                string path = (string)method.Invoke(null, args);
                existed = (bool)args[5];
                return path;
            }
            public void Dispose() { Directory.Delete(Folder, true); }
        }

        [Test, Platform("Win")]
        public void ReopenSwitchAndInheritPreserveExactDeckBytesAndSibling()
        {
            using var f = new Fixture();
            string deck = f.FileAt(), other = f.FileAt("Sibling");
            byte[] original = File.ReadAllBytes(deck);
            Assert.IsNull(f.Store.Read(deck));
            Assert.AreEqual(Result.Saved, f.Pin(other, Compass));
            Assert.AreEqual(Result.Saved, f.Pin(deck, Tide));
            Assert.AreEqual(Tide, f.Store.Read(deck));
            Assert.AreEqual(Result.Saved, f.Pin(deck, Compass));
            Assert.AreEqual(Compass, f.Store.Read(deck));
            Assert.AreEqual(Result.Saved, f.Pin(deck, null));
            Assert.IsNull(f.Store.Read(deck));
            Assert.AreEqual(Compass, f.Store.Read(other));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(deck));
        }

        [Test, Platform("Win")]
        public void StaleRevisionAndInvalidPinCannotChangeEquippedChoiceOrExternalDeckText()
        {
            using var f = new Fixture(); string deck = f.FileAt();
            Assert.AreEqual(Result.Saved, f.Pin(deck, Tide));
            var revision = Revision.Read(deck);
            File.AppendAllText(deck, "\r\n// external edit");
            byte[] external = File.ReadAllBytes(deck);
            Assert.AreEqual(Result.Changed, f.Store.SaveOnly(deck, revision, Compass));
            Assert.AreEqual(Result.Unavailable, f.Pin(deck, "Tideweave"));
            Assert.AreEqual(Result.Unavailable, f.Store.SaveOnly(deck, null, null));
            CollectionAssert.AreEqual(external, File.ReadAllBytes(deck));
            Assert.AreEqual(Tide, f.Store.Read(deck));
        }

        [Test, Platform("Win")]
        public void CopyAndReusedNameWithIdenticalBytesDoNotInheritPinOrAcceptStaleRevision()
        {
            using var f = new Fixture();
            string deck = f.FileAt(), copy = f.At("Copy"), moved = f.At("Retired");
            Assert.AreEqual(Result.Saved, f.Pin(deck, Tide));
            var oldRevision = Revision.Read(deck);
            File.Copy(deck, copy);
            Assert.IsNull(f.Store.Read(copy));
            File.Move(deck, moved);
            File.Copy(copy, deck); // Same name and bytes as before, distinct physical file.
            Assert.IsNull(f.Store.Read(deck));
            Assert.AreEqual(Result.Changed, f.Store.SaveOnly(deck, oldRevision, Compass));
            Assert.AreEqual(Tide, f.Store.Read(moved), "The original file still owns its pin");
            File.Delete(moved);
            Assert.IsNull(f.Store.Read(moved));
        }

        [Test, Platform("Win")]
        public void OnlyDirectSavedSlotsAreEligible()
        {
            using var f = new Fixture(); string file = f.FileAt();
            Directory.CreateDirectory(Path.Combine(f.Folder,"nested"));
            string nested = Path.Combine(f.Folder,"nested","Other.txt"), data = Path.Combine(f.Folder,"x.json");
            foreach(var invalid in new[]{nested,data}) {
                File.Copy(file,invalid);
                Assert.AreEqual(Result.Unavailable, f.Pin(invalid,Tide));
                Assert.IsNull(f.Store.Read(invalid));
            }
            Assert.IsNull(f.Store.Read(f.At("missing")));
        }

        [TestCase(false), TestCase(true), Platform("Win")]
        public void LockedMarkerProtectsPreviousPinThenExplicitRetrySucceeds(bool reset)
        {
            using var f = new Fixture(); string deck = f.FileAt();
            Assert.AreEqual(Result.Saved, f.Pin(deck, Tide));
            string marker = Directory.GetFiles(f.Folder, "*.sleeve", SearchOption.AllDirectories).Single();
            Assert.AreEqual(Tide, File.ReadAllText(marker));
            string chosen = reset ? null : Compass;
            using(var reader = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.AreEqual(Result.WriteFailed, f.Pin(deck, chosen));
                Assert.AreEqual(Tide, f.Store.Read(deck));
            }
            Assert.AreEqual(Result.Saved, f.Pin(deck, chosen));
            Assert.AreEqual(chosen, f.Store.Read(deck));
            Assert.IsEmpty(Directory.GetFiles(f.Folder,"*.tmp",SearchOption.AllDirectories));
        }

        [Test, Platform("Win")]
        public void EditorFileSaveDistinguishesOrdinaryEditsCopiesRenameAndOccupiedFreshImports()
        {
            using var f = new Fixture(); string origin = f.FileAt(), occupied = f.FileAt("Taken");
            Assert.AreEqual(Result.Saved, f.Pin(origin,Tide));
            Assert.AreEqual(Result.Saved, f.Pin(occupied,Compass));
            Assert.AreEqual(origin, f.Save("Original",Deck+"\n// ordinary edit",false,false,out var existed));
            Assert.IsTrue(existed);
            Assert.AreEqual(Tide, f.Store.Read(origin));
            Assert.IsNull(f.Save("Taken",Deck,true,true,out existed)); // failed copy can't clobber pin
            Assert.IsTrue(existed); Assert.AreEqual(Compass, f.Store.Read(occupied));
            string rename = f.Save("Unoccupied",Deck,true,false,out existed);
            Assert.AreEqual(Result.Saved, f.Store.CarryTo(f.Store.Read(origin),rename,Revision.Read(rename),true,existed));
            Assert.AreEqual(Tide, f.Store.Read(rename));
            string merged = f.Save("Taken",Deck,true,false,out existed);
            Assert.IsTrue(existed);
            Assert.AreEqual(Result.Saved, f.Store.CarryTo(f.Store.Read(origin),merged,Revision.Read(merged),true,existed));
            Assert.IsNull(f.Store.Read(merged), "An overwritten slot is a new deck, not either old owner");
            string imported = f.Save("Original",Deck,true,false,out existed);
            Assert.IsTrue(existed); Assert.IsNull(f.Store.Read(imported));
            Assert.AreEqual(Tide, f.Store.Read(rename));
        }

        [TestCase(false), TestCase(true), Platform("Win")]
        public void SubmittedRevisionDoesNotReadThePinFromChangedOrByteIdenticalReplacement(bool replace)
        {
            using var f = new Fixture(); string source = f.FileAt();
            Assert.AreEqual(Result.Saved, f.Pin(source, Tide));
            var sent = Revision.Read(source);
            Assert.AreEqual("Original", sent.Name);
            Assert.AreEqual(Deck, sent.Text, "The payload and its parsed model must come from this one snapshot.");
            Assert.AreEqual(Tide, f.Store.Read(source, sent));
            if (replace)
            {
                string moved = f.At("Moved");
                File.Move(source, moved);
                File.Copy(moved, source); // Same path, name and bytes; different file.
                Assert.IsTrue(sent.SameBytes(Revision.Read(source)));
            }
            else File.AppendAllText(source, "\n// modified after send snapshot");
            Assert.AreEqual(Result.Saved, f.Pin(source, Compass));
            Assert.AreEqual(Compass, f.Store.Read(source));
            Assert.IsNull(f.Store.Read(source, sent), "The submitted payload's proof cannot use the current marker");
        }

        [Test, Platform("Win")]
        public void PinnedLaunchKeepsExactDeckPayloadLockedUntilItReleasesTheHandle()
        {
            using var f = new Fixture(); string path = f.FileAt(), moved = f.At("Moved");
            var open = typeof(CommanderDeckSleeve).GetMethod("PinForLaunch", Hidden);
            Assert.NotNull(open);
            Assert.IsNull(open.Invoke(f.Store,new object[]{path}), "No file lease for an inherited sleeve.");
            Assert.AreEqual(Result.Saved, f.Pin(path,Tide));
            Revision launch;
            using (var lease = (IDisposable)open.Invoke(f.Store,new object[]{path}))
            {
                Assert.NotNull(lease);
                launch = (Revision)lease.GetType().GetProperty("Revision",Hidden).GetValue(lease);
                Assert.AreEqual(Deck,launch.Text);
                Assert.AreEqual(Tide,f.Store.Read(path,launch));
                Assert.That(() => File.Move(path,moved), Throws.InstanceOf<IOException>());
                Assert.That(() => File.AppendAllText(path,"\n// edit"), Throws.InstanceOf<IOException>());
                Assert.AreEqual(Deck,Revision.Read(path).Text);
            }
            File.Move(path,moved);
            File.Copy(moved,path);
            Assert.IsTrue(launch.SameBytes(Revision.Read(path)));
            Assert.IsNull(f.Store.Read(path,launch));
            Assert.AreEqual(Tide,f.Store.Read(moved));
        }

        [Test, Platform("Win")]
        public void MatOnlyLaunchCanProveExactFileWithoutCreatingSleeve()
        {
            using var f = new Fixture(); string path = f.FileAt(), moved = f.At("Archived");
            var open = typeof(CommanderDeckSleeve).GetMethod("PinAppearanceForLaunch", Hidden);
            Assert.NotNull(open);
            Revision revision;
            using (var lease = (IDisposable)open.Invoke(f.Store,new object[]{path}))
            {
                Assert.NotNull(lease);
                revision = (Revision)lease.GetType().GetProperty("Revision",Hidden).GetValue(lease);
                Assert.AreEqual(Deck, revision.Text);
                Assert.IsTrue(revision.IsCurrent(path));
                Assert.IsNull(f.Store.Read(path, revision));
                Assert.That(() => File.Move(path,moved), Throws.InstanceOf<IOException>());
            }
            File.Move(path,moved);
            File.Copy(moved,path);
            Assert.IsFalse(revision.IsCurrent(path), "Same name and bytes do not prove the selected deck.");
        }

        [Test]
        public void HostPathOnlyProofCannotGrantSleeveButStillRetainsExactExistingMatBehavior()
        {
            var tracker = new CommanderDeckBackdrop.LobbyChoice();
            var mat = CommanderDeckBackdrop.Mat.Astral;
            var before = Lobby(1,1,"Original");
            Assert.AreEqual(mat,tracker.Queue(before,"Original",mat,true,2,
                sameHostSlot:true,sleeve:Tide,sameHostRevision:false));
            Assert.IsNull(tracker.AcceptedSleeve);
            Assert.AreEqual(mat,tracker.Receive(Lobby(3,1,"Original")));
            Assert.IsNull(tracker.AcceptedSleeve,"A later name echo cannot restore the rejected proof.");
        }

        static string SaveEditor(Fixture f, string name, string text, bool fresh, Revision expected,
            out Revision published)
        {
            var save=typeof(DeckLibrary).GetMethod("SaveEditorIn", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(save);
            object[] args={f.Folder,name,text,fresh,expected,null,false,null};
            string path=(string)save.Invoke(null,args);
            published=(Revision)args[7];
            return path;
        }

        [TestCase(false), TestCase(true), Platform("Win")]
        public void StaleRenameDestinationCannotReceiveOriginalPinAndSourceKeepsItsPin(bool replace)
        {
            using var f = new Fixture(); string source = f.FileAt(), target = f.At("Renamed");
            Assert.AreEqual(Result.Saved,f.Pin(source,Tide));
            byte[] original = File.ReadAllBytes(source);
            Assert.AreEqual(target, SaveEditor(f,"Renamed",Deck,true,Revision.Read(source),out var published));
            Assert.NotNull(published);
            Assert.IsTrue(published.IsCurrent(target));
            if (replace)
            {
                string old = f.At("Staged");
                File.Move(target,old);
                File.Copy(old,target);
                Assert.IsTrue(published.SameBytes(Revision.Read(target)));
            }
            else File.AppendAllText(target,"\n// external update");
            byte[] replacement = File.ReadAllBytes(target);
            Assert.IsFalse(published.IsCurrent(target));
            Assert.AreEqual(Result.Changed,f.Store.CarryTo(Tide,target,published,true,false));
            Assert.IsNull(f.Store.Read(target));
            Assert.AreEqual(Tide,f.Store.Read(source));
            CollectionAssert.AreEqual(original,File.ReadAllBytes(source));
            CollectionAssert.AreEqual(replacement,File.ReadAllBytes(target));
        }

        [Test, Platform("Win")]
        public void EditorOrdinarySaveRejectsByteIdenticalReplacementInsteadOfOverwritingIt()
        {
            using var f = new Fixture(); string source=f.FileAt(), prior=f.At("Prior");
            Assert.AreEqual(Result.Saved,f.Pin(source,Tide));
            var expected=Revision.Read(source);
            File.Move(source,prior);
            File.Copy(prior,source);
            byte[] replacement=File.ReadAllBytes(source);
            Assert.IsTrue(expected.SameBytes(Revision.Read(source)));
            Assert.IsNull(SaveEditor(f,"Original","Deck\n99 Mountain",false,expected,out var published));
            Assert.IsNull(published);
            Assert.IsNull(f.Store.Read(source));
            Assert.AreEqual(Tide,f.Store.Read(prior));
            CollectionAssert.AreEqual(replacement,File.ReadAllBytes(source));
        }


        [TestCase("unchanged"), TestCase("edited"), TestCase("identical-replacement"), Platform("Win")]
        public void RetirementDeletesOnlyTheExactUnchangedFileAndItsMarker(string kind)
        {
            using var f = new Fixture(); string path=f.FileAt(), old=f.At("Prior");
            Assert.AreEqual(Result.Saved,f.Pin(path,Tide));
            var retired=Revision.Read(path);
            byte[] before;
            if (kind == "edited") File.AppendAllText(path,"\n// external update");
            if (kind == "identical-replacement")
            {
                File.Move(path,old);
                File.Copy(old,path);
                Assert.IsTrue(retired.SameBytes(Revision.Read(path)));
                Assert.AreEqual(Result.Saved,f.Pin(path,Compass));
            }
            before=File.ReadAllBytes(path);
            var method=typeof(CommanderDeckSleeve).GetMethod("TryRetireDeck",Hidden);
            Assert.NotNull(method);
            bool deleted=(bool)method.Invoke(f.Store,new object[]{path,retired});
            Assert.AreEqual(kind=="unchanged",deleted);
            Assert.AreEqual(!deleted,File.Exists(path));
            if (deleted)
            {
                Assert.IsNull(f.Store.Read(path));
                Assert.IsEmpty(Directory.GetFiles(f.Folder,"*.sleeve",SearchOption.AllDirectories));
            }
            else CollectionAssert.AreEqual(before,File.ReadAllBytes(path));
            if (kind == "edited") Assert.AreEqual(Tide,f.Store.Read(path));
            if (kind == "identical-replacement")
            {
                Assert.AreEqual(Compass,f.Store.Read(path));
                Assert.AreEqual(Tide,f.Store.Read(old));
            }
        }


        [Test, Platform("Win")]
        public void LatePublishFailureKeepsLastConfirmedAppearanceUntilExplicitRetry()
        {
            using var f = new Fixture(); string deck=f.FileAt(), sibling=f.FileAt("Sibling");
            Assert.AreEqual(Result.Saved,f.Pin(deck,Tide));
            Assert.AreEqual(Result.Saved,f.Pin(sibling,Compass));
            var expected=Revision.Read(deck);
            string marker = Directory.GetFiles(f.Folder,"*.sleeve",SearchOption.AllDirectories)
                .Single(path => File.ReadAllText(path)==Tide);
            var constructor=typeof(CommanderDeckSleeve).GetConstructor(Hidden,null,
                new[]{typeof(string),typeof(Action<string,string>)},null);
            Assert.NotNull(constructor);
            int publishes=0;
            Action<string,string> lateFailure=(staged, destination)=>
            {
                publishes++;
                File.Replace(staged,destination,null);
                throw new IOException("Synthetic failure after successful rename");
            };
            var faulty=(CommanderDeckSleeve)constructor.Invoke(new object[]{f.Folder,lateFailure});
            Assert.AreEqual(Result.WriteUnconfirmed,faulty.SaveOnly(deck,expected,Compass));
            Assert.AreEqual(Compass,File.ReadAllText(marker),"The filesystem's outcome can differ from the previous confirmed appearance.");
            Assert.AreEqual(1,publishes,"Never retry a failed publish without an explicit action.");
            Assert.AreEqual(Tide,f.Store.Read(deck),"Another store instance must respect the same uncertainty.");
            Assert.AreEqual(Tide,f.Store.Read(deck,expected));
            Assert.AreEqual(Compass,f.Store.Read(sibling));
            Assert.AreEqual(Result.Saved,f.Store.SaveOnly(deck,expected,Compass));
            Assert.AreEqual(Compass,f.Store.Read(deck,expected));
            Assert.IsEmpty(Directory.GetFiles(f.Folder,"*.tmp",SearchOption.AllDirectories));
        }


        static IDisposable HoldDestination(Fixture f, string path, Revision expected)
        {
            var method=typeof(CommanderDeckSleeve).GetMethod("HoldDestination",Hidden);
            Assert.NotNull(method);
            return (IDisposable)method.Invoke(f.Store,new object[]{path,expected});
        }

        [TestCase(false), TestCase(true), Platform("Win")]
        public void RenameDestinationCannotBeSwappedOrDeletedWhileCosmeticsAndSourceRetirementRun(bool pinned)
        {
            using var f = new Fixture(); string source=f.FileAt(), target=f.At("Renamed"), swap=f.At("Swap");
            string sleeve=pinned ? Tide : null;
            if (pinned) Assert.AreEqual(Result.Saved,f.Pin(source,sleeve));
            var original=Revision.Read(source);
            Assert.AreEqual(target, SaveEditor(f,"Renamed",Deck,true,original,out var published));
            File.Copy(target,swap); // Same deck name at the destination and identical bytes after replacement.
            using (var hold=HoldDestination(f,target,published))
            {
                Assert.NotNull(hold,"Even an inherited sleeve must guard the proven output deck.");
                Assert.That(() => File.AppendAllText(target,"\n// edit"),Throws.InstanceOf<IOException>());
                Assert.AreEqual(Result.Saved,f.Store.CarryTo(sleeve,target,published,true,false));
                Assert.AreEqual(sleeve,f.Store.Read(target));
                Assert.That(() => File.Delete(target),Throws.InstanceOf<IOException>());
                Assert.That(() => File.Replace(swap,target,null),Throws.InstanceOf<IOException>());
                Assert.IsTrue(published.IsCurrent(target));
                var retire=hold.GetType().GetMethod("TryRetireSource",Hidden);
                Assert.NotNull(retire);
                Assert.IsTrue((bool)retire.Invoke(hold,new object[]{source,original}));
                Assert.IsFalse(File.Exists(source));
                Assert.AreEqual(sleeve,f.Store.Read(target,published));
            }
            File.Replace(swap,target,null); // Same operations succeed once the guard is released.
            Assert.IsTrue(published.SameBytes(Revision.Read(target)));
            Assert.IsNull(HoldDestination(f,target,published));
            Assert.IsNull(f.Store.Read(target),"A byte-identical replacement inherits, never borrows the pin.");
        }

        [TestCase("missing"), TestCase("edited"), TestCase("identical-replacement"), Platform("Win")]
        public void StaleDestinationCannotEnterTheSourceRetirementInterval(string kind)
        {
            using var f = new Fixture(); string source=f.FileAt(), target=f.At("Renamed");
            Assert.AreEqual(Result.Saved,f.Pin(source,Tide));
            var original=Revision.Read(source);
            byte[] before=File.ReadAllBytes(source);
            Assert.AreEqual(target,SaveEditor(f,"Renamed",Deck,true,original,out var published));
            if (kind=="missing") File.Delete(target);
            else if (kind=="edited") File.AppendAllText(target,"\n// external edit");
            else
            {
                string swap=f.At("Swap");
                File.Copy(target,swap);
                File.Replace(swap,target,null);
                Assert.IsTrue(published.SameBytes(Revision.Read(target)));
            }
            Assert.IsNull(HoldDestination(f,target,published),"Without this lease DeckEditor must return before retirement.");
            Assert.IsTrue(original.IsCurrent(source));
            Assert.AreEqual(Tide,f.Store.Read(source));
            CollectionAssert.AreEqual(before,File.ReadAllBytes(source));
            Assert.IsNull(f.Store.Read(target));
        }


        [Test, Platform("Win")]
        public void AClosedDestinationLeaseCannotBeReusedToRetireAnUnchangedSource()
        {
            using var f = new Fixture(); string source=f.FileAt(), target=f.At("Renamed");
            Assert.AreEqual(Result.Saved,f.Pin(source,Tide));
            var original=Revision.Read(source);
            Assert.AreEqual(target,SaveEditor(f,"Renamed",Deck,true,original,out var published));
            var hold=HoldDestination(f,target,published);
            Assert.NotNull(hold);
            hold.Dispose();
            File.Delete(target);
            var retire=hold.GetType().GetMethod("TryRetireSource",Hidden);
            Assert.NotNull(retire);
            Assert.IsFalse((bool)retire.Invoke(hold,new object[]{source,original}));
            Assert.IsTrue(original.IsCurrent(source));
            Assert.AreEqual(Tide,f.Store.Read(source));
        }


        [TestCase(1,true,true), TestCase(2,true,false), TestCase(1,false,false)]
        public void HostExemptionIsOneSharedProofForPlaymatAndSleeve(int seat, bool sent, bool approved)
        {
            var tracker = new CommanderDeckBackdrop.LobbyChoice();
            var mat = CommanderDeckBackdrop.Mat.Astral;
            var before = Lobby(1,seat,"Original");
            Assert.AreEqual(approved ? mat : (CommanderDeckBackdrop.Mat?)null,
                tracker.Queue(before,"Original",mat,sent,2,sameHostSlot:true,sleeve:Tide));
            Assert.AreEqual(approved ? Tide : null,tracker.AcceptedSleeve);
            tracker.Clear();
            Assert.IsNull(tracker.AcceptedSleeve);
        }

        static LobbyMessage Lobby(double t, int own, string ownName)
        {
            var m = new LobbyMessage { ReceivedAt=t, mode="Commander", you=own };
            for(int i=1;i<=4;i++) m.seats.Add(new LobbySeat {seat=i,connected=true,deckName=i==own?ownName:"Original"});
            return m;
        }

        [Test]
        public void GuestCannotBorrowRemoteEchoOrStalePacketAndLosingLobbyProofClearsBothCosmetics()
        {
            var tracker = new CommanderDeckBackdrop.LobbyChoice();
            var before = Lobby(1,2,"Earlier"); var mat=CommanderDeckBackdrop.Mat.Astral;
            string originalJson = JsonConvert.SerializeObject(before);
            Assert.IsNull(tracker.Queue(before,"Original",mat,true,2,sleeve:Tide));
            Assert.AreEqual(originalJson,JsonConvert.SerializeObject(before));
            Assert.IsNull(tracker.Receive(Lobby(2,2,"Original")));
            Assert.IsNull(tracker.AcceptedSleeve);
            Assert.IsNull(tracker.Receive(Lobby(3,2,"Earlier")), "A remote seat uses the same name");
            Assert.IsNull(tracker.AcceptedSleeve);
            Assert.AreEqual(mat,tracker.Receive(Lobby(4,2,"Original")));
            Assert.AreEqual(Tide,tracker.AcceptedSleeve);
            Assert.IsNull(tracker.Receive(Lobby(5,3,"Original")));
            Assert.IsNull(tracker.AcceptedSleeve);
        }

        // Avoid GameSession's unrelated native preference initializers. A synthetic connection is never
        // opened: the only write is setting its status field, and Reconnect disposes an empty object.
        static GameSession Session()
        {
            var s=(GameSession)FormatterServices.GetUninitializedObject(typeof(GameSession));
            void Field(string name, object value) => typeof(GameSession).GetField(name,Hidden).SetValue(s,value);
            Field("connection",Link()); Field("<MyPlayerIds>k__BackingField",new HashSet<int>());
            Field("<History>k__BackingField",new List<HistoryEntry>());
            return s;
        }
        static ForgeConnection Link()
        {
            var c=new ForgeConnection();
            typeof(ForgeConnection).GetField("status",Hidden).SetValue(c,ConnectionStatus.Connected);
            return c;
        }
        static void Apply(GameSession s, ServerMessage msg) => typeof(GameSession).GetMethod("Apply",Hidden)
            .Invoke(s,new object[]{msg});
        static void Hello(GameSession s,string game="fixture",int seat=1) =>
            Apply(s,new HelloMessage{gameType="Commander",gameId=game,seat=seat,protocolVersion=ProtocolParser.SupportedProtocolVersion});
        static void View(GameSession s, params int[] ids)
        {
            var v=new OpenViewMessage(); foreach(int id in ids) v.myPlayerIds.Add(id);
            typeof(GameSession).GetMethod("ObserveLocalView",Hidden).Invoke(s,new object[]{v});
        }
        static StateMessage Board(GameSession s)
        {
            var b=new StateMessage();
            for(int id=10;id<14;id++) b.players.Add(new PlayerState {id=id,libraryCount=80});
            Apply(s,b); return b;
        }
        static string Draw(GameSession s, int owner, string profile) => (string)typeof(GameSession)
            .GetMethod("ResolveLocalLibrarySleeve",Hidden).Invoke(s,new object[]{owner,profile});
        static void Bind(GameSession s,string pin)
        {
            var root=Path.GetFullPath("SyntheticD41"); string mine=Path.Combine(root,"Original.txt"), other=Path.Combine(root,"Other.txt");
            var setup=GameSetup.Commander(mine,new[]{other,other,other});
            var store=new CommanderDeckBackdrop(root,_=>null,(_,__)=>Assert.Fail("Match cannot write preferences"),
                f=>f==mine?pin:throw new InvalidOperationException("Read other deck"));
            string wire=JsonConvert.SerializeObject(setup);
            store.BindLocal(s,setup);
            Assert.AreEqual(wire,JsonConvert.SerializeObject(setup));
            Assert.IsNull(s.JoinMessage);
        }

        [Test]
        public void NoPinFollowsLiveProfileWhileExplicitCompassAndTideOverrideItOnlyForOwner()
        {
            foreach(string pin in new[]{null,Compass,Tide})
            {
                var s=Session(); Bind(s,pin); Hello(s); View(s,11); Board(s);
                Assert.AreEqual(pin??Compass,Draw(s,11,Compass));
                Assert.AreEqual(pin??Tide,Draw(s,11,Tide));
                Assert.AreEqual(Compass,Draw(s,10,Tide));
            }
        }

        [TestCase("same"),TestCase("different-owner"),TestCase("different-seat"),TestCase("different-game")]
        public void ReconnectNeedsFreshHelloViewAndBoardForTheVerySameOwner(string kind)
        {
            var s=Session(); Bind(s,Tide); Hello(s); View(s,11); Board(s);
            Assert.AreEqual(Tide,Draw(s,11,Compass));
            s.Reconnect(Link());
            Assert.AreEqual(Compass,Draw(s,11,Tide));
            Hello(s,kind=="different-game"?"different":"fixture",kind=="different-seat"?2:1);
            Assert.AreEqual(Compass,Draw(s,11,Tide));
            int me=kind=="different-owner"?12:11;
            View(s, me); Assert.AreEqual(Compass,Draw(s,me,Tide),"Retained pre-reconnect board is not sufficient.");
            Board(s); Assert.AreEqual(kind=="same"?Tide:Compass,Draw(s,me,Compass));
            Assert.AreEqual(Compass,Draw(s,10,Tide));
        }

        [Test]
        public void ReconnectWithoutFreshHelloCannotReuseRetainedHelloOrPreviousOwnership()
        {
            var s=Session(); Bind(s,Tide); Hello(s); View(s,11); Board(s);
            Assert.AreEqual(Tide,Draw(s,11,Compass));
            s.Reconnect(Link());
            View(s,11); Board(s);
            Assert.AreEqual(Compass,Draw(s,11,Tide));
        }

        [Test]
        public void DuplicatePlayerEntriesAndAbsentLibrarySuppressConfirmedDeckPin()
        {
            var s=Session(); Bind(s,Tide); Hello(s); View(s,11); var board=Board(s);
            Assert.AreEqual(Tide,Draw(s,11,Compass));
            board.players.Add(new PlayerState{id=11,libraryCount=80});
            Assert.AreEqual(Compass,Draw(s,11,Tide));
            board.players.RemoveAt(board.players.Count-1);
            board.players[1].libraryCount=0;
            Assert.AreEqual(Compass,Draw(s,11,Tide));
        }

        [Test]
        public void RevealedLostAndAmbiguousOwnersCannotDisplayPinnedSleeve()
        {
            var s=Session(); Bind(s,Tide); Hello(s); View(s,11); var b=Board(s);
            Assert.AreEqual(Tide,Draw(s,11,Compass));
            b.players[1].libraryTopId=0; Assert.AreEqual(Compass,Draw(s,11,Tide));
            b.players[1].libraryTopId=null; b.players[1].lost=true; Assert.AreEqual(Compass,Draw(s,11,Tide));
            b.players[1].lost=false; View(s,11,12); Assert.AreEqual(Compass,Draw(s,11,Tide));
            View(s,11); b.gameOver=true; Assert.AreEqual(Compass,Draw(s,11,Tide));
        }
    }
}