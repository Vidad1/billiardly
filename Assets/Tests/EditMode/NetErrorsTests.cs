using NUnit.Framework;
using PocketHex.Net;
using Unity.Services.Core;
using Unity.Services.Multiplayer;

namespace PocketHex.Tests
{
    /// <summary>Online errors are turned into messages a player can act on (wait, check the code, check the internet).</summary>
    public class NetErrorsTests
    {
        [Test]
        public void FreeTierRefusal_AsksToWaitForOthers()
        {
            Assert.AreEqual(NetFailure.ServiceLimit, NetErrors.Classify(new RequestFailedException(15403, "Forbidden"), false)); // Relay
            Assert.AreEqual(NetFailure.ServiceLimit, NetErrors.Classify(new RequestFailedException(16403, "Forbidden"), true)); // Lobby
            Assert.AreEqual(NetFailure.ServiceLimit, NetErrors.Classify(new RequestFailedException(CommonErrorCodes.ProjectPolicyAccessDenied, "denied"), false));
            Assert.AreEqual(NetFailure.ServiceLimit, NetErrors.Classify(new System.Exception("Allocation quota exceeded"), false));
            StringAssert.Contains("Wait until other players finish", NetErrors.Message(NetFailure.ServiceLimit, false));
        }

        [Test]
        public void WrappedServiceErrors_AreFoundInsideTheChain()
        {
            var inner = new RequestFailedException(15429, "Too Many Requests");
            var wrapped = new SessionException("create failed", SessionError.Unknown, inner);
            Assert.AreEqual(NetFailure.ServersBusy, NetErrors.Classify(wrapped, false));
            Assert.AreEqual(NetFailure.ServersBusy, NetErrors.Classify(new System.AggregateException(inner), false));
            Assert.AreEqual(NetFailure.ServiceLimit, NetErrors.Classify(new SessionException("no", SessionError.Forbidden, null), false));
        }

        [Test]
        public void JoinErrors_RoomNotFoundOrFull()
        {
            Assert.AreEqual(NetFailure.RoomNotFound, NetErrors.Classify(new SessionException("x", SessionError.SessionNotFound, null), true));
            Assert.AreEqual(NetFailure.RoomNotFound, NetErrors.Classify(new RequestFailedException(16404, "not found"), true));
            Assert.AreEqual(NetFailure.RoomNotFound, NetErrors.Classify(new RequestFailedException(15009, "join code"), true));
            Assert.AreEqual(NetFailure.RoomFull, NetErrors.Classify(new RequestFailedException(16004, "lobby full"), true));
            Assert.AreEqual(NetFailure.NoInternet, NetErrors.Classify(new RequestFailedException(CommonErrorCodes.TransportError, "x"), true));
            Assert.AreEqual(NetFailure.Unknown, NetErrors.Classify(new System.Exception("something odd"), false));
        }

        [Test]
        public void EveryMessage_IsTranslatedIntoEveryLanguage()
        {
            var rows = new System.Collections.Generic.Dictionary<string, string[]>();
            foreach (string line in System.IO.File.ReadAllLines("Assets/Resources/Localization/strings.txt"))
            {
                var cells = line.Split('\t');
                if (cells.Length > 1 && !line.StartsWith("#")) rows[cells[0]] = cells;
            }

            foreach (NetFailure kind in System.Enum.GetValues(typeof(NetFailure)))
            foreach (bool joining in new[] { false, true })
            {
                string key = NetErrors.Message(kind, joining);
                Assert.IsTrue(rows.TryGetValue(key, out var cells), $"\"{key}\" is missing from strings.txt");
                for (int i = 1; i < rows["en"].Length; i++)
                    Assert.IsFalse(string.IsNullOrWhiteSpace(cells[i]), $"\"{key}\" has no {rows["en"][i]} translation");
            }
        }
    }
}
