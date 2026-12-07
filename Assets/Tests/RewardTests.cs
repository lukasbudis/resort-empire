using NUnit.Framework;

namespace ResortEmpire
{
    public class RewardTests
    {
        [SetUp]
        public void SetUp()
        {
            UtilConfig.loadConfig();
            UtilConfig.setFastMode(false);
        }

        [TestCase(0)]
        [TestCase(25)]
        [TestCase(39)]
        public void BelowFirstThresholdReturnsRatingOneAndMultiplier(int score)
        {
            Assert.AreEqual(1, UtilConfig.getWaveRating(score));
            Assert.AreEqual(0.4f, UtilConfig.getWaveMultiplier(score), 0.0001f);
            Assert.AreEqual(0.4f, UtilConfig.getWaveMultiplierByRating(1), 0.0001f);
        }

        [TestCase(35, 141)]
        [TestCase(40, 141)]
        [TestCase(55, 211)]
        [TestCase(70, 282)] 
        [TestCase(80, 352)]
        [TestCase(90, 422)]
        [TestCase(100, 458)]
        public void Wave1ReturnsExpectedCoins(int score, int expectedCoins)
        {
            var availableNeeds = new[] { "rooms", "drinks", "food" };

            int actualCoins = RewardUtil.getRewardCoins(1, score, availableNeeds);

            Assert.AreEqual(expectedCoins, actualCoins);
        }

        [TestCase(39, 307)] 
        [TestCase(40, 307)]
        [TestCase(55, 461)]
        [TestCase(70, 614)]
        [TestCase(80, 768)] 
        [TestCase(90, 922)]
        [TestCase(100, 998)]
        public void Wave4NoPoolReturnsExpectedCoins(int score, int expectedCoins)
        {
            var availableNeedsWithoutPool = new[] { "rooms", "drinks", "food" };

            int actualCoins = RewardUtil.getRewardCoins(4, score, availableNeedsWithoutPool);

            Assert.AreEqual(expectedCoins, actualCoins);
        }

        [TestCase(0, 80)]
        [TestCase(-1, 80)]
        [TestCase(9, 80)]
        [TestCase(999, 80)]
        public void GetRewardCoinsInvalidWaveId(int invalidWaveId, int validScore)
        {
            int result = RewardUtil.getRewardCoins(invalidWaveId, validScore);
            Assert.AreEqual(0, result);
        }

        [TestCase(1, -1)]
        [TestCase(1, -50)]
        [TestCase(1, 101)]
        [TestCase(1, 200)]
        public void GetRewardCoinsInvalidSatisfactionScore(int validWaveId, int invalidScore)
        {
            int result = RewardUtil.getRewardCoins(validWaveId, invalidScore);
            Assert.AreEqual(0, result);
        }
    }
}
