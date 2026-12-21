using System;
using System.Collections.Generic;
using MTGFabric.Engine;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public class CombatCardTravelTests
    {
        static CardState Card(int id) => new CardState { id=id, name="Public card" };
        static CombatEntry Attack(int source, int target, bool player) =>
            new CombatEntry { attackerId=source, defenderId=target, defenderIsPlayer=player };

        [TestCase(-360,0,true,-32,0)] [TestCase(360,0,true,32,0)]
        [TestCase(0,-480,true,0,-48)] [TestCase(0,480,true,0,48)]
        [TestCase(-160,240,false,-32,48)] [TestCase(160,-240,false,32,-48)]
        [TestCase(0,0,true,0,0)]
        public void NearEdgeDoesNotRedirectToSourceLane(float x,float y,bool circle,float ex,float ey)
        {
            var end=CombatCardTravel.NearEdge(new Vector2(x,y),new Vector2(32,48),circle);
            Assert.That(end.x, Is.EqualTo(ex).Within(.002f)); Assert.That(end.y,Is.EqualTo(ey).Within(.002f));
        }

        [Test]
        public void AllCommanderSeatOriginsContactExactOvalNotARectangularCorner()
        {
            for(int i=0;i<360;i++)
            {
                double a=i*Math.PI/180;
                var from=new Vector2((float)Math.Cos(a)*480,(float)Math.Sin(a)*440);
                var point=CombatCardTravel.NearEdge(from,new Vector2(52,47),true);
                double e=point.x*point.x/(52*52)+point.y*point.y/(47*47);
                Assert.That(e,Is.EqualTo(1).Within(.0001));
                Assert.That(Vector2.Dot(point,from),Is.GreaterThan(0));
            }
        }
        [Test] public void TravelsOutHitsAndReturnsWithoutOvershootingEitherAnchor()
        {
            Assert.AreEqual(0,CombatCardTravel.Progress(0));
            Assert.AreEqual(1,CombatCardTravel.Progress(CardWidget.StrikeHit));
            Assert.AreEqual(1,CombatCardTravel.Progress(CardWidget.StrikeHit+CardWidget.HitStop/2));
            Assert.AreEqual(0,CombatCardTravel.Progress(CardWidget.StrikeLength));
            for(float t=0;t<.7f;t+=.001f) Assert.That(CombatCardTravel.Progress(t),Is.InRange(0f,1f));
        }

        [Test] public void ABlockedAttackerDoesNotTravelToDefenderOrGuessTrample()
        {
            var a=Attack(20,3,true); Assert.True(CombatCardTravel.Direct(a));
            a.blockerIds.Add(4); Assert.False(CombatCardTravel.Direct(a));
            a.blockerIds=null; Assert.False(CombatCardTravel.Direct(a));
            Assert.False(CombatCardTravel.Direct(Attack(20,-1,false)));
        }
        [Test] public void APlayerAndACardWithTheSameNumberAreNotInterchangeable()
        {
            var b=new StateMessage {turn=5}; var a=Attack(20,3,true); b.combat.Add(a);
            Assert.True(CombatCardTravel.Tracks(b,5,20,3,true));
            Assert.False(CombatCardTravel.Tracks(b,5,20,3,false));
            a.defenderIsPlayer=false; Assert.True(CombatCardTravel.Tracks(b,5,20,3,false));
            a.blockerIds.Add(9); Assert.False(CombatCardTravel.Tracks(b,5,20,3,false));
        }
        [Test] public void DelayedTripsStopAfterRetargetTurnOrGameOver()
        {
            var b=new StateMessage {turn=5}; var a=Attack(20,3,false); b.combat.Add(a);
            Assert.False(CombatCardTravel.Tracks(b,6,20,3,false));
            a.defenderId=4;Assert.False(CombatCardTravel.Tracks(b,5,20,3,false));
            a.defenderId=3;b.gameOver=true;Assert.False(CombatCardTravel.Tracks(b,5,20,3,false));
            b.gameOver=false;b.combat.Clear();Assert.False(CombatCardTravel.Tracks(b,5,20,3,false));
        }
        [Test] public void UnprovenOrObscuredFacesNeverProvideCardArt()
        {
            var c=Card(24);Assert.True(CombatCardTravel.PublicFace(c,24,1));
            Assert.False(CombatCardTravel.PublicFace(c,13,1));Assert.False(CombatCardTravel.PublicFace(c,24,2));
            c.faceDown=true;Assert.False(CombatCardTravel.PublicFace(c,24,1));c.faceDown=false;
            c.name="";Assert.False(CombatCardTravel.PublicFace(c,24,1));
        }
        [Test] public void OnlyALivingSeatsBattlefieldCanSupplyAnAnchor()
        {
            var b=new StateMessage();var p=new PlayerState{id=1};var c=Card(4);b.players.Add(p);p.hand.Add(c);
            Assert.Null(CombatCardTravel.Battlefield(b,4));p.hand.Clear();p.battlefield.Add(c);
            Assert.AreSame(c,CombatCardTravel.Battlefield(b,4));p.lost=true;Assert.Null(CombatCardTravel.Battlefield(b,4));
        }
        [TestCase("LOYALTY",true)] [TestCase("DEFENSE",true)] [TestCase("CHARGE",false)]
        public void FoldedDamageNeedsEvidenceOnTheDefendingPermanent(string counter,bool supported)
        {
            var x=Card(17); var y=Card(17);x.counters=new Dictionary<string,int>{{counter,5}};
            y.counters=new Dictionary<string,int>{{counter,1}};
            Assert.AreEqual(supported,CombatCardTravel.DirectPermanentHit(x,y));
            y.id=2;Assert.False(CombatCardTravel.DirectPermanentHit(x,y));
        }
        [Test] public void DisappearingOrFaceDownCardsAndUnchangedBoardsDoNotProveDirectDamage()
        {
            var x=Card(17);var y=Card(17);
            Assert.False(CombatCardTravel.DirectPermanentHit(x,null));
            Assert.False(CombatCardTravel.DirectPermanentHit(x,y));
            y.damage=2;Assert.True(CombatCardTravel.DirectPermanentHit(x,y));
            y.faceDown=true;Assert.False(CombatCardTravel.DirectPermanentHit(x,y));
        }
        [Test] public void SingleConfirmedBlockerIsNeverThePortraitEvenWhenIdsMatch()
        {
            var state=new StateMessage{turn=7};var a=Attack(22,5,true);a.blockerIds.Add(5);state.combat.Add(a);
            Assert.True(CombatCardTravel.Tracks(state,7,22,5,false,true));
            Assert.False(CombatCardTravel.Tracks(state,7,22,5,true,true));
            Assert.False(CombatCardTravel.Tracks(state,7,22,5,true,false));
            a.blockerIds.Add(6);
            Assert.False(CombatCardTravel.Tracks(state,7,22,5,false,true));
        }
        [Test] public void RemovedBlockerDoesNotRedirectOntoDefender()
        {
            var history=new CombatCardTravel.BlockHistory();var s=new StateMessage();var a=Attack(5,2,true);s.combat.Add(a);
            history.Observe(s);Assert.True(history.AllowsDirect(5));
            a.blockerIds.Add(11);history.Observe(s);a.blockerIds.Clear();history.Observe(s);Assert.False(history.AllowsDirect(5));
            Assert.True(history.AllowsDirect(4));history.Clear();Assert.True(history.AllowsDirect(5));
        }        // A deterministic replay of the normal PlayerLoop ordering: GameSession.Pump is called
        // in Update before the visual would have hit in LateUpdate. The real frame boundary
        // keeps the old permanent/blocker for precisely that frame, never for a second frame.
        sealed class TravelPacing : IPacing, IStateVisualBoundary
        {
            public CombatCardTravel.ContactFrame Contact = new CombatCardTravel.ContactFrame();
            public int Frame;
            public float Before(StateMessage current, StateMessage next) => 0f;
            public float After(StateMessage old, StateMessage now) => 0f;
            public bool Quiet(StateMessage current, StateMessage next) => false;
            public bool YieldBeforeApplying(StateMessage next) => Contact.Yield(next,Frame);
        }

        [TestCase(false)] [TestCase(true)]
        public void PumpBeforeVisualCanRenderLethalCardImpactExactlyOnce(bool wasABlocker)
        {
            using(var wire=new ForgeConnection())
            {
                var pacing=new TravelPacing {Frame=42};
                var session=(GameSession)Activator.CreateInstance(typeof(GameSession),
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,
                    null,new object[]{wire,new GameSession.YieldOptions(),true,true},null);
                session.Pace=pacing;
                var before=new StateMessage{turn=5};
                var attacker=Card(1); var damageVictim=Card(2); var player=new PlayerState {id=7};
                before.players.Add(player);player.battlefield.Add(attacker);player.battlefield.Add(damageVictim);
                var attack=Attack(1,wasABlocker ? 7 : 2,wasABlocker);
                if(wasABlocker) attack.blockerIds.Add(2);
                before.combat.Add(attack);
                wire.Incoming.Enqueue(before);session.Pump();

                var after=new StateMessage{turn=5};
                var survivor=new PlayerState{id=7};survivor.battlefield.Add(attacker);after.players.Add(survivor);
                var prompt=new PromptMessage{message="Choice arrives before the damage state"};
                wire.Incoming.Enqueue(prompt);wire.Incoming.Enqueue(after);
                int landings=0;
                pacing.Contact.Begin(after);
                pacing.Contact.Add(frame =>
                {
                    Assert.AreEqual(42,frame);
                    Assert.AreSame(before,session.State);
                    Assert.True(CombatCardTravel.Tracks(session.State,5,1,2,false,wasABlocker));
                    Assert.AreSame(damageVictim,CombatCardTravel.Battlefield(session.State,2));
                    landings++;
                    return true;
                });

                session.Pump();
                Assert.AreSame(prompt,session.Prompt,"waiting for the visual does not intercept a question");
                Assert.AreSame(before,session.State,"the old verified anchor survives the contact frame");
                Assert.AreEqual(1,landings);
                session.Pump();
                Assert.AreEqual(1,landings,"same-frame re-entry cannot double play");
                Assert.AreSame(before,session.State);

                pacing.Frame++;
                session.Pump();
                Assert.AreSame(after,session.State,"the exact damage snapshot is applied next frame");
                Assert.IsNull(CombatCardTravel.Battlefield(session.State,2));
                Assert.AreEqual(1,landings);
            }
        }

        [Test] public void InvalidOrAlreadyPaintedContactsDontWaitAndNeverRunForOtherSnapshots()
        {
            var latch=new CombatCardTravel.ContactFrame();
            var pending=new StateMessage();var unrelated=new StateMessage();
            int attempted=0;
            latch.Begin(pending);
            latch.Add(frame=>{attempted++;return false;});
            Assert.False(latch.Yield(unrelated,42));Assert.AreEqual(0,attempted);
            Assert.False(latch.Yield(pending,42));Assert.AreEqual(1,attempted);
            Assert.False(latch.Yield(pending,43));Assert.AreEqual(1,attempted);
        }
        [Test] public void ReplayedSnapshotDoesNotEmitSecondTripButDoubleStrikeGetsBothSteps()
        {
            var c=Card(17);c.keywords=new List<string>{"Double Strike"};
            var a=Attack(17,2,true);var s=new CombatStrikes();
            Assert.True(s.Start(a,true,_=>c));Assert.False(s.Start(a,true,_=>c));
            Assert.True(s.Start(a,false,_=>c));Assert.False(s.Start(a,false,_=>c));
        }
    }
}
