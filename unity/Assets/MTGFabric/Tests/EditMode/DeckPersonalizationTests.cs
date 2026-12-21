using System.Collections.Generic;
using MTGFabric.Game;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class DeckPersonalizationTests
    {
        [TestCase("emberglass", "Emberglass")]
        [TestCase("moonveil", "Moonveil")]
        public void NewPresetRoundTripsThroughProfileAndRollback(string id,string label)
        {
            string cache = "tideweave"; bool fail = true;
            var state = new CommanderSleeveChoice(cache, next => CommanderSleeveChoice.Store(next,()=>cache,x=>cache=x,
                ()=>{ if(fail) throw new System.IO.IOException(); }, x=>x is System.IO.IOException));
            Assert.That(state.TryEquip(id), Is.False);
            Assert.That(state.Selected,Is.EqualTo("tideweave"));
            Assert.That(cache,Is.EqualTo("tideweave")); Assert.IsTrue(state.SaveUncertain);
            fail=false; Assert.IsTrue(state.TryEquip(id)); Assert.IsFalse(state.SaveUncertain);
            Assert.That(new CommanderSleeveChoice(cache,_=>throw new System.Exception()).Selected,Is.EqualTo(id));
            Assert.That(CommanderSleeveChoice.Label(id),Is.EqualTo(label));
        }
        [TestCase("emberglass")]
        [TestCase("moonveil")]
        public void OriginalSleeveArtHasTransparentCornersAndAnOpaqueReadableEmblem(string id)
        {
            var map=CommanderSleeveArt.Sigil(id); int w=CommanderSleeveArt.Width,h=CommanderSleeveArt.Height;
            Assert.That(map.Length,Is.EqualTo(w*h));
            Assert.That(map[0].a,Is.Zero); Assert.That(map[w*h-1].a,Is.Zero);
            var anchor=map[(h/2)*w+w/2]; Assert.That(anchor.a, Is.EqualTo(255));
            int bright=0;
            for(int y=h/2-62;y<=h/2+62;y++) for(int x=w/2-64;x<=w/2+64;x++)
            {
                var c=map[y*w+x]; if (c.r>170 && c.g>140) bright++;
            }
            Assert.Greater(bright,850);
        }
        [Test] public void NewCardsAreDifferentDrawingsNotOnlyNewNames()
        {
            var a=CommanderSleeveArt.Sigil("emberglass"); var b=CommanderSleeveArt.Sigil("moonveil");
            int different=0;
            for(int i=0;i<a.Length;i++) if((a[i].r>175)!=(b[i].r>175)) different++;
            Assert.Greater(different,3000);
        }
        [TestCase("Emberglass")][TestCase("MoonVeil")][TestCase("moonveil.jpg")][TestCase("../emberglass")][TestCase("")]
        public void OnlyExactBuiltInTokensCanPersist(string token)
        {
            Assert.IsFalse(CommanderSleeveChoice.IsKnown(token));
            Assert.IsFalse(new CommanderSleeveChoice(null,_=>throw new System.Exception()).TryEquip(token));
        }
    }
}
