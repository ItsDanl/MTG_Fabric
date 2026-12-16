using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MTGFabric.Engine
{
    /// <summary>
    /// Single-use client proof for the dedicated Java Local Standard child. READY chooses an endpoint,
    /// not an authenticated transport. Only a verified ACCEPT admits the game stream.
    /// Keep START on the private owner pipe (never log it), clear the caller's buffer after writing it,
    /// and keep that pipe open. The caller must use the literal LoopbackHost, bounded reads with an
    /// absolute timeout, and stop at ACCEPT's LF without reading ahead into the game protocol.
    /// </summary>
    public sealed class StandardChildHandshake : IDisposable
    {
        public const string LoopbackHost = "127.0.0.1";
        public const string ProtocolMagic = "MTGFABRIC-LOCAL-STANDARD/1";
        public const int MaxFrameBytes = 301; // 300 ASCII bytes plus the terminating LF

        const string ReadyPrefix = "READY LOCAL-STANDARD " + LoopbackHost + ":";
        const string StartPrefix = ProtocolMagic + " START ";
        const string HexAlphabet = "0123456789abcdef";
        const int SessionBytes = 16;
        const int ProofBytes = 32;
        const int MaterialBytes = SessionBytes + 2 * ProofBytes;
        public static int StartRecordLength => StartPrefix.Length + 2 * SessionBytes + 1 + 2 * ProofBytes + 1;

        enum Phase { Start, AwaitReady, Ready, AwaitChallenge, AwaitAccept, Authenticated, Failed, Disposed }

        readonly object gate = new object();
        Phase phase;
        byte[] key;
        string session;
        string clientNonce;
        string serverNonce;
        int port;

        public StandardChildHandshake() : this(FreshMaterial()) { }

        // Takes ownership of one CSPRNG draw split into distinct session ID, key, and client nonce.
        // Keep this constructor private so runtime callers cannot supply predictable material.
        StandardChildHandshake(byte[] material)
        {
            try
            {
                session = ToHex(material.AsSpan(0, SessionBytes));
                clientNonce = ToHex(material.AsSpan(SessionBytes + ProofBytes, ProofBytes));
                key = material.AsSpan(SessionBytes, ProofBytes).ToArray();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(material);
            }
        }

        public bool IsAuthenticated
        {
            get { lock (gate) return phase == Phase.Authenticated; }
        }

        /// <summary>Write exactly one LF-terminated ASCII START record into a caller-owned private buffer.</summary>
        public bool TryWriteStartRecord(Span<byte> destination)
        {
            lock (gate)
            {
                if (phase != Phase.Start || destination.Length != StartRecordLength)
                {
                    // If this is an accidentally reused START buffer, do not leave our key in it.
                    CryptographicOperations.ZeroMemory(destination.Slice(0, Math.Min(destination.Length, StartRecordLength)));
                    return Fail();
                }
                int offset = 0;
                foreach (char c in StartPrefix) destination[offset++] = (byte)c;
                foreach (char c in session) destination[offset++] = (byte)c;
                destination[offset++] = (byte)' ';
                foreach (byte b in key)
                {
                    destination[offset++] = (byte)HexAlphabet[b >> 4];
                    destination[offset++] = (byte)HexAlphabet[b & 15];
                }
                destination[offset] = (byte)'\n';
                phase = Phase.AwaitReady;
                return true;
            }
        }

        /// <summary>Pass only the selected READY stdout line, without its platform line terminator.</summary>
        public bool TryReadReady(string line, out int selectedPort)
        {
            lock (gate)
            {
                selectedPort = 0;
                if (phase != Phase.AwaitReady || line == null || line.Length <= ReadyPrefix.Length
                    || line.Length > ReadyPrefix.Length + 5 || !line.StartsWith(ReadyPrefix, StringComparison.Ordinal)
                    || line[ReadyPrefix.Length] < '1' || line[ReadyPrefix.Length] > '9')
                    return Fail();

                int value = 0;
                for (int i = ReadyPrefix.Length; i < line.Length; i++)
                {
                    char digit = line[i];
                    if (digit < '0' || digit > '9') return Fail();
                    value = value * 10 + digit - '0';
                }
                if (value > 65535) return Fail();
                selectedPort = port = value;
                phase = Phase.Ready;
                return true;
            }
        }

        /// <summary>Create the one canonical LF-terminated HELLO for this launch.</summary>
        public bool TryCreateHello(out string frame)
        {
            lock (gate)
            {
                frame = null;
                if (phase != Phase.Ready) return Fail();
                frame = ProtocolMagic + " HELLO " + session + " " + clientNonce + "\n";
                phase = Phase.AwaitChallenge;
                return true;
            }
        }

        /// <summary>Verify a raw ASCII CHALLENGE including its LF before creating the one client proof.</summary>
        public bool TryCreateClientProof(ReadOnlySpan<byte> challengeFrame, out string frame)
        {
            lock (gate)
            {
                frame = null;
                if (phase != Phase.AwaitChallenge || !TryFields(challengeFrame, 6, out var fields)
                    || fields[0] != ProtocolMagic || fields[1] != "CHALLENGE" || fields[2] != session
                    || fields[3] != clientNonce || !IsLowerHex(fields[4], 2 * ProofBytes))
                    return Fail();

                try
                {
                    if (!ProofMatches("server-challenge", fields[4], fields[5])) return Fail();
                    byte[] digest = Digest("client-proof", fields[4]);
                    try
                    {
                        frame = ProtocolMagic + " PROVE " + session + " " + ToHex(digest) + "\n";
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(digest);
                    }
                    serverNonce = fields[4];
                    phase = Phase.AwaitAccept;
                    return true;
                }
                catch (CryptographicException)
                {
                    return Fail();
                }
            }
        }

        /// <summary>Verify the raw LF-terminated ACCEPT for this exact transcript; clear the launch key.</summary>
        public bool TryVerifyAccept(ReadOnlySpan<byte> acceptFrame)
        {
            lock (gate)
            {
                if (phase != Phase.AwaitAccept || !TryFields(acceptFrame, 4, out var fields)
                    || fields[0] != ProtocolMagic || fields[1] != "ACCEPT" || fields[2] != session)
                    return Fail();

                try
                {
                    if (!ProofMatches("server-accept", serverNonce, fields[3])) return Fail();
                    ClearTranscript();
                    phase = Phase.Authenticated;
                    return true;
                }
                catch (CryptographicException)
                {
                    return Fail();
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                ClearTranscript();
                phase = Phase.Disposed;
            }
        }

        bool Fail()
        {
            ClearTranscript();
            if (phase != Phase.Disposed) phase = Phase.Failed;
            return false;
        }

        void ClearTranscript()
        {
            if (key != null) CryptographicOperations.ZeroMemory(key);
            key = null;
            session = clientNonce = serverNonce = null;
            port = 0;
        }

        byte[] Digest(string role, string nonce)
        {
            string transcript = ProtocolMagic + " " + role + " " + session + " "
                + port.ToString(CultureInfo.InvariantCulture) + " " + clientNonce + " " + nonce + "\n";
            using (var hmac = new HMACSHA256(key))
                return hmac.ComputeHash(Encoding.ASCII.GetBytes(transcript));
        }

        bool ProofMatches(string role, string nonce, string proof)
        {
            if (!IsLowerHex(proof, 2 * ProofBytes)) return false;
            Span<byte> presented = stackalloc byte[ProofBytes];
            for (int i = 0; i < presented.Length; i++)
                presented[i] = (byte)((HexValue(proof[2 * i]) << 4) | HexValue(proof[2 * i + 1]));
            byte[] expected = Digest(role, nonce);
            try
            {
                return CryptographicOperations.FixedTimeEquals(expected, presented);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(expected);
                CryptographicOperations.ZeroMemory(presented);
            }
        }

        static bool TryFields(ReadOnlySpan<byte> frame, int fieldCount, out string[] fields)
        {
            fields = null;
            if (frame.Length < 2 || frame.Length > MaxFrameBytes || frame[frame.Length - 1] != (byte)'\n')
                return false;
            ReadOnlySpan<byte> body = frame.Slice(0, frame.Length - 1);
            foreach (byte character in body)
                if (character < 0x20 || character > 0x7e) return false; // CR, NUL, tabs and non-ASCII are invalid
            fields = Encoding.ASCII.GetString(body).Split(' ');
            return fields.Length == fieldCount;
        }

        static bool IsLowerHex(string text, int length)
        {
            if (text.Length != length) return false;
            foreach (char c in text)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        static int HexValue(char c) => c <= '9' ? c - '0' : c - 'a' + 10;

        static string ToHex(ReadOnlySpan<byte> bytes)
        {
            Span<char> ascii = stackalloc char[2 * bytes.Length];
            for (int i = 0; i < bytes.Length; i++)
            {
                ascii[2 * i] = HexAlphabet[bytes[i] >> 4];
                ascii[2 * i + 1] = HexAlphabet[bytes[i] & 15];
            }
            return new string(ascii);
        }

        static byte[] FreshMaterial()
        {
            var material = new byte[MaterialBytes];
            try
            {
                using (var random = RandomNumberGenerator.Create())
                {
                    int nonzero;
                    do
                    {
                        random.GetBytes(material);
                        nonzero = 0;
                        for (int i = SessionBytes; i < SessionBytes + ProofBytes; i++) nonzero |= material[i];
                    } while (nonzero == 0); // the Java child rejects the all-zero key
                }
                return material;
            }
            catch
            {
                CryptographicOperations.ZeroMemory(material);
                throw;
            }
        }
    }
}
