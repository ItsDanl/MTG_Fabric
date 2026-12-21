using System;

namespace MTGFabric.UI
{
    public enum PlayAudience { SinglePlayer, Multiplayer }
    public enum PlayKind { Commander, Overlord, Campaign, Standard, Test }

    // Both audiences use the same game modes and saves; only the setup and available modes change.
    public sealed class PlayMenuSelection
    {
        PlayKind soloMode = PlayKind.Commander, multiplayerMode = PlayKind.Commander;
        int commanderFriendSeats = 3, overlordFriendSeats = 2;
        int commanderAiSeats, overlordAiSeats;

        public PlayAudience Audience { get; private set; }
        public bool WithFriends => Audience == PlayAudience.Multiplayer;
        public PlayKind Mode => WithFriends ? multiplayerMode : soloMode;

        public int OnlineFriendSeats => Mode == PlayKind.Overlord ? overlordFriendSeats : commanderFriendSeats;
        public int OnlineAiSeats => Mode == PlayKind.Overlord ? overlordAiSeats : commanderAiSeats;
        public int MaxOnlineFriends => Mode == PlayKind.Overlord ? 2 : 3;
        public int MaxOnlineAi => MaxOnlineFriends - OnlineFriendSeats;

        public static bool Offered(PlayAudience audience, PlayKind key, bool standard, bool developer)
        {
            switch (key)
            {
                case PlayKind.Commander:
                case PlayKind.Overlord:
                case PlayKind.Campaign: return true;
                case PlayKind.Standard: return audience == PlayAudience.SinglePlayer && standard;
                case PlayKind.Test: return audience == PlayAudience.SinglePlayer && developer;
                default: return false;
            }
        }

        public void ChooseAudience(PlayAudience audience) => Audience = audience;

        public bool Choose(PlayKind value, bool standard, bool developer)
        {
            if (!Offered(Audience, value, standard, developer)) return false;
            if (WithFriends) multiplayerMode = value;
            else soloMode = value;
            return true;
        }

        public bool IsTable => Mode == PlayKind.Commander || Mode == PlayKind.Overlord;

        public void SetOnlineFriendSeats(int count)
        {
            if (!WithFriends || !IsTable) return;
            int seats = Math.Max(1, Math.Min(count, MaxOnlineFriends));
            if (Mode == PlayKind.Overlord) overlordFriendSeats = seats;
            else commanderFriendSeats = seats;
            SetOnlineAiSeats(OnlineAiSeats);
        }

        public void SetOnlineAiSeats(int count)
        {
            if (!WithFriends || !IsTable) return;
            int seats = Math.Max(0, Math.Min(count, MaxOnlineAi));
            if (Mode == PlayKind.Overlord) overlordAiSeats = seats;
            else commanderAiSeats = seats;
        }
    }
}
