using NUnit.Framework;

namespace ResortEmpire
{
    public class ResourceTests
    {
        [SetUp]
        public void SetUp()
        {
            UtilConfig.loadConfig();
            UtilConfig.setFastMode(false);
            ResourceValues.loadFromConfig();
        }

        [Test]
        public void TryPurchaseWithEnoughCoins()
        {
            ResourceValues.subtractsCoins(ResourceValues.getCoins());
            ResourceValues.addCoins(1500);
            int cost = UtilConfig.getBuildingUnlockCost("Pool");
            int rvGain = UtilConfig.getBuildingUnlockResortValue("Pool");

            bool result = ResourceValues.TryPurchase(cost, rvGain);

            Assert.IsTrue(result);
            Assert.AreEqual(300, ResourceValues.getCoins());
            Assert.AreEqual(rvGain, ResourceValues.getResortValue());
        }

        [Test]
        public void TryPurchaseWithInsufficientCoins()
        {
            ResourceValues.subtractsCoins(ResourceValues.getCoins());
            ResourceValues.addCoins(500);
            ResourceValues.addResortValue(100);
            int cost = UtilConfig.getBuildingUnlockCost("Pool");
            int rvGain = UtilConfig.getBuildingUnlockResortValue("Pool");

            bool result = ResourceValues.TryPurchase(cost, rvGain);

            Assert.IsFalse(result);
            Assert.AreEqual(500, ResourceValues.getCoins());
            Assert.AreEqual(100, ResourceValues.getResortValue());
        }
        [Test]
        public void ResortValue_NeverDecreases()
        {
            ResourceValues.addResortValue(250);
            ResourceValues.addResortValue(-100);
            ResourceValues.addResortValue(0);

            Assert.AreEqual(250, ResourceValues.getResortValue());
        }
    }
}