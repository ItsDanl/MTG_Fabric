using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MTGFabric.Cards;
using MTGFabric.Engine;
using MTGFabric.Protocol;
using UnityEngine;

namespace MTGFabric.Game
{
    /// <summary>
    /// Local presentation only. As with DeckLegality, a local file slot identifies a deck.
    /// Never amend a deck export, join message, rejoin ticket, or the server's setup.
    /// No override (including unknown future IDs) means follow the current profile.
    /// </summary>
    public sealed class CommanderDeckBackdrop
    {
        public enum Mat { Stone, Astral }

        readonly string folder;
        readonly Func<string, string> read;
        readonly Action<string, string> write;

        // A null write removes just this versioned per-deck key. Tests inject a memory store.
        public CommanderDeckBackdrop(string folder, Func<string, string> read, Action<string, string> write)
        {
            this.folder = folder;
            this.read = read ?? throw new ArgumentNullException(nameof(read));
            this.write = write ?? throw new ArgumentNullException(nameof(write));
        }

        internal static CommanderDeckBackdrop Local => new CommanderDeckBackdrop(DeckLibrary.UserFolder,
            key => PlayerPrefs.GetString(key, ""), (key, id) =>
            {
                if (id != null) PlayerPrefs.SetString(key, id);
                else if (PlayerPrefs.HasKey(key)) PlayerPrefs.DeleteKey(key);
                else return;
                PlayerPrefs.Save();
            });

        static Mat? Parse(string id) => id switch { "stone" => Mat.Stone, "astral" => Mat.Astral, _ => null };
        static string Id(Mat? mat) => mat switch { Mat.Stone => "stone", Mat.Astral => "astral", _ => null };

        // Table paint must never read files or query PlayerPrefs every frame.
        public static string Resolve(GameSession session, string profile) =>
            Id(session?.LocalDeckBackdrop ?? Parse(profile)) ?? "stone";

        // Only a direct child of DeckLibrary.UserFolder can own a slot. Keep deck paths, names,
        // card identities and file contents out of the value. The opaque key never leaves this PC.
        string Key(string file)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(file) ||
                file.IndexOf('\0') >= 0 || file.StartsWith(@"\\", StringComparison.Ordinal) ||
                file.StartsWith("//", StringComparison.Ordinal) ||
                !Path.IsPathFullyQualified(file) || !Path.IsPathFullyQualified(folder)) return null;
            try
            {
                var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                string path = Path.GetFullPath(file);
                if (!string.Equals(Path.GetDirectoryName(path), Path.GetFullPath(folder)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), comparison)) return null;
                string name = Path.GetFileName(path);
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path))) return null;
                if (comparison == StringComparison.OrdinalIgnoreCase) path = path.ToUpperInvariant();
                using var sha = SHA256.Create();
                return "commanderBackdrop.deck.v1." +
                    BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path))).Replace("-", "");
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is NotSupportedException ||
                e is System.Security.SecurityException || e is CryptographicException) { return null; }
        }

        public Mat? Read(string file)
        {
            string key = Key(file);
            if (key == null) return null;
            try { return Parse(read(key)); }
            catch (PlayerPrefsException) { return null; }
        }

        public bool Set(string file, Mat? choice)
        {
            string key = Key(file);
            string id = Id(choice);
            if (key == null || (choice.HasValue && id == null)) return false;
            try { write(key, id); return true; }
            catch (PlayerPrefsException) { return false; } // a full preference store must not block a deck save
        }

        // Called only after the editor has saved successfully. A same-slot edit keeps its choice.
        // Duplicating, importing or overwriting an occupied destination starts on the profile.
        public void Saved(string previous, string target, bool existed, bool renamed)
        {
            string to = Key(target);
            if (to == null) return;
            string from = Key(previous);
            if (existed && from == to) return;
            bool moved = renamed && from != null && from != to;
            Set(target, moved && !existed ? Read(previous) : null);
            if (moved) Set(previous, null);
        }

        // Only the first human's own file in an ordinary local game. For online games
        // wait for the actual lobby choice; never guess from MyDeck, an AI, or a saved ticket.
        public void BindLocal(GameSession session, GameSetup setup)
        {
            if (session == null) return;
            session.LocalDeckBackdrop = setup?.mode == "Commander" && !setup.dev && setup.HostPort == 0 &&
                setup.seats?.Count >= 3 && setup.seats[0]?.human == true && setup.seats.Skip(1).All(s => s?.human == false)
                ? Read(setup.seats[0].deck) : null;
        }

        public void BindLobby(GameSession session, LobbyMessage lobby, string file, bool sent)
        {
            if (session == null) return;
            session.LocalDeckBackdrop = sent && ReferenceEquals(session.Lobby, lobby) &&
                lobby?.mode == "Commander" && lobby.you > 0 && lobby.seats?.Count >= 3 &&
                lobby.seats.Any(s => s != null && s.seat == lobby.you && !s.ai && s.connected)
                ? Read(file) : null;
        }
    }
}
