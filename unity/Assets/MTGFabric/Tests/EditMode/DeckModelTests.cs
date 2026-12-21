using MTGFabric.Cards;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    /// <summary>Deck text as Moxfield exports it (lines from a real plain-text export, 2026-11-25).</summary>
    public class DeckModelTests
    {
        [Test]
        public void PrintedTitlesKeepTheirArtAndUseRulesNames()
        {
            var d = DeckModel.Parse("test", "Commander\n1 Miku, Font of Pop\nDeck\n1 Bucklebury Ferry (LTC) 401 *F*\n1 Starbase Yorktown (SDS) 28\n1 Unknown (SDS) 28\nSideboard\n1 Dracula, Lord of Blood / Dracula, Lord of Bats (VOW) 338");
            Assert.AreEqual("Giada, Font of Hope", d.Commanders[0].Name);
            Assert.AreEqual("SLD#1586", d.Commanders[0].Printing);
            Assert.AreEqual("Oboro, Palace in the Clouds", d.Main[0].Name);
            Assert.AreEqual("LTC#401", d.Main[0].Printing);
            Assert.AreEqual("Talon Gates of Madara", d.Main[1].Name);
            Assert.AreEqual("SDS#28", d.Main[1].Printing);
            Assert.AreEqual("Unknown", d.Main[2].Name);
            Assert.AreEqual("Voldaren Bloodcaster", d.Sideboard[0].Name);
            Assert.AreEqual(d.ToText(), DeckModel.Parse("again", d.ToText()).ToText());
        }

        const string PlainExport =
            "1 Nissa, Resurgent Animist (PWCS) 2025-2 *F*\n" +
            "1 Amulet of Vigor (PLST) WWK-121 *F*\n" +
            "1 City of Traitors (WC99) kb143a\n" +
            "1 Invasion of Ikoria / Zilortha, Apex of Ikoria (MOM) 190\n" +
            "2 Forest (TDM) 291 *F*\n" +
            "\n" +
            "SIDEBOARD:\n" +
            "1 Monster Manual / Zoological Study (CLB) 242\n";

        [Test]
        public void ReadsPlainExport()
        {
            var deck = DeckModel.Parse("Nissa", PlainExport);
            Assert.AreEqual(0, deck.Commanders.Count, "no header: the import picks the commander");
            Assert.AreEqual(5, deck.Main.Count);
            Assert.AreEqual(1, deck.Sideboard.Count);

            var nissa = deck.Main[0];
            Assert.AreEqual("Nissa, Resurgent Animist", nissa.Name);
            Assert.AreEqual("PWCS", nissa.Set);
            Assert.AreEqual("2025-2", nissa.Number);
            Assert.AreEqual("Amulet of Vigor", deck.Main[1].Name);
            Assert.AreEqual("WWK-121", deck.Main[1].Number);
            Assert.AreEqual("Invasion of Ikoria // Zilortha, Apex of Ikoria", deck.Main[3].Name);
            Assert.AreEqual(2, deck.Main[4].Count);
            Assert.AreEqual("Monster Manual // Zoological Study", deck.Sideboard[0].Name);
        }

        [TestCase("1 Nissa, Resurgent Animist (PWCS) 2025-2\n1 Sol Ring")]
        [TestCase("Deck\r\n1 Nissa, Resurgent Animist (PWCS) 2025-2\r\n1 Sol Ring")]
        [TestCase("Sideboard:\n1 Sol Ring\nDeck:\n1 Nissa, Resurgent Animist (PWCS) 2025-2")]
        public void WholeCommanderImportAndEditorReplacementUseTheSameFirstMainCard(string text)
        {
            var library = DeckModel.Parse("Deck", text);
            Assert.That(library.ApplyCommanderImportFallback(), Is.True);
            var draft = new DeckModel { Name = "Deck" };
            draft.Commanders.Add(new DeckModel.Entry { Name = "Old commander", Count = 1 });
            var replacement = DeckModel.Parse("Deck", text);
            Assert.That(replacement.ApplyCommanderImportFallback(), Is.True);
            draft.ReplaceCards(replacement);
            Assert.That(draft.ToText(), Is.EqualTo(library.ToText()));
            Assert.That(draft.Commanders[0].Name, Is.EqualTo("Nissa, Resurgent Animist"));
            Assert.That(draft.Commanders[0].Printing, Is.EqualTo("PWCS#2025-2"));
        }

        [Test]
        public void ExplicitCommanderSectionWinsOverFirstMainCard()
        {
            const string text = "Deck\n1 Sol Ring\nCOMMANDER:\n1 Tymna the Weaver\n1 Thrasios, Triton Hero";
            var pasted = DeckModel.Parse("Deck", text);
            Assert.That(pasted.ApplyCommanderImportFallback(), Is.False);
            CollectionAssert.AreEqual(new[]{"Tymna the Weaver", "Thrasios, Triton Hero"},
                pasted.Commanders.ConvertAll(e => e.Name));
            Assert.That(pasted.Main[0].Name, Is.EqualTo("Sol Ring"));
        }

        [Test]
        public void PlainParsingForOtherFormatsDoesNotAssignCommander()
        {
            var deck = DeckModel.Parse("Standard-format example", "Deck\n4 Forest");
            Assert.That(deck.Commanders, Is.Empty);
            Assert.That(deck.MainCount, Is.EqualTo(4));
        }

        [Test]
        public void SavedFormRoundTrips()
        {
            var deck = DeckModel.Parse("Nissa", PlainExport);
            deck.MakeCommander(deck.Main[0]);
            var again = DeckModel.Parse("Nissa", deck.ToText());
            Assert.AreEqual("Nissa, Resurgent Animist", again.Commanders[0].Name);
            Assert.AreEqual(4, again.Main.Count);
            Assert.AreEqual(1, again.Sideboard.Count);
            Assert.AreEqual(deck.ToText(), again.ToText());
        }
    
        [Test]
        public void ImportAddsOrReplaces_ExportWithOrWithoutPrintings()
        {
            var deck = DeckModel.Parse("d", "Commander\n1 Atraxa, Praetors' Voice\nDeck\n1 Sol Ring (C21) 263\n2 Forest");
            var more = DeckModel.Parse("x", "1 Sol Ring\n3 Forest\n1 Arcane Signet");
            deck.AddCards(more);
            Assert.AreEqual(2, deck.Main.Find(e => e.Name == "Sol Ring").Count, "an extra copy of a card already there");
            Assert.AreEqual(5, deck.Main.Find(e => e.Name == "Forest").Count);
            Assert.IsNotNull(deck.Main.Find(e => e.Name == "Arcane Signet"));
            Assert.AreEqual("C21", deck.Main.Find(e => e.Name == "Sol Ring").Set, "the printing already chosen stays");
            StringAssert.Contains("Sol Ring (C21) 263", deck.ToText(true));
            StringAssert.DoesNotContain("(C21)", deck.ToText(false));
            deck.ReplaceCards(more);
            Assert.AreEqual(0, deck.Commanders.Count);
            Assert.AreEqual(3, deck.Main.Count);
            Assert.AreEqual("d", deck.Name, "the deck keeps its name");
        }
    }
}
