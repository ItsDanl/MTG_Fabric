using MTGFabric.Game;
using MTGFabric.Protocol;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class CardComparisonTests
    {
        CardComparison pin;
        HelloMessage hello;
        StateMessage state;
        PlayerState a, b;
        CardState first, second;

        [SetUp]
        public void SetUp()
        {
            pin = new CardComparison();
            hello = new HelloMessage { gameId = "match", seat = 1 };
            state = new StateMessage();
            state.players.Add(a = new PlayerState { id = 1 });
            state.players.Add(b = new PlayerState { id = 2 });
            a.battlefield.Add(first = new CardState { id = 10, name = "Soldier", power = 1, toughness = 1 });
            b.battlefield.Add(second = new CardState { id = 11, name = "Soldier", power = 2, toughness = 2 });
        }

        [Test]
        public void SameNameDistinctObjectsUseCurrentForgeFacesNotWidgetCopies()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first.Face()));
            var copy = second.Copy();
            copy.text = "stale widget";
            second.text = "current";
            second.manaCost = "{1}";
            second.setCode = "TST";
            second.number = "2";
            second.typeLine = "Creature";
            a.battlefield[0] = new CardState { id = first.id, name = "Transformed", power = 4, toughness = 5 };
            Assert.IsTrue(pin.TryCompare(hello, state, copy, out var left, out var right));
            Assert.AreEqual(10, left.Id);
            Assert.AreEqual("Transformed", left.Name);
            Assert.AreEqual(4, left.Power);
            Assert.AreEqual(5, left.Toughness);
            Assert.AreEqual(11, right.Id);
            Assert.AreEqual("current", right.Text);
            Assert.AreEqual("{1}", right.ManaCost);
            Assert.AreEqual("Creature", right.TypeLine);
            Assert.AreEqual("TST", right.SetCode);
            Assert.AreEqual("2", right.Number);
            Assert.AreEqual("stale widget", copy.text, "a comparison must not edit the widget or game");
        }

        [Test]
        public void ReopeningSameObjectOrSelectingStaleFaceLeavesThePublicPinAlone()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            AssertNoPair(first);
            var alternate = second.Copy();
            alternate.name = "Other side";
            second.back = alternate;
            AssertNoPair(alternate);
            AssertNoPair(null);
            Assert.IsTrue(pin.TryGetPinned(hello, state, out _));
            Assert.IsTrue(pin.TryCompare(hello, state, second, out var left, out var right));
            Assert.AreEqual(left.Name, right.Name);
            Assert.AreNotEqual(left.Id, right.Id);
        }

        [Test]
        public void AReferenceCanBeReplacedOrCleared()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            Assert.IsTrue(pin.TryPin(hello, state, second));
            Assert.IsTrue(pin.TryGetPinned(hello, state, out var face));
            Assert.AreEqual(second.id, face.Id);
            pin.Clear();
            AssertNoPin();
            Assert.IsTrue(pin.TryPin(hello, state, first));
            Assert.IsFalse(pin.TryPin(hello, state, null));
            AssertNoPin();
        }

        [Test]
        public void FaceUpPublicZonesCanSupplyReferences()
        {
            a.battlefield.Clear();
            foreach (var zone in new[] { a.graveyard, b.exile, a.command, b.battlefield })
            {
                zone.Add(first);
                Assert.IsTrue(pin.TryPin(hello, state, first));
                Assert.IsTrue(pin.TryCompare(hello, state, second, out _, out _));
                zone.Clear();
            }
        }

        [Test]
        public void AHiddenIntervalPermanentlyBreaksThePinEvenIfTheIdComesBack()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            a.battlefield.Clear();
            a.hand.Add(first);
            AssertNoPair(second);
            a.hand.Clear();
            a.battlefield.Add(first);
            AssertNoPin();
        }

        [Test]
        public void NoPinOrComparisonFromPrivateZonesStackOrRememberedSource()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            b.battlefield.Clear();
            state.stack.Add(new StackItemState { source = second, sourceCardId = second.id });
            AssertNoPair(second);
            foreach (var zone in new[] { b.hand, a.library })
            {
                zone.Add(second);
                AssertNoPair(second);
                Assert.IsFalse(pin.TryPin(hello, state, second));
                AssertNoPin();
                zone.Clear();
                Assert.IsTrue(pin.TryPin(hello, state, first));
            }
        }

        [Test]
        public void PrivatePeekAndFaceDownFrontNeverBecomeReferences()
        {
            var stale = first.Copy();
            Assert.IsTrue(pin.TryPin(hello, state, first));
            first.faceDown = true;
            first.peek = true;
            first.back = stale;
            AssertNoPin();
            Assert.IsFalse(pin.TryPin(hello, state, stale));
            Assert.IsFalse(pin.TryPin(hello, state, first.Flipped()));
            Assert.IsTrue(pin.TryPin(hello, state, second));
            AssertNoPair(stale);
            first.faceDown = false;
            AssertNoPair(stale);
            first.peek = false;
            Assert.IsTrue(pin.TryCompare(hello, state, first, out _, out _));
        }

        [Test]
        public void InconsistentOrIncompleteIdentitiesFailClosed()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            b.graveyard.Add(first.Copy());
            AssertNoPin();
            b.graveyard.Clear();
            a.library.Add(first.Copy());
            Assert.IsFalse(pin.TryPin(hello, state, first));
            a.library.Clear();
            first.name = " ";
            Assert.IsFalse(pin.TryPin(hello, state, first));
            first.name = "Synthetic";
            first.id = -5;
            Assert.IsFalse(pin.TryPin(hello, state, first));
            first.id = 0;
            Assert.IsFalse(pin.TryPin(hello, state, first));
            a.command = null;
            Assert.IsFalse(pin.TryPin(hello, state, second));
        }

        [Test]
        public void ReconnectAndMissingStateClearEvenWhenIdsAndSeatAreReused()
        {
            Assert.IsFalse(pin.TryPin(null, state, first));
            Assert.IsTrue(pin.TryPin(hello, state, first));
            var rejoin = new HelloMessage { gameId = hello.gameId, seat = hello.seat };
            Assert.IsFalse(pin.TryGetPinned(rejoin, state, out var left));
            Assert.IsNull(left.Name);
            AssertNoPin();
            Assert.IsTrue(pin.TryPin(hello, state, first));
            Assert.IsFalse(pin.TryGetPinned(hello, null, out _));
            AssertNoPin();
            Assert.IsTrue(pin.TryPin(hello, state, first));
            state.gameOver = true;
            AssertNoPair(second);
            Assert.IsFalse(pin.TryPin(hello, state, second));
            state.gameOver = false;
            AssertNoPin();
        }

        [Test]
        public void CheckingEligibilityDoesNotChangeThePinOrExposeAPrivateFace()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            Assert.IsTrue(CardComparison.CanPin(hello, state, second));
            Assert.IsFalse(CardComparison.CanPin(null, state, second));
            Assert.IsFalse(CardComparison.CanPin(hello, null, second));
            b.battlefield.Clear();
            b.hand.Add(second);
            Assert.IsFalse(CardComparison.CanPin(hello, state, second));
            Assert.IsTrue(pin.TryGetPinned(hello, state, out var face));
            Assert.AreEqual(first.id, face.Id);
        }

        [Test]
        public void AForgeSnapshotWithAPeekableBackExpiresTheReference()
        {
            Assert.IsTrue(pin.TryPin(hello, state, first));
            const string line = @"{""type"":""state"",""players"":[{""id"":1,""exile"":[{
                ""id"":10,""faceDown"":true,""name"":""Face-down card"",""peek"":true,
                ""back"":{""id"":10,""name"":""Soldier""}}]}]}";
            var next = (StateMessage)ProtocolParser.Parse(line);
            Assert.IsFalse(pin.TryGetPinned(hello, next, out var face));
            Assert.AreEqual(default(CardComparison.Face), face);
            Assert.IsFalse(CardComparison.CanPin(hello, next, next.players[0].exile[0].back));
            AssertNoPin();
        }

        void AssertNoPin()
        {
            Assert.IsFalse(pin.TryGetPinned(hello, state, out var face));
            Assert.AreEqual(default(CardComparison.Face), face);
        }

        void AssertNoPair(CardState selected)
        {
            Assert.IsFalse(pin.TryCompare(hello, state, selected, out var left, out var right));
            Assert.AreEqual(default(CardComparison.Face), left);
            Assert.AreEqual(default(CardComparison.Face), right);
        }
    }
}
