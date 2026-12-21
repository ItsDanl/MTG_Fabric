using System;
using System.Reflection;
using MTGFabric.Game;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public sealed class PopupReadableLayoutTests
    {
        static object Call(Type t,string method,params object[] args) => t.GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
        static Type Sheet => typeof(Stage).Assembly.GetType("MTGFabric.UI.PopupQuestionSheet",true);
        [TestCase(1920,780)] [TestCase(1280,780)] [TestCase(640,592)] [TestCase(400,368)]
        public void QuestionHonorsHorizontalBudget(int width,int expected)
            => Assert.That((float)Call(Sheet,"WidthFor",(float)width),Is.EqualTo(expected).Within(.01f));
        [TestCase(639,true,false)] [TestCase(640,true,true)] [TestCase(780,false,false)]
        public void NarrowQuestionsNeverSacrificeTheNameForArt(int width,bool has,bool visible)
            => Assert.That((bool)Call(Sheet,"ShowArt",(float)width,has),Is.EqualTo(visible));
        [TestCase(672,2,110,false)] [TestCase(320,2,245,true)] [TestCase(500,3,210,true)] [TestCase(300,1,500,false)]
        public void LongAnswersStackInsteadOfColliding(int width,int count,int label,bool stacked)
            => Assert.That((bool)Call(Sheet,"StackAnswers",(float)width,count,(float)label),Is.EqualTo(stacked));
        [TestCase(-100,0,-80,-24,0)] // already fully visible
        [TestCase(-100,0,-140,-86,40)] // reveal lower part
        [TestCase(-100,0,-20,35,-35)] // reveal upper part
        [TestCase(-100,0,-290,-90,90)] // taller than viewport: start at its beginning
        [TestCase(-100,0,-115,8,-8)] // taller and spanning both ends
        [TestCase(-100,0,-100,0,0)]
        public void FocusRevealMovesOnlyAsFarAsNeeded(int viewBottom,int viewTop,int answerBottom,int answerTop,int expected)
            => Assert.That((float)Call(Sheet,"RevealOffset",(float)viewBottom,(float)viewTop,(float)answerBottom,(float)answerTop),Is.EqualTo(expected));

        [TestCase(720,1400,170)] [TestCase(1080,5000,280)] [TestCase(400,2000,130)] [TestCase(720,200,54)]
        public void TallQuestionLeavesRoomForBodyAndFooter(int height,int wanted,int foot)
        {
            var result=(float)Call(Sheet,"PanelHeight",(float)height,(float)wanted,(float)foot);
            Assert.That(result,Is.LessThanOrEqualTo(height-32));
            Assert.That(result-foot,Is.GreaterThanOrEqualTo(92));
        }
        [TestCase("Asmoranomardicadaistinaculdacar")]
        [TestCase("The Reality Chip, an Improbably Long Commander Name for This Fixture")]
        [TestCase("Ratonhnhaké꞉ton")]
        public void CommanderDecisionKeepsTheFullDisclosedName(string name)
        {
            var q=QuestionText.Describe(name+": If a commander is in a graveyard or in exile, its owner may put it into the command zone.");
            Assert.That(q.CommanderSubject,Is.EqualTo(name));
            Assert.That(q.Yes,Is.EqualTo("Move to command zone")); Assert.That(q.No,Is.EqualTo("Leave where it is"));
            Assert.That(q.Title,Does.Contain(name));
        }
        [Test] public void UnnamedOrOtherQuestionNeverInventsIdentity()
        {
            var q=QuestionText.Describe("Apply replacement effect of Commander Effect?\nIf a commander would be put into the command zone.");
            Assert.That(q.CommanderSubject,Is.EqualTo("Your commander"));
            Assert.That(QuestionText.Describe("Pay 2 life?").CommanderSubject,Is.Null);
        }
        [TestCase(640,398,640)] [TestCase(640,1792,1792)] [TestCase(1280,0,1280)]
        public void DenseRowsScrollRatherThanDiscardChoices(int viewport,int wanted,int width)
        {
            var t=typeof(Stage).Assembly.GetType("MTGFabric.UI.PopupChoiceStrip",true);
            Assert.That((float)Call(t,"WidthFor",(float)viewport,(float)wanted),Is.EqualTo(width));
        }
        [TestCase(false,"Partner Two, Known Title","Partner Two, Known Title")]
        [TestCase(true,"Unrevealed fixture identity","Face-down card")]
        [TestCase(false,"","Card")]
        public void BrowserCaptionUsesOnlyExposedIdentity(bool faceDown,string name,string want)
            => Assert.That(Call(typeof(Stage),"ZoneCaption",new CardState{faceDown=faceDown,name=name}),Is.EqualTo(want));
    }
}
