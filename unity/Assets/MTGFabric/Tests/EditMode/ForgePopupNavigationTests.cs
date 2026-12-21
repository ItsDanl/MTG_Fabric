using System.Reflection;
using MTGFabric.UI;
using MTGFabric.Protocol;
using NUnit.Framework;
using UnityEngine.EventSystems;

namespace MTGFabric.Tests
{
    // The same policies exercised by the live popup-only input driver. Mounted routing lives in PlayMode.
    public sealed class ForgePopupNavigationTests
    {
        static object Rule(string name,params object[] args) =>
            typeof(Stage).Assembly.GetType("MTGFabric.UI.PopupNavigation",true).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
        static MethodInfo Route(string method) => typeof(TableScreen).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);

        // This is the policy called by HandlePopupKeyboard before FabricApp's real desktop pass / OK
        // bindings. A command-zone browser or local overlay can exist with no pending Forge request.
        [TestCase(false, false, false, false, true, false, false, "Match", false)]
        [TestCase(false, false, false, false, true, false, true, "Match", true)] // TMP answered before desktop and the panel closed
        [TestCase(true, true, false, true, true, false, false, "Shield", true)] // peek / covered chooser
        [TestCase(true, true, true, true, true, false, false, "Shield", true)] // even Forge's legacy default is covered
        [TestCase(true, true, true, true, false, true, false, "Shield", false)] // Escape alone belongs to owner
        [TestCase(true, true, true, true, true, true, false, "Shield", true)] // never Enter+Escape pass behind it
        [TestCase(true, true, false, true, false, false, false, "Shield", false)] // F1/modifier is not nav
        [TestCase(true, false, false, false, true, false, false, "Shield", true)] // live popup rebuilding
        [TestCase(true, false, false, true, true, false, false, "Scoped", true)] // End Turn / gear without focus
        [TestCase(true, false, false, true, true, false, true, "Scoped", true)] // overlay handled Submit
        [TestCase(true, false, true, true, true, false, false, "LegacyDecision", false)] // old unfocused Forge default
        [TestCase(true, false, true, false, true, false, false, "LegacyDecision", false)] // opening hand unchanged
        [TestCase(true, false, true, true, true, false, true, "LegacyDecision", true)] // focused No claimed
        [TestCase(true, false, true, true, true, true, false, "LegacyDecision", true)]
        public void DesktopPopupGuardRunsBeforeLegacyPassOrOk(bool present, bool shielded, bool legacy, bool sheet,
            bool gesture, bool escape, bool dispatched, string expectedMode, bool expectedKeep)
        {
            var mode = Route("PopupKeyboardMode").Invoke(null, new object[] { present, shielded, legacy, sheet });
            Assert.That(mode.ToString(), Is.EqualTo(expectedMode));
            Assert.That(Route("BlocksMatchKeyboard").Invoke(null, new[] { mode, gesture, escape, dispatched }), Is.EqualTo(expectedKeep));
        }

        [TestCase(true, true, false, false, true)]
        [TestCase(false, true, false, false, false)]
        [TestCase(true, false, false, false, false)]
        [TestCase(true, true, true, false, false)]
        [TestCase(true, true, false, true, false)]
        public void RebuildDoesNotTransferFocusToUnprovenCard(bool sameOption, bool sameFace, bool hidden, bool peek, bool expected)
        {
            var option = new RequestOption { index=3, cardId=19 };
            var face = new CardState { id=19, faceDown=hidden, peek=peek };
            var replaceOption = sameOption ? option : new RequestOption { index=3, cardId=19 };
            var replaceFace = sameFace ? face : new CardState { id=19 };
            var method = typeof(RequestDialog).GetMethod("SamePublicFocusRow", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method.Invoke(null, new object[] { option, replaceOption, face, replaceFace }), Is.EqualTo(expected));
        }

        [TestCase(true, true, true, true, true)]
        [TestCase(false, true, true, true, false)]
        [TestCase(true, false, true, true, false)]
        [TestCase(true, true, false, true, false)]
        [TestCase(true, true, true, false, false)]
        public void TmpSearchAndDelayedFocusRequireTheSameLiveTopOwner(bool same, bool live, bool top, bool eligible, bool expected)
        {
            var opening = new RequestMessage { requestId = 24 };
            var current = same ? opening : new RequestMessage { requestId = 24 };
            var owner = typeof(RequestDialog).GetMethod("OwnsSearch", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(owner.Invoke(null, new object[] { opening, current, live, top, eligible }), Is.EqualTo(expected));
        }

        [TestCase(0f,0f,MoveDirection.None)]
        [TestCase(.54f,.1f,MoveDirection.None)]
        [TestCase(.55f,0f,MoveDirection.Right)]
        [TestCase(.8f,-.8f,MoveDirection.Right)]
        [TestCase(-1f,.3f,MoveDirection.Left)]
        [TestCase(.2f,-1f,MoveDirection.Down)]
        [TestCase(-.1f,.99f,MoveDirection.Up)]
        public void DirectionHasDeadZoneAndDominantAxis(float x,float y,MoveDirection expected) =>
            Assert.That(Rule("Axis",x,y),Is.EqualTo(expected));

        [TestCase(true,false,true)] [TestCase(true,true,true)]
        [TestCase(false,false,false)] [TestCase(false,true,true)]
        public void OnlyExplicitNavigationLeavesMultilineInput(bool single,bool ctrl,bool canLeave) =>
            Assert.That(Rule("CanLeaveField",single,ctrl),Is.EqualTo(canLeave));

        [TestCase(0,0,1,-1)]
        [TestCase(1,0,1,0)]
        [TestCase(1,0,-1,0)]
        [TestCase(3,0,-1,2)]
        [TestCase(3,2,1,0)]
        [TestCase(3,1,1,2)]
        public void LinearNavigationStaysInsideTheList(int n,int at,int delta,int expected) =>
            Assert.That(Rule("Step",n,at,delta),Is.EqualTo(expected));

        [TestCase(-40,40,-20,29,false,0)]
        [TestCase(-40,40,-48,0,false,-8)]
        [TestCase(-40,40,23,67,false,27)]
        [TestCase(-40,40,23,67,true,27)]
        [TestCase(-40,40,-60,0,true,-20)]
        [TestCase(0,40,-25,75,false,-25)]
        [TestCase(0,40,-25,75,true,35)]
        [TestCase(0,0,-25,75,true,0)]
        [TestCase(0,40,10,10,false,0)]
        public void RevealOnlyWhatIsNecessary(float lo,float hi,float targetLo,float targetHi,bool vertical,float expected) =>
            Assert.That(Rule("Edge",lo,hi,targetLo,targetHi,vertical),Is.EqualTo(expected));
    }
}
