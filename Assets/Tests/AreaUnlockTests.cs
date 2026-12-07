using System.Collections.Generic;
using NUnit.Framework;

namespace ResortEmpire
{
    public class AreaUnlockTests
    {
        private GameSimulation simulation;
        private GameCycle cycle;
        private List<string> unlockedNotifications;

        [SetUp]
        public void SetUp()
        {
            UtilConfig.loadConfig();
            UtilConfig.setFastMode(false);
            MainConfig config = UtilConfig.getConfig();

            simulation = new GameSimulation(config.needStateConfig.bottleneckThreshold);
            var buildingNeeds = new Dictionary<string, NeedType>();
            var availableBuildings = new HashSet<string> { "Reception", "Restaurant", "BeachBar" };

            foreach (var b in config.buildings)
            {
                NeedType need = b.need switch
                {
                    "rooms" => NeedType.Rooms,
                    "food" => NeedType.Food,
                    "drinks" => NeedType.Drinks,
                    "relax" => NeedType.Relax,
                    "ocean_view" => NeedType.OceanView,
                    _ => default
                };
                buildingNeeds[b.id] = need;

                var service = new BuildingService(b.levels, 1, b.service_time, 1f);
                simulation.RegisterBuildingService(need, service);
            }

            var availableNeeds = new Dictionary<string, NeedType>();
            foreach (string id in availableBuildings)
                availableNeeds[id] = buildingNeeds[id];

            simulation.InitializeWorkers(availableNeeds, config.workers, config.workerConfig.unstaffedPerformanceMultiplier);

            cycle = new GameCycle(
                simulation,
                config.wave_settings.waves,
                90f,
                buildingNeeds,
                availableBuildings,
                UtilConfig.getBuildingUnlockWaves());

            unlockedNotifications = new List<string>();
            cycle.AreaUnlocked += id => unlockedNotifications.Add(id);
        }

        private void CompleteWavesUpTo(int targetWaveNumber)
        {
            while (cycle.CurrentWaveNumber < targetWaveNumber)
            {
                cycle.StartNextWave();
                while (cycle.CurrentState == GameState.WaveInProgress)
                {
                    cycle.UpdateStep();
                }
            }
        }

        [Test]
        public void AfterWave2Locked()
        {
            CompleteWavesUpTo(2);

            Assert.AreEqual(AreaState.Locked, cycle.GetAreaState("Pool"));
            Assert.AreEqual(AreaState.Locked, cycle.GetAreaState("Bungalows"));
            Assert.IsEmpty(unlockedNotifications);
        }

        [Test]
        public void AfterWave3LockedAndUnlocked()
        {
            CompleteWavesUpTo(3);

            Assert.AreEqual(AreaState.Unlocked, cycle.GetAreaState("Pool"));
            Assert.AreEqual(AreaOfferState.Open, cycle.GetAreaOfferState("Pool"));
            Assert.AreEqual(AreaState.Locked, cycle.GetAreaState("Bungalows"));
            Assert.AreEqual(1, unlockedNotifications.Count);
            Assert.AreEqual("Pool", unlockedNotifications[0]);
        }

        [Test]
        public void UnlockedAreaUnlocked()
        {
            CompleteWavesUpTo(3);
            Assert.AreEqual(AreaState.Unlocked, cycle.GetAreaState("Pool"));

            cycle.CloseAreaOffer("Pool");
            Assert.AreEqual(AreaOfferState.Closed, cycle.GetAreaOfferState("Pool"));

            CompleteWavesUpTo(5);

            Assert.AreEqual(AreaState.Unlocked, cycle.GetAreaState("Pool"));
            Assert.AreEqual(1, unlockedNotifications.Count);

            bool purchased = cycle.TryAddPurchasedBuilding("Pool");
            Assert.IsTrue(purchased);
            Assert.AreEqual(AreaState.Purchased, cycle.GetAreaState("Pool"));
            Assert.AreEqual(AreaOfferState.None, cycle.GetAreaOfferState("Pool"));
        }

        [Test]
        public void AfterWave6Unlocked()
        {
            CompleteWavesUpTo(6);

            Assert.AreEqual(AreaState.Unlocked, cycle.GetAreaState("Pool"));
            Assert.AreEqual(AreaState.Unlocked, cycle.GetAreaState("Bungalows"));
            Assert.AreEqual(AreaOfferState.Open, cycle.GetAreaOfferState("Bungalows"));
            Assert.Contains("Pool", unlockedNotifications);
            Assert.Contains("Bungalows", unlockedNotifications);
        }

        [Test]
        public void CannotPurchaseLockedAreaBeforeUnlockWave()
        {
            CompleteWavesUpTo(2);

            bool purchased = cycle.TryAddPurchasedBuilding("Pool");

            Assert.IsFalse(purchased);
            Assert.AreEqual(AreaState.Locked, cycle.GetAreaState("Pool"));
        }
    }
}