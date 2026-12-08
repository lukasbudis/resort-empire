using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace ResortEmpire
{
    public class EnergyTests
    {
        [SetUp]
        public void SetUp()
        {
            UtilConfig.loadConfig();
            UtilConfig.setFastMode(false);
            ResourceValues.loadFromConfig();
        }

        [TearDown]
        public void TearDown()
        {
            UtilConfig.setFastMode(false);
        }

        // FR-40: 1★ 0, 2★ 1, 3★ 2, 4★ 3, 5★ 5, Perfect 5.
        [TestCase(0, 0)]
        [TestCase(45, 0)]
        [TestCase(60, 1)]
        [TestCase(75, 2)]
        [TestCase(85, 3)]
        [TestCase(95, 5)]
        [TestCase(100, 5)]
        public void WaveRewardMatchesRatingFromConfig(int satisfaction, int expectedEnergy)
        {
            Assert.AreEqual(expectedEnergy, RewardUtil.getRewardEnergy(satisfaction));
        }

        [TestCase(-1)]
        [TestCase(101)]
        public void InvalidSatisfactionGivesNoEnergy(int satisfaction)
        {
            Assert.AreEqual(0, RewardUtil.getRewardEnergy(satisfaction));
        }

        [Test]
        public void ProjectConfigDefinesEnergySettings()
        {
            Assert.AreEqual(0, UtilConfig.getInitialEnergy());
            Assert.AreEqual(3, UtilConfig.getSpeedUpCost());
            Assert.AreEqual(2f, UtilConfig.getBoostSpeedMultiplier(), 0.0001f);
            Assert.AreEqual(15f, UtilConfig.getBoostDuration(), 0.0001f);
        }

        [Test]
        public void FastModeShortensBoostDuration()
        {
            UtilConfig.setFastMode(true);

            Assert.AreEqual(1.5f, UtilConfig.getBoostDuration(), 0.0001f);
        }

        [Test]
        public void StartingEnergyComesFromConfig()
        {
            Assert.AreEqual(UtilConfig.getInitialEnergy(), ResourceValues.getEnergy());
        }

        [Test]
        public void AddEnergyIncreasesBalanceAndRaisesEvent()
        {
            var changes = new List<int>();
            Action<int> handler = changes.Add;
            ResourceValues.OnEnergyChanged += handler;
            try
            {
                ResourceValues.addEnergy(5);
            }
            finally
            {
                ResourceValues.OnEnergyChanged -= handler;
            }

            Assert.AreEqual(5, ResourceValues.getEnergy());
            CollectionAssert.AreEqual(new[] { 5 }, changes);
        }

        [TestCase(0)]
        [TestCase(-3)]
        public void AddEnergyIgnoresZeroAndNegative(int amount)
        {
            ResourceValues.addEnergy(4);

            ResourceValues.addEnergy(amount);

            Assert.AreEqual(4, ResourceValues.getEnergy());
        }

        [Test]
        public void EnergyHasNoCap()
        {
            ResourceValues.addEnergy(1000);
            ResourceValues.addEnergy(1000);

            Assert.AreEqual(2000, ResourceValues.getEnergy());
        }

        [Test]
        public void SubtractEnergyWithEnoughEnergy()
        {
            ResourceValues.addEnergy(5);
            int cost = UtilConfig.getSpeedUpCost();
            var changes = new List<int>();
            Action<int> handler = changes.Add;
            ResourceValues.OnEnergyChanged += handler;
            bool result;
            try
            {
                result = ResourceValues.subtractsEnergy(cost);
            }
            finally
            {
                ResourceValues.OnEnergyChanged -= handler;
            }

            Assert.IsTrue(result);
            Assert.AreEqual(2, ResourceValues.getEnergy());
            CollectionAssert.AreEqual(new[] { 2 }, changes);
        }

        [Test]
        public void SubtractEnergyWithExactAmountLeavesZero()
        {
            ResourceValues.addEnergy(3);

            Assert.IsTrue(ResourceValues.canSubtractsEnergy(3));
            Assert.IsTrue(ResourceValues.subtractsEnergy(3));
            Assert.AreEqual(0, ResourceValues.getEnergy());
        }

        [Test]
        public void SubtractEnergyWithInsufficientEnergyFails()
        {
            ResourceValues.addEnergy(2);
            int cost = UtilConfig.getSpeedUpCost();
            var changes = new List<int>();
            Action<int> handler = changes.Add;
            ResourceValues.OnEnergyChanged += handler;
            bool result;
            try
            {
                result = ResourceValues.subtractsEnergy(cost);
            }
            finally
            {
                ResourceValues.OnEnergyChanged -= handler;
            }

            Assert.IsFalse(ResourceValues.canSubtractsEnergy(cost));
            Assert.IsFalse(result);
            Assert.AreEqual(2, ResourceValues.getEnergy());
            Assert.AreEqual(0, changes.Count);
        }

        [Test]
        public void SubtractNegativeEnergyIsRejected()
        {
            ResourceValues.addEnergy(2);

            Assert.IsFalse(ResourceValues.canSubtractsEnergy(-1));
            Assert.IsFalse(ResourceValues.subtractsEnergy(-1));
            Assert.AreEqual(2, ResourceValues.getEnergy());
        }

        [Test]
        public void ConfigWithoutEnergySectionUsesDefaults()
        {
            string json = "{\"workerConfig\":{\"unstaffedPerformanceMultiplier\":0.33}," +
                "\"needStateConfig\":{\"bottleneckThreshold\":4},\"resourceConfig\":{}}";

            var config = UtilConfig.ParseConfig(json);

            Assert.AreEqual(0, config.energy_settings.initial_energy);
            Assert.AreEqual(3, config.energy_settings.speed_up_cost);
            Assert.AreEqual(2f, config.energy_settings.boost_speed_multiplier, 0.0001f);
            Assert.AreEqual(15f, config.energy_settings.boost_duration, 0.0001f);
        }

        [TestCase("{\"speed_up_cost\":-1}", "speed_up_cost")]
        [TestCase("{\"initial_energy\":-1}", "initial_energy")]
        [TestCase("{\"boost_speed_multiplier\":0.5}", "boost_speed_multiplier")]
        [TestCase("{\"boost_duration\":0}", "boost_duration")]
        public void InvalidEnergySettingsAreRejected(string energySection, string expectedParam)
        {
            string json = "{\"workerConfig\":{\"unstaffedPerformanceMultiplier\":0.33}," +
                "\"needStateConfig\":{\"bottleneckThreshold\":4},\"resourceConfig\":{}," +
                "\"energy_settings\":" + energySection + "}";

            var error = Assert.Throws<ArgumentOutOfRangeException>(() => UtilConfig.ParseConfig(json));
            Assert.AreEqual(expectedParam, error.ParamName);
        }

        [Test]
        public void NegativeWaveRewardIsRejected()
        {
            string json = "{\"workerConfig\":{\"unstaffedPerformanceMultiplier\":0.33}," +
                "\"needStateConfig\":{\"bottleneckThreshold\":4},\"resourceConfig\":{}," +
                "\"energy_settings\":{\"wave_rewards\":[{\"rating\":1,\"energy\":-2}]}}";

            Assert.Throws<ArgumentException>(() => UtilConfig.ParseConfig(json));
        }
    }
}
