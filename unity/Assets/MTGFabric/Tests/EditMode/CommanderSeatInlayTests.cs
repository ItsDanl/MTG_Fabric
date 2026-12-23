using System;
using MTGFabric.Protocol;
using MTGFabric.UI;
using NUnit.Framework;
using UnityEngine;

namespace MTGFabric.Tests
{
    public sealed class CommanderSeatInlayTests
    {
        [TestCase("Commander", 2, false)]
        [TestCase("Commander", 3, true)]
        [TestCase("Commander", 4, true)]
        [TestCase("Commander", 6, true)]
        [TestCase("Standard", 4, false)]
        [TestCase("Campaign", 4, false)]
        [TestCase("Overlord", 4, false)]
        [TestCase(null, 4, false)]
        public void OnlyMultiplayerCommander(string mode, int n, bool applies)
        {
            var hello = new HelloMessage { gameType = mode };
            var state = new StateMessage();
            for (int i = 0; i < n; ++i) state.players.Add(new PlayerState { id = i, lost = i == 1 });
            Assert.AreEqual(applies, CommanderSeatInlay.Applies(hello, state));
            Assert.IsFalse(CommanderSeatInlay.Applies(null, state));
            Assert.IsFalse(CommanderSeatInlay.Applies(hello, null));
        }
    }
}
