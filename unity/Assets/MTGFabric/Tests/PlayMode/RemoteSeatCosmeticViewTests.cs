using System;
using System.Reflection;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.Tests
{
    public sealed class RemoteSeatCosmeticViewTests
    {
        [Test, Explicit("Disposable isolated Unity QA only; synthetic panel, no service or player data.")]
        public void LivePeerPresetDecoratesExistingSeatAndClearsOnLossOfProof()
        {
            var root=new GameObject("synthetic peer seat",typeof(RectTransform));
            try
            {
                var table=(RectTransform)root.transform;
                table.sizeDelta=new Vector2(400,200);
                var portrait=Ui.Rect(table,"Portrait");
                var back=Ui.Panel(table,"Library back",Color.white,true);
                back.sprite=TableArt.CardBack;
                var oldSprite=back.sprite;var anchor=back.rectTransform.anchoredPosition;
                var size=back.rectTransform.sizeDelta;
                var type=typeof(CommanderHeroIcon).Assembly.GetType("MTGFabric.UI.RemoteSeatCosmeticPaint",true);
                var paint=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{table},null);
                void Invoke(string method, params object[] args)=>type.GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(paint,args);
                Invoke("BindPortrait",portrait); Invoke("BindConcealedLibrary",back);
                var style=new PublicSeatCosmetics("astral","owl","moonveil");
                var seat=new PlayerState{id=7,libraryCount=40,cosmetics=style};
                Invoke("Apply",seat,style);
                var motif=table.Find("Public Astral seat etching").GetComponent<Image>();
                var pin=portrait.Find("Owl pin").GetComponent<Image>();
                Assert.False(motif.raycastTarget); Assert.False(pin.raycastTarget);
                Assert.True(pin.enabled && motif.enabled);
                Assert.AreEqual(0,motif.transform.GetSiblingIndex());
                Assert.AreNotSame(oldSprite,back.sprite);
                Assert.AreEqual(size,back.rectTransform.sizeDelta);
                Assert.AreEqual(anchor,back.rectTransform.anchoredPosition);
                Assert.True(back.raycastTarget);
                seat.libraryTopId=55; Invoke("Apply",seat,style);
                Assert.AreSame(oldSprite,back.sprite);
                Assert.True(pin.enabled && motif.enabled);
                Invoke("Apply",seat,null);
                Assert.False(pin.enabled || motif.enabled);
                Assert.AreSame(oldSprite,back.sprite);
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}