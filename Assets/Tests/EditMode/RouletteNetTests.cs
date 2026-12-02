using NUnit.Framework;
using PocketHex.Core;
using PocketHex.Gameplay;

namespace PocketHex.Tests
{
    /// <summary>Online roulette: a spin is packed into a single number and unpacked without loss.</summary>
    public class RouletteNetTests
    {
        [TestCase(RouletteColor.Red, 32, 10)]
        [TestCase(RouletteColor.Black, 0, 999_990)]
        [TestCase(RouletteColor.Green, 36, 8_388_607)]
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
            Assert.AreEqual(8_388_607, a, "a bet above 8.3 million shows as the maximum");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PackSpin_JoinFlag(bool joins)
        {
            int packed = RouletteMachine.PackSpin(RouletteColor.Black, 36, 8_388_607, joins);
            Assert.AreEqual(joins, RouletteMachine.Joins(packed));
            var (c, n, a) = RouletteMachine.UnpackSpin(packed);
            Assert.AreEqual(RouletteColor.Black, c);
            Assert.AreEqual(36, n);
            Assert.AreEqual(8_388_607, a);
        }

        [Test]
        public void Combine_OrderDoesNotMatter()
        {
            for (int a = 0; a <= 36; a++)
                for (int b = 0; b <= 36; b++)
                {
                    int ab = RouletteMachine.Combine(a, b);
                    Assert.AreEqual(ab, RouletteMachine.Combine(b, a));
                    Assert.That(ab, Is.InRange(0, 36));
                }
        }
    }
}
