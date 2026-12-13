using NUnit.Framework;

namespace ResortEmpire
{
    // SCRUM-183: pure rules behind the UI fixes on S9, S5 and S2.
    public class UiFixesPresenterTests
    {
        [TestCase(1200, 0, 1200)]
        [TestCase(1200, 1199, 1)]
        [TestCase(1200, 1200, 0)]
        [TestCase(1200, 5000, 0)]
        public void MissingCoinsAreNeverNegative(int cost, int coins, int expected)
        {
            Assert.AreEqual(expected, MissingCoinsText.GetMissing(cost, coins));
        }

        [Test]
        public void MissingCoinsTextIsShortAndEmptyWhenNothingIsMissing()
        {
            Assert.AreEqual("Missing: 400 Coins", MissingCoinsText.Format(400));
            Assert.AreEqual(string.Empty, MissingCoinsText.Format(0));
            Assert.AreEqual(string.Empty, MissingCoinsText.Format(-5));
            Assert.AreEqual("Missing: 3 Coins", MissingCoinsText.Format(3, null));
        }

        [Test]
        public void AreaPurchaseNeedsEnoughCoins()
        {
            AreaPurchaseScreenData shortOfCoins = AreaPurchasePresenter.Build(1200, 800, awaitingWave: true);
            Assert.IsFalse(shortOfCoins.CanConfirm);
            Assert.AreEqual(400, shortOfCoins.MissingCoins);
            Assert.AreEqual(1200, shortOfCoins.Cost);

            AreaPurchaseScreenData exact = AreaPurchasePresenter.Build(1200, 1200, awaitingWave: true);
            Assert.IsTrue(exact.CanConfirm);
            Assert.AreEqual(0, exact.MissingCoins);
        }

        [Test]
        public void AreaPurchaseIsNotPossibleDuringAWave()
        {
            AreaPurchaseScreenData data = AreaPurchasePresenter.Build(1200, 5000, awaitingWave: false);
            Assert.IsFalse(data.CanConfirm);
            Assert.AreEqual(0, data.MissingCoins);
        }

        [Test]
        public void AreaPurchaseRejectsNegativeCost()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => AreaPurchasePresenter.Build(-1, 0, true));
        }

        [Test]
        public void HeaderAnnouncesThatAllGuestsArrived()
        {
            Assert.AreEqual("WAVE 3 IN PROGRESS", NeedsPanelPresenter.FormatHeader(3, allGuestsArrived: false));
            Assert.AreEqual("WAVE 3: ALL GUESTS ARRIVED", NeedsPanelPresenter.FormatHeader(3, allGuestsArrived: true));
            Assert.AreEqual("W2 done", NeedsPanelPresenter.FormatHeader(2, true, "W{0} running", "W{0} done"));
            Assert.AreEqual("WAVE 2: ALL GUESTS ARRIVED", NeedsPanelPresenter.FormatHeader(2, true, "W{0}", ""));
        }
    }
}
