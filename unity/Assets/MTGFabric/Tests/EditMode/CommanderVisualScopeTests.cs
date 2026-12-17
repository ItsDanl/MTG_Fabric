using System.Collections.Generic;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed partial class CommanderVisualScopeTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void CommanderLifeRejoinSeedsQuietlyThenAllowsLiveFeedback(bool observedOffline)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(TableScreen).GetNestedType("CommanderLifePaint", BindingFlags.NonPublic);
            var paint = System.Activator.CreateInstance(type, nonPublic: true);
            var observe = type.GetMethod("Observe", instance);
            var matches = type.GetMethod("Matches", instance);
            var forget = type.GetMethod("Forget", instance);
            int Generation() => (int)type.GetProperty("Generation", instance).GetValue(paint);
            bool Observe(HelloMessage hello, bool live) =>
                (bool)observe.Invoke(paint, new object[] { hello, live ? 1L : (long?)null, BoardView.Focus });
            bool Captured(HelloMessage hello, bool live, int stamp) =>
                (bool)matches.Invoke(paint, new object[] { hello, live ? 1L : (long?)null, BoardView.Focus, stamp });
            var initial = new HelloMessage { gameId = "same", seat = 1 };
            var rejoined = new HelloMessage { gameId = "same", seat = 1 };

            Assert.That(Observe(initial, false), Is.False, "not an applied live board");
            Assert.That(Observe(initial, true), Is.False, "first board sets a silent baseline");
            Assert.That(Observe(initial, true), Is.True, "subsequent live board can animate confirmed changes");
            int old = Generation();
            Assert.That(Captured(initial, true, old), Is.True);
            Assert.That(Captured(initial, false, old), Is.False, "no delayed effect on closed socket or ended game");
            if (observedOffline) Assert.That(Observe(initial, false), Is.False);

            Assert.That(Observe(rejoined, true), Is.False, "changed life on the first fresh rejoin board must not replay");
            Assert.That(Captured(rejoined, true, old), Is.False, "old delayed callback cannot cross connection");
            Assert.That(Observe(rejoined, true), Is.True, "next genuine change may animate");
            int current = Generation();
            Assert.That(Captured(rejoined, true, current), Is.True);
            rejoined.seat++;
            Assert.That(Captured(rejoined, true, current), Is.False, "wire seat changed even though Hello stayed the same object");
            Assert.That(Observe(rejoined, true), Is.False);
            Assert.That(Observe(rejoined, true), Is.True);
            current = Generation();
            forget.Invoke(paint, null);
            Assert.That(Captured(rejoined, true, current), Is.False, "dispose removes pending authorization");
        }

        [Test]
        public void CommanderLifeNewRawTotalRevokesTheOldSignButKeepsTheNewToken()
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(TableScreen).GetNestedType("CommanderLifePaint", BindingFlags.NonPublic);
            var paint = System.Activator.CreateInstance(type, nonPublic: true);
            var player = new PlayerState { id = 5, life = 37 };
            object Call(string method, params object[] args) => type.GetMethod(method, instance).Invoke(paint, args);

            var badge = typeof(TableScreen).GetMethod("LifeBadgeValue", BindingFlags.Static | BindingFlags.NonPublic);
            int Badge(int old) => (int)badge.Invoke(null, new object[] { true, player.life, old });
            var loss = Call("QueueCue", player.id, 37);
            Assert.That(Badge(40), Is.EqualTo(37));
            player.life = 39;
            Call("PruneCues", new List<PlayerState> { player });
            Assert.That(Badge(37), Is.EqualTo(39));
            Assert.That(Call("ConsumeCue", player.id, loss, player), Is.False);

            // A separate removal may legitimately queue the later gain, but the old
            // callback must not erase it and neither token owns the badge text.
            var gain = Call("QueueCue", player.id, 39);
            Assert.That(Call("ConsumeCue", player.id, loss, player), Is.False);
            Assert.That(Badge(37), Is.EqualTo(39));
            Assert.That(Call("ConsumeCue", player.id, gain, player), Is.True);
            Assert.That(Call("ConsumeCue", player.id, gain, player), Is.False);
        }

        [TestCase("lost")]
        [TestCase("absent")]
        [TestCase("changed-before-callback")]
        [TestCase("end-or-dispose")]
        public void CommanderLifeQueuedEffectRequiresACurrentEligibleRawSeat(string change)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(TableScreen).GetNestedType("CommanderLifePaint", BindingFlags.NonPublic);
            var paint = System.Activator.CreateInstance(type, nonPublic: true);
            var player = new PlayerState { id = 5, life = 37 };
            object Call(string method, params object[] args) => type.GetMethod(method, instance).Invoke(paint, args);
            Call("Observe", new HelloMessage { seat = 1 }, 1L, BoardView.Focus);
            var token = Call("QueueCue", player.id, 37);
            switch (change)
            {
                case "lost": player.lost = true; break;
                case "absent": Call("PruneCues", new List<PlayerState>()); break;
                case "changed-before-callback": player.life = 39; break;
                case "end-or-dispose": Call("Forget"); break;
            }
            Assert.That(Call("ConsumeCue", player.id, token, player), Is.False);
            var badge = typeof(TableScreen).GetMethod("LifeBadgeValue", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(badge.Invoke(null, new object[] { true, player.life, 40 }), Is.EqualTo(player.life));
        }

        [TestCase(BoardView.Focus, BoardView.Table)]
        [TestCase(BoardView.Focus, BoardView.Windows)]
        [TestCase(BoardView.Table, BoardView.Focus)]
        [TestCase(BoardView.Windows, BoardView.Focus)]
        public void CommanderLifeModeChangeInvalidatesDelayedFXWithoutChangingTheBadge(BoardView first, BoardView second)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(TableScreen).GetNestedType("CommanderLifePaint", BindingFlags.NonPublic);
            var paint = System.Activator.CreateInstance(type, nonPublic: true);
            var hello = new HelloMessage { seat = 1 };
            var player = new PlayerState { id = 5, life = 37 };
            object Call(string fn, params object[] args) => type.GetMethod(fn, instance).Invoke(paint, args);
            int Generation() => (int)type.GetProperty("Generation", instance).GetValue(paint);
            var badge = typeof(TableScreen).GetMethod("LifeBadgeValue", BindingFlags.Static | BindingFlags.NonPublic);
            Call("Observe", hello, 1L, first);
            var old = Call("QueueCue", player.id, player.life);
            int firstGeneration = Generation();

            Assert.That(Call("Matches", hello, 1L, second, firstGeneration), Is.False, "before the new view refreshes");
            Assert.That(Call("Observe", hello, 1L, second), Is.False);
            Assert.That(Call("ConsumeCue", player.id, old, player), Is.False);
            Assert.That(Call("Observe", hello, 1L, second), Is.True, "genuine changes in the new view still animate");
            Assert.That(Call("Observe", hello, 1L, first), Is.False);
            Assert.That(Call("Matches", hello, 1L, first, firstGeneration), Is.False, "returning to the old view cannot revive the timer");

            Assert.That(badge.Invoke(null, new object[] { true, player.life, 40 }), Is.EqualTo(37));
            player.lost = true; // same authoritative number, so a cached badge need not rebuild
            Assert.That(badge.Invoke(null, new object[] { true, player.life, 40 }), Is.EqualTo(37));
            Assert.That(badge.Invoke(null, new object[] { false, player.life, 40 }), Is.EqualTo(40), "non-Commander still uses its old presentation");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CommanderLifeAppliedViewRevisionRetiresOldFxEvenWithIdenticalNumericIds(bool atomic)
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var stampType = typeof(GameSession).Assembly.GetType("MTGFabric.Game.AppliedLifeBoardView", true);
            var stamp = System.Activator.CreateInstance(stampType);
            void Apply(string name) => stampType.GetMethod(name, instance).Invoke(stamp, null);
            long? Revision(bool live) =>
                (long?)stampType.GetMethod("Revision", instance).Invoke(stamp, new object[] { live });

            var paintType = typeof(TableScreen).GetNestedType("CommanderLifePaint", BindingFlags.NonPublic);
            var paint = System.Activator.CreateInstance(paintType, nonPublic: true);
            object Paint(string method, params object[] args) => paintType.GetMethod(method, instance).Invoke(paint, args);
            int Generation() => (int)paintType.GetProperty("Generation", instance).GetValue(paint);
            var sameHello = new HelloMessage { seat = 1 };
            var samePlayer = new PlayerState { id = 0, life = 37 };
            bool Observe() => (bool)Paint("Observe", sameHello, Revision(true), BoardView.Focus);
            bool Current(int generation) => (bool)Paint("Matches", sameHello, Revision(true), BoardView.Focus, generation);

            Apply("ObserveState");
            Assert.That(Revision(true), Is.Null, "a board before OpenView does not pair it");
            Apply("ObserveOpenView");
            Assert.That(Revision(true), Is.Null, "the old board is still visible");
            Apply("ObserveState");
            long? initial = Revision(true);
            Assert.That(initial, Is.Not.Null);
            Assert.That(Observe(), Is.False, "initial board silently establishes the baseline");
            Assert.That(Observe(), Is.True, "same applied view, no redundant restart");
            Assert.That(Revision(false), Is.Null, "disconnect cannot authorize a previous pair");
            int oldGeneration = Generation();
            var old = Paint("QueueCue", samePlayer.id, samePlayer.life);

            Apply("ObserveOpenView");
            Assert.That(Revision(true), Is.Null, "an applied OpenView invalidates the old revision without a new board");
            if (!atomic)
            {
                Assert.That(Current(oldGeneration), Is.False);
                Assert.That(Observe(), Is.False, "wait silently if pacing has not applied a state");
            }
            Apply("ObserveState");
            Assert.That(Revision(true), Is.Not.EqualTo(initial));
            Assert.That(Current(oldGeneration), Is.False, "a same-pump new pair is still a different view");
            Assert.That(Observe(), Is.False, "new board seeds silently despite identical Hello, view and player ID");
            Assert.That(Paint("ConsumeCue", samePlayer.id, old, samePlayer), Is.False);
            Apply("ObserveState");
            Assert.That(Observe(), Is.True, "subsequent state in the new view can decorate");
            var current = Paint("QueueCue", samePlayer.id, samePlayer.life);
            Assert.That(Paint("ConsumeCue", samePlayer.id, current, samePlayer), Is.True);
        }

        [TestCase(BoardView.Focus, "Commander", 3, true)]
        [TestCase(BoardView.Focus, "Commander", 4, true)]
        [TestCase(BoardView.Focus, "Commander", 2, false)]
        [TestCase(BoardView.Focus, "Commander", 0, false)]
        [TestCase(BoardView.Table, "Commander", 4, false)]
        [TestCase(BoardView.Windows, "Commander", 4, false)]
        [TestCase(BoardView.Focus, "Standard", 4, false)]
        [TestCase(BoardView.Focus, "Campaign", 4, false)]
        [TestCase(BoardView.Focus, "Overlord", 4, false)]
        [TestCase(BoardView.Focus, "commander", 4, false)]
        [TestCase(BoardView.Focus, null, 4, false)]
        public void OnlyLargeFocusCommanderTablesUseTheOrrery(BoardView view, string mode, int seats, bool expected)
        {
            MethodInfo scope = typeof(TableScreen).GetMethod("UsesOrreryStyle", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(scope, Is.Not.Null);
            Assert.That(scope.Invoke(null, new object[] { view, mode, seats }), Is.EqualTo(expected));
        }

        [TestCase(true, true, false, 56f, true, false)]      // dense opponents
        [TestCase(true, true, false, 72f, true, false)]      // dense local
        [TestCase(true, true, false, 139.65f, true, false)]  // largest local
        [TestCase(true, true, false, 159.99f, true, false)]
        [TestCase(true, true, false, 160f, false, true)]
        [TestCase(true, true, true, 72f, false, true)]       // existing hidden placeholder, not the name
        [TestCase(true, false, false, 72f, false, true)]     // hand/stack/popup
        [TestCase(false, true, false, 72f, true, true)]      // legacy presentation
        [TestCase(false, false, false, 72f, false, true)]
        public void OnlyPlatedMultiplayerCommanderCardsOmitTheFallbackTitle(bool commanderSeats, bool battlefield,
            bool faceDown, float width, bool plate, bool inner)
        {
            MethodInfo layers = typeof(CardWidget).GetMethod("TitleLayers", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(layers, Is.Not.Null);
            Assert.That(layers.Invoke(null, new object[] { battlefield, faceDown, width, commanderSeats }),
                Is.EqualTo((plate, inner)));
        }

        [TestCase(true, ">", 10, 0, false, ">\n+10", false)]
        [TestCase(true, "<", 5, 0, false, "<\n+5", false)]
        [TestCase(true, "<", 0, 0, false, "<", true)]
        [TestCase(true, ">", 0, 0, false, ">", true)]
        [TestCase(true, ">", 1, 0, true, ">\n+1\n!", false)]
        [TestCase(true, "<", 103, 12, true, "<\n+103\n!12", false)]
        [TestCase(true, ">", 10000, 10000, false, ">\n+10000\n!10000", false)]
        [TestCase(false, ">", 10, 2, true, ">\n10\n!2", false)]
        [TestCase(false, "<", 5, 0, true, "<\n5\n!", false)]
        [TestCase(false, ">", 0, 0, false, ">", false)]
        public void OnlyFocusCommanderAddsTheHiddenCardPrefixAndDimsEmptyEdges(
            bool focus, string arrow, int count, int legal, bool marked, string expected, bool dim)
        {
            var label = typeof(TableScreen).GetMethod("BoardPageLabel", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(label, Is.Not.Null);
            Assert.That(label.Invoke(null, new object[] { focus, arrow, count, legal, marked }),
                Is.EqualTo((expected, focus ? 2 : 6, dim)));
        }

        [Test]
        public void TuckedPagerCueTracksUniqueFaceUpHighlightedIdsOnly()
        {
            var set = typeof(TableScreen).GetMethod("SetPageAttachmentHighlight", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(set, Is.Not.Null);
            var cues = new Dictionary<int, CardHighlight>();
            void Put(int id, bool faceDown, CardHighlight highlight) =>
                set.Invoke(null, new object[] { cues, new CardState {
                    id = id, faceDown = faceDown, attachedToId = 50, name = "Test Aura", typeLine = "Enchantment — Aura",
                    controllerId = 1, ownerId = 2
                }, 50, highlight });

            Put(20, false, CardHighlight.Selectable);
            Put(20, false, CardHighlight.Selectable);
            Put(21, false, CardHighlight.Chosen);
            Put(22, true, CardHighlight.Selectable);
            Put(23, false, CardHighlight.None);
            Assert.That(cues.Count, Is.EqualTo(2));
            Assert.That(cues[20], Is.EqualTo(CardHighlight.Selectable));
            Assert.That(cues[21], Is.EqualTo(CardHighlight.Chosen));
            Put(20, true, CardHighlight.Selectable);
            Put(21, false, CardHighlight.None);
            Assert.That(cues, Is.Empty);
        }

        [Test]
        public void AttachmentHighlightsWaitForBothAppliedMessagesOnTheCurrentConnection()
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(GameSession).Assembly.GetType("MTGFabric.Game.TableHighlightFreshness", true);
            var tracker = System.Activator.CreateInstance(type);
            bool Ready(bool connected) => (bool)type.GetMethod("IsReady", members).Invoke(tracker, new object[] { connected });
            void Observe(string method) => type.GetMethod(method, members).Invoke(tracker, null);

            Assert.That(Ready(true), Is.False);
            Observe("ObserveState");
            Assert.That(Ready(true), Is.False, "board before a selection");
            Observe("ObserveSelection");
            Assert.That(Ready(true), Is.True);
            Assert.That(Ready(false), Is.False, "disconnected with old board and selection");
            Observe("Reset");
            Assert.That(Ready(true), Is.False, "connected before replay");
            Observe("ObserveSelection");
            Assert.That(Ready(true), Is.False, "a replayed selection alone cannot bless the old board");
            Observe("ObserveState");
            Assert.That(Ready(true), Is.True);
        }

        [TestCase(false, false, true, false, false, false)]
        [TestCase(true, false, false, false, false, false)]
        [TestCase(true, false, true, true, false, false)]
        [TestCase(true, true, true, false, false, false)]
        [TestCase(true, false, true, false, true, false)]
        [TestCase(true, false, true, false, false, true)]
        public void AttachmentHintsRequireAnActiveBoardAndLocalSeat(
            bool state, bool stateEnded, bool local, bool lost, bool endMessage, bool expected)
        {
            var allowed = typeof(TableScreen).GetMethod("AttachmentPageCuesAllowed", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(allowed.Invoke(null, new object[] {
                state ? new StateMessage { gameOver = stateEnded } : null,
                local ? new PlayerState { lost = lost } : null,
                endMessage ? new GameOverMessage() : null
            }), Is.EqualTo(expected));
        }

        [TestCase("null")]
        [TestCase("missing-id")]
        [TestCase("negative-id")]
        [TestCase("missing-host")]
        [TestCase("invalid-host")]
        [TestCase("different-host")]
        [TestCase("self")]
        [TestCase("face-down")]
        [TestCase("private-peek")]
        [TestCase("blank-name")]
        [TestCase("missing-name")]
        [TestCase("placeholder")]
        [TestCase("missing-type")]
        [TestCase("missing-owner")]
        [TestCase("missing-controller")]
        public void SyntheticIncompleteOrPrivateAttachmentsNeverCreateAHint(string invalid)
        {
            var set = typeof(TableScreen).GetMethod("SetPageAttachmentHighlight", BindingFlags.Static | BindingFlags.NonPublic);
            var cues = new Dictionary<int, CardHighlight>();
            int hostId = 50;
            var card = new CardState { id = 20, attachedToId = hostId, name = "Test Aura", typeLine = "Enchantment — Aura",
                controllerId = 1, ownerId = 2 };
            switch (invalid)
            {
                case "null": card = null; break;
                case "missing-id": card.id = 0; break;
                case "negative-id": card.id = -1; break;
                case "missing-host": card.attachedToId = null; break;
                case "invalid-host": card.attachedToId = hostId = 0; break;
                case "different-host": card.attachedToId = 51; break;
                case "self": card.attachedToId = hostId = card.id; break;
                case "face-down": card.faceDown = true; break;
                case "private-peek": card.peek = true; card.back = new CardState { name = "Do not read" }; break;
                case "blank-name": card.name = " "; break;
                case "missing-name": card.name = null; break;
                case "placeholder": card.name = "Face-down card"; break;
                case "missing-type": card.typeLine = null; break;
                case "missing-owner": card.ownerId = -1; break;
                case "missing-controller": card.controllerId = -1; break;
            }
            set.Invoke(null, new object[] { cues, card, hostId, CardHighlight.Selectable });
            Assert.That(cues, Is.Empty);
        }

        [TestCase(0, 1, true, 1, false, 2, false)]  // one legal pile member + one offscreen legal attachment
        [TestCase(2, 3, true, 0, false, 0, true)]   // mark only on the other edge; middle slot stays uncounted
        [TestCase(1, 3, true, 0, false, 1, true)]   // moving the page makes a different host contribute
        [TestCase(3, 3, true, 0, false, 0, false)]  // final edge unavailable
        [TestCase(4, 3, true, 0, false, 0, false)]  // partial final column (no hidden slots)
        [TestCase(0, 1, false, 1, false, 1, false)] // baseline without attachment cues
        [TestCase(2, 3, false, 0, true, 0, true)]  // existing mark survives
        public void TuckedPagerCuesFollowTheHostRange(int start, int end, bool focus,
            int baseLegal, bool baseMarked, int legal, bool marked)
        {
            var merge = typeof(TableScreen).GetMethod("AddBoardPageAttachmentCues", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(merge, Is.Not.Null);
            var cues = new Dictionary<int, (int legal, bool marked)> { [0] = (1, false), [1] = (1, false), [2] = (0, true) };
            Assert.That(merge.Invoke(null, new object[] { start, end, baseLegal, baseMarked, focus ? cues : null }),
                Is.EqualTo((legal, marked)));
        }

        [TestCase(0, 2)]
        [TestCase(1, 171)]
        [TestCase(7, 171)]
        [TestCase(8, 168)]
        [TestCase(9, 63)]
        [TestCase(10, 2)]
        [TestCase(24, 2)]
        public void HandAlignmentSpendsOnlySpareSpaceAndResets(int count, int expectedRight)
        {
            MethodInfo padding = typeof(TableScreen).GetMethod("HandRightPadding", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(padding, Is.Not.Null);
            int Right(bool align, float width) => (int)padding.Invoke(null, new object[] { align, count, width });

            // 720p and 1080p both use a 1920-wide logical canvas. Simulate an ultrawide
            // shrinking to the smallest logical width and leaving/re-entering Focus.
            const float handWidth = 1090.42f, minimum = handWidth - 10.8f;
            int wide = Right(true, handWidth + 640);
            Assert.That(wide, Is.EqualTo(expectedRight));
            Assert.That(Right(true, minimum), Is.EqualTo(wide));
            Assert.That(Right(false, handWidth), Is.EqualTo(2));
            Assert.That(Right(true, handWidth), Is.EqualTo(wide));
            Assert.That(Right(true, 0), Is.EqualTo(2));
            if (wide > 2)
                Assert.That(2 + wide + 171.5f + (count - 1) * 105.35f, Is.LessThanOrEqualTo(minimum));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(10)]
        [TestCase(24)]
        [TestCase(100)]
        public void RestingFanKeepsWholeFacesBetweenScreenAndBoard(int count)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            MethodInfo pose = typeof(HandCard).GetMethod("RestPose", flags);
            (float angle, float y) At(int i, bool playable, bool fit) =>
                ((float, float))pose.Invoke(null, new object[] { i, count, playable, fit });
            float Table(string field) => (float)typeof(TableScreen).GetField(field, flags).GetRawConstantValue();

            // AspectScaler gives 720p and ultrawide at least 1080 logical units vertically.
            // Hand and My Board are both inset by 2. Use even the unmasked square corners.
            float halfH = Table("HandCell") / 2, halfW = CardWidget.BaseWidth * Table("HandScale") / 2;
            float centre = 2 + halfH - Table("HandCell") * Table("HandHidden");
            float board = 2 + 1080 * Table("HandTop");
            for (int i = 0; i < count; i++)
            {
                var rest = At(i, false, true);
                var ready = At(i, true, true);
                var opposite = At(count - 1 - i, false, true);
                Assert.That((opposite.angle, opposite.y), Is.EqualTo((-rest.angle, rest.y)));
                Assert.That(ready.angle, Is.EqualTo(rest.angle));
                Assert.That(ready.y - rest.y, Is.GreaterThanOrEqualTo(8f));
                if (count > 1 && i == 0) Assert.That(rest.angle, Is.GreaterThan(0));
                double radians = System.Math.Abs(rest.angle) * System.Math.PI / 180;
                double extent = halfW * System.Math.Sin(radians) + halfH * System.Math.Cos(radians);
                Assert.That(centre + rest.y - extent, Is.GreaterThanOrEqualTo(1), "bottom, card " + i);
                Assert.That(centre + ready.y + extent, Is.LessThanOrEqualTo(board - 1), "top, card " + i);

                // Reused widgets outside this mode must recover the original step, drop and lift.
                float k = i - (count - 1) / 2f, max = Mathf.Max(1, (count - 1) / 2f);
                float step = Mathf.Min(4f, 28f / count);
                float drop = (k / max) * (k / max) * Mathf.Min(12f, max * max * step * .8f);
                Assert.That(At(i, false, false), Is.EqualTo((-k * step, -drop)));
                Assert.That(At(i, true, false), Is.EqualTo((-k * step, 16f - drop)));
            }
        }

        [TestCase(0, false, true, null)]
        [TestCase(1, false, true, TextAnchor.UpperCenter)]
        [TestCase(1, false, false, TextAnchor.UpperCenter)]
        [TestCase(2, false, true, TextAnchor.UpperCenter)]
        [TestCase(2, true, true, TextAnchor.UpperRight)]
        [TestCase(2, true, false, TextAnchor.UpperLeft)]
        [TestCase(3, false, true, null)]
        [TestCase(8, true, false, null)]
        public void SparseSupportKeepsActualCardCountAndCentersWithinExistingBands(int count, bool split, bool lands, TextAnchor? expected)
        {
            MethodInfo align = typeof(TableScreen).GetMethod("SparseSupportAlignment", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(align, Is.Not.Null);
            Assert.That(align.Invoke(null, new object[] { count, split, lands }), Is.EqualTo(expected));
        }
    }
}

namespace MTGFabric.Tests
{
    public sealed partial class CommanderVisualScopeTests
    {
        [TestCase(true, false, 5, false, false, 7, 7, false, -1)]
        [TestCase(true, true, 5, false, false, 7, 7, false, 7)]
        [TestCase(false, false, 5, true, false, 0, -1, true, 0)]
        [TestCase(true, true, 0, false, false, 7, 7, false, -1)]
        [TestCase(true, true, 5, false, true, 7, 7, false, -1)]
        [TestCase(true, true, 5, true, false, 7, 7, false, -1)]
        [TestCase(true, true, 5, false, false, 0, 0, false, -1)]
        [TestCase(true, true, 5, false, false, 7, 8, false, -1)]
        [TestCase(true, true, 5, false, false, 7, 7, true, -1)]
        public void CommanderPriorityMarkerRequiresALivePublicSeat(bool commander, bool liveView,
            int turn, bool endedState, bool endMessage, int priority, int owner, bool lost, int expected)
        {
            var state = new MTGFabric.Protocol.StateMessage { turn = turn, gameOver = endedState, priorityPlayerId = priority };
            if (owner >= 0) state.players.Add(new MTGFabric.Protocol.PlayerState { id = owner, lost = lost });
            var helper = typeof(TableScreen).GetMethod("PriorityMarkerSeat", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(helper.Invoke(null, new object[] { commander, liveView, state, endMessage }), Is.EqualTo(expected));
        }
    }
}
