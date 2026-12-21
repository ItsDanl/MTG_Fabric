using System;
using System.Linq;
using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class RemoteSeatCosmeticPaintTests
    {
        static readonly Type Paint = typeof(CommanderHeroIcon).Assembly.GetType("MTGFabric.UI.RemoteSeatCosmeticPaint", true);
        static object Call(string key, params object[] args) =>
            Paint.GetMethod(key, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
        static PlayerState Peer(string sleeve) => new PlayerState { id=7, libraryCount=30, cosmetics=new PublicSeatCosmetics("astral","owl",sleeve) };
        [TestCase("tideweave")][TestCase("emberglass")][TestCase("moonveil")]
        public void OnlyCurrentOccupiedHiddenBackCanWearTheReceivedPreset(string id)
        {
            var peer=Peer(id);
            Assert.AreEqual(id, Call("SleeveFor",peer,peer.cosmetics));
            Assert.IsNull(Call("SleeveFor",peer,null));
            Assert.IsNull(Call("SleeveFor",peer,Peer(id).cosmetics));
        }
        [TestCase("top")][TestCase("visible cards")][TestCase("lost")][TestCase("empty")][TestCase("missing zone")]
        public void PrivateAndUnavailableZonesNeverGetPeerPaint(string condition)
        {
            var peer=Peer("moonveil");
            if(condition=="top") peer.libraryTopId=19;
            if(condition=="visible cards") peer.library.Add(new CardState {id=19});
            if(condition=="lost") peer.lost=true;
            if(condition=="empty") peer.libraryCount=0;
            if(condition=="missing zone") peer.library=null;
            Assert.IsNull(Call("SleeveFor",peer,peer.cosmetics));
        }
        [TestCase("compass")][TestCase("")][TestCase("missing-preset")]
        public void NormalOrUnknownUsesOriginalBack(string id)
        {
            var peer=Peer(id);
            Assert.IsNull(Call("SleeveFor",peer,peer.cosmetics));
        }
        [Test] public void EtchingIsSmallAndTransparentOutsideTheConstellation()
        {
            var pixels=(Color32[])Call("Etching");
            Assert.AreEqual(120*40,pixels.Length);
            Assert.That(pixels.Count(p=>p.a>0),Is.InRange(180,1000));
            Assert.That(pixels.Max(p=>p.a),Is.InRange(150,205));
            for(int x=0;x<120;++x){Assert.Zero(pixels[x].a);Assert.Zero(pixels[39*120+x].a);}
            for(int y=0;y<40;++y){Assert.Zero(pixels[y*120].a);Assert.Zero(pixels[y*120+119].a);}
            // The printed emblem is a background etching, not an implicit seat frame or action highlight.
            Assert.That(pixels.Count(p=>p.a>0)/(float)pixels.Length,Is.LessThan(.21));
        }
        [TestCase(143,80,false)][TestCase(240,57,false)][TestCase(144,58,true)][TestCase(320,180,true)]
        public void EtchingCannotSpillOutsideSmallFloatingPanel(int width,int height,bool expected) =>
            Assert.AreEqual(expected,Call("FitsAccent",(float)width,(float)height));
        [TestCase(1280,720)][TestCase(1920,1080)]
        public void PinStaysInsidePortraitMaskAndOutsideActiveSignals(int width,int height)
        {
            const double w=80; double size=(int)Paint.GetField("BadgeSize",BindingFlags.Static|BindingFlags.NonPublic).GetRawConstantValue();
            // Match CreatePin anchors; even its furthest corner remains inside the 80-unit circular art.
            var far=Math.Sqrt(2)*(.185*w+size/2);
            Assert.Less(far,w*.5); // Even the square corners stay inside the mask.
            Assert.Greater(w*.685-size/2,32); // Life plate reaches only the bottom 6 units.
            Assert.Less(w*.315+size/2,60);   // Ally shield is at upper right.
            var panelScale=(float)typeof(TableScreen).GetField("TableScale",BindingFlags.NonPublic|BindingFlags.Static).GetRawConstantValue();
            Assert.That(size*panelScale*Math.Min(width/1920d,height/1080d),Is.GreaterThanOrEqualTo(12d));
        }
    }
}