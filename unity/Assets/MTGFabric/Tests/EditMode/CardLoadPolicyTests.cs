using System;
using NUnit.Framework;
using MTGFabric.Cards;

namespace MTGFabric.Tests
{
    public class CardLoadPolicyTests
    {
        [Test]
        public void MissingFilesAreSkippedOnlyUntilExpiry()
        {
            long now = 1;
            var misses = new CardDiskMissWindow(5, 30, () => now);
            Assert.IsFalse(misses.Contains("Forest")); misses.Add("Forest");
            Assert.IsTrue(misses.Contains("FOREST")); now += 29;
            Assert.IsTrue(misses.Contains("forest")); now++;
            Assert.IsFalse(misses.Contains("forest")); misses.Add("Forest");
            Assert.IsTrue(misses.Contains("forest"));
        }
        [Test]
        public void EvictionKeepsNewCardsAndForgetsOldOnes()
        {
            var misses = new CardDiskMissWindow(2, 30, () => 1);
            misses.Add("A"); misses.Add("B"); misses.Add("C");
            Assert.False(misses.Contains("A")); Assert.True(misses.Contains("B")); Assert.True(misses.Contains("C"));
        }
        [Test]
        public void WarmDeckSortDrawAndSearchSkipDiskForAllCachedMisses()
        {
            var misses = new CardDiskMissWindow();
            int probes = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < 100; i++)
                {
                    string key = "Synthetic " + i;
                    if (!misses.Contains(key)) { probes++; misses.Add(key); }
                }
                Assert.AreEqual(100, probes, "Redraws must not repeat disk probes");
            }
        }
        [Test]
        public void GalleryEvictsOnlyInactivePrintingTextures()
        {
            var pool = new GalleryRetention(2);
            pool.Hold("visible"); pool.Hold("visible");
            Assert.IsNull(pool.Release("visible"));
            Assert.IsNull(pool.Idle("A")); Assert.IsNull(pool.Idle("visible"));
            Assert.IsNull(pool.Idle("B")); Assert.AreEqual("A",pool.Idle("C"));
            pool.Hold("B");
            Assert.IsNull(pool.Release("visible")); // became idle only after final consumer
            Assert.AreEqual("C",pool.Release("B"));
            Assert.IsNull(pool.Release("B")); // destroyed twice is harmless
        }
        [Test]
        public void CachedEntryPointReusesDiskMissesButStoredFactsWinImmediately()
        {
            // Pure managed fixture: no component creation, real profile, HTTP, or asset database.
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance;
            var service = (CardData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CardData));
            var ram = new System.Collections.Generic.Dictionary<string, CardInfo>(StringComparer.OrdinalIgnoreCase);
            long now = 0;
            var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MTGFabric-cache-fixture-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            var paths = new System.Collections.Generic.List<string>();
            try
            {
                typeof(CardData).GetField("memory", fields).SetValue(service, ram);
                typeof(CardData).GetField("diskMisses", fields).SetValue(service,new CardDiskMissWindow(2048,30,()=>now));
                typeof(CardData).GetField("folder", fields).SetValue(service,folder);
                var names = new string[100];
                for (int i=0;i<names.Length;i++) names[i]="Artificial Cache Fixture "+i;
                var watch=System.Diagnostics.Stopwatch.StartNew();
                foreach(var name in names) Assert.IsNull(service.Cached(name));
                var cold=watch.ElapsedTicks;
                watch.Restart();
                foreach(var name in names) Assert.IsNull(service.Cached(name));
                TestContext.WriteLine("Synthetic 100-card Cached() pass, stopwatch ticks: cold="+cold+", warm="+watch.ElapsedTicks);
                var file=System.IO.Path.Combine(folder,names[0]+".json");
                paths.Add(file);
                System.IO.File.WriteAllText(file,"{\"v\":2,\"name\":\"from disk\"}");
                Assert.IsNull(service.Cached(names[0]));
                var stored=new CardInfo {name=names[1],v=2};
                ram[names[1]]=stored;
                Assert.AreSame(stored,service.Cached(names[1]));
                now=30;
                Assert.AreEqual("from disk",service.Cached(names[0]).name);
            }
            finally
            {
                foreach(var f in paths) if(System.IO.File.Exists(f)) System.IO.File.Delete(f);
                System.IO.Directory.Delete(folder);
            }
        }

        [Test]
        public void TerminalPrintingFailureCompletesEachWaiterAndCanRetry()
        {
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var service = (CardImages)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(CardImages));
            var waiting = new System.Collections.Generic.Dictionary<string,System.Collections.Generic.List<Action<UnityEngine.Texture2D>>>();
            var failures = new System.Collections.Generic.HashSet<string>();
            var viewers = new System.Collections.Generic.Dictionary<string,System.Collections.Generic.List<UnityEngine.UI.RawImage>>();
            typeof(CardImages).GetField("waiting",fields).SetValue(service,waiting);
            typeof(CardImages).GetField("failed",fields).SetValue(service,failures);
            typeof(CardImages).GetField("galleryViews",fields).SetValue(service,viewers);
            var key=PrintingThumbnail.Key("51bd2f28-2122-4022-96dc-dc19f9e8fcad");
            int ended=0;
            var callbacks=new System.Collections.Generic.List<Action<UnityEngine.Texture2D>>();
            callbacks.Add(tex=>{ Assert.IsTrue(ReferenceEquals(tex,null)); ended++; });
            callbacks.Add(tex=>ended++);
            waiting.Add(key,callbacks);
            viewers.Add(key,new System.Collections.Generic.List<UnityEngine.UI.RawImage>());
            var fail=typeof(CardImages).GetMethod("Fail",fields);
            fail.Invoke(service,new object[]{key});
            fail.Invoke(service,new object[]{key});
            Assert.AreEqual(2,ended);
            Assert.False(waiting.ContainsKey(key)); Assert.False(failures.Contains(key)); Assert.False(viewers.ContainsKey(key));
        }

        [TestCase("name")]
        [TestCase("set")]
        [TestCase("collector_number")]
        [TestCase("id")]
        [TestCase("mana_cost")]
        public void BadPrintingFieldDoesNotStrandOtherGalleryWaiters(string damaged)
        {
            var json = Newtonsoft.Json.Linq.JObject.FromObject(new { name="A", set="rng", collector_number="42" });
            json[damaged] = new Newtonsoft.Json.Linq.JObject();
            var method=typeof(CardData).GetMethod("ReadPrinting",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            var row=(CardInfo)method.Invoke(null,new object[]{json});
            if (damaged=="id" || damaged=="mana_cost") { Assert.NotNull(row); Assert.IsNull(row.printingId); }
            else Assert.IsNull(row);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("00000000-0000-0000-0000-000000000000")]
        [TestCase("abc/../unexpected")]
        [TestCase("https://example.invalid")]
        public void ThumbnailRequiresARealPrintingIdentifier(string value)
            => Assert.IsNull(PrintingThumbnail.Id(value));
        [Test]
        public void SelectedPrintIdsDoNotAliasNormalArtOrEachOther()
        {
            string a = "271b3ac5-58d0-43a2-927f-f20421272a97", b = "271b3ac5-58d0-43a2-927f-f20421272a96";
            var key = PrintingThumbnail.Key(PrintingThumbnail.Id(a.ToUpperInvariant()));
            Assert.AreEqual(PrintingThumbnail.Key(a), key);
            Assert.True(PrintingThumbnail.IsThumbnailKey(key));
            Assert.False(PrintingThumbnail.IsThumbnailKey("wwk#1_Card Name#small"));
            Assert.False(PrintingThumbnail.IsThumbnailKey(key.Replace('2','_')));
            Assert.AreNotEqual(key, PrintingThumbnail.Key(b));
        }

        [TestCase(PrintingThumbnail.Size.Small, "small")]
        [TestCase(PrintingThumbnail.Size.Card, "normal")]
        [TestCase(PrintingThumbnail.Size.Art, "art_crop")]
        public void GalleryPicturesComeStraightFromThePictureServer(PrintingThumbnail.Size size, string version)
        {
            const string id = "271b3ac5-58d0-43a2-927f-f20421272a97";
            Assert.AreEqual("https://cards.scryfall.io/" + version + "/front/2/7/" + id + ".jpg",
                PrintingThumbnail.Url(PrintingThumbnail.Key(id, size)));
        }
    }
}