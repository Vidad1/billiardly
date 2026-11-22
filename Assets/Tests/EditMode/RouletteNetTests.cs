using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Gameplay;

namespace PocketHex.Tests
{
    /// <summary>Рулетка в сети: вращение упаковывается в одно число и распаковывается без потерь.</summary>
    public class RouletteNetTests
    {
        [TestCase(RouletteColor.Red, 32, 10)]
        [TestCase(RouletteColor.Black, 0, 999_990)]
        [TestCase(RouletteColor.Green, 36, 16_777_215)]
        public void PackSpin_RoundTrip(RouletteColor color, int number, int amount)
        {
            var (c, n, a) = RouletteMachine.UnpackSpin(RouletteMachine.PackSpin(color, number, amount));
            Assert.AreEqual(color, c);
            Assert.AreEqual(number, n);
            Assert.AreEqual(amount, a);
        }

        [Test]
        public void PackSpin_HugeBet_Clamped()
        {
            var (_, _, a) = RouletteMachine.UnpackSpin(RouletteMachine.PackSpin(RouletteColor.Red, 5, 50_000_000));
            Assert.AreEqual(16_777_215, a, "ставка больше 16.7 млн показывается как максимум");
        }
    }
}
