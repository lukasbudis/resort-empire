using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // SCRUM-165: SimulationRunner.TryUpgradeBuilding and the data for S5 (FR-24, FR-25).
    public class TryUpgradeBuildingTests
    {
        private GameObject owner;
        private SimulationRunner runner;
        private int originalCoins;
        private int originalResortValue;

        [SetUp]
        public void CreateRunner()
        {
            originalCoins = ResourceValues.getCoins();
            originalResortValue = ResourceValues.getResortValue();
            owner = new GameObject("TryUpgradeBuildingTest");
            runner = owner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(runner, null);
        }

        [TearDown]
        public void RestoreResources()
        {
            Object.DestroyImmediate(owner);
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
        }

        [Test]
        public void UpgradeTakesThePriceAddsResortValueAndSeatsImmediately()
        {
            int coins = ResourceValues.getCoins();
            int resortValue = ResourceValues.getResortValue();
            Assert.IsTrue(runner.TryGetBuildingSeats("Reception", out int level, out int seats));
            Assert.IsTrue(runner.TryGetUpgradePrice("Reception", out int cost, out int gain));
            Assert.AreEqual(UtilConfig.getBuildingUpgradeCost("Reception", level + 1), cost);
            Assert.AreEqual(UtilConfig.getBuildingUpgradeResortValue("Reception", level + 1), gain);
            Assert.Greater(cost, 0);
            Assert.Greater(gain, 0);
            Assert.GreaterOrEqual(coins, cost, "The starting Coins must pay for the first upgrade.");
            var events = new List<(string buildingId, int capacity)>();
            runner.BuildingCapacityChanged += (id, capacity) => events.Add((id, capacity));

            Assert.IsTrue(runner.TryUpgradeBuilding("Reception"));

            Assert.AreEqual(coins - cost, ResourceValues.getCoins());
            Assert.AreEqual(resortValue + gain, ResourceValues.getResortValue());
            Assert.IsTrue(runner.TryGetBuildingSeats("Reception", out int newLevel, out int newSeats));
            Assert.AreEqual(level + 1, newLevel);
            Assert.Greater(newSeats, seats);
            CollectionAssert.AreEqual(new[] { ("Reception", newSeats) }, events);

            Assert.IsTrue(runner.TryGetBuildingSeats("Restaurant", out int restaurantLevel, out _));
            Assert.AreEqual(level, restaurantLevel, "Only the selected building is upgraded.");
        }

        [Test]
        public void WithoutEnoughCoinsNothingChanges()
        {
            Assert.IsTrue(runner.TryGetUpgradePrice("Restaurant", out int cost, out _));
            ResourceValues.addCoins(cost - 1 - ResourceValues.getCoins());
            int resortValue = ResourceValues.getResortValue();
            Assert.IsTrue(runner.TryGetBuildingSeats("Restaurant", out int level, out int seats));

            Assert.IsFalse(runner.TryUpgradeBuilding("Restaurant"));

            Assert.AreEqual(cost - 1, ResourceValues.getCoins());
            Assert.AreEqual(resortValue, ResourceValues.getResortValue());
            Assert.IsTrue(runner.TryGetBuildingSeats("Restaurant", out int levelAfter, out int seatsAfter));
            Assert.AreEqual(level, levelAfter);
            Assert.AreEqual(seats, seatsAfter);

            ResourceValues.addCoins(1);
            Assert.IsTrue(runner.TryUpgradeBuilding("Restaurant"), "Exactly the price is enough.");
            Assert.AreEqual(0, ResourceValues.getCoins());
        }

        [Test]
        public void LevelThreeIsTheLastUpgrade()
        {
            ResourceValues.addCoins(10000);
            Assert.IsTrue(runner.TryUpgradeBuilding("BeachBar"));
            Assert.IsTrue(runner.TryUpgradeBuilding("BeachBar"));
            Assert.IsTrue(runner.TryGetBuildingSeats("BeachBar", out int level, out int seats));
            Assert.AreEqual(3, level);
            int coins = ResourceValues.getCoins();
            int resortValue = ResourceValues.getResortValue();

            Assert.IsFalse(runner.TryGetUpgradePrice("BeachBar", out _, out _));
            Assert.IsFalse(runner.TryUpgradeBuilding("BeachBar"));

            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.AreEqual(resortValue, ResourceValues.getResortValue());
            Assert.IsTrue(runner.TryGetBuildingSeats("BeachBar", out int levelAfter, out int seatsAfter));
            Assert.AreEqual(3, levelAfter);
            Assert.AreEqual(seats, seatsAfter);
        }

        [Test]
        public void DuringTheWaveNothingIsUpgradedOrPaid()
        {
            ResourceValues.addCoins(10000);
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            int coins = ResourceValues.getCoins();
            int resortValue = ResourceValues.getResortValue();
            Assert.IsTrue(runner.TryGetBuildingSeats("Reception", out int level, out int seats));

            Assert.IsFalse(runner.TryUpgradeBuilding("Reception"));

            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.AreEqual(resortValue, ResourceValues.getResortValue());
            Assert.IsTrue(runner.TryGetBuildingSeats("Reception", out int levelAfter, out int seatsAfter));
            Assert.AreEqual(level, levelAfter);
            Assert.AreEqual(seats, seatsAfter);
        }

        [Test]
        public void LockedUnknownOrMissingBuildingIsNotUpgraded()
        {
            ResourceValues.addCoins(10000);
            int coins = ResourceValues.getCoins();
            int resortValue = ResourceValues.getResortValue();

            Assert.IsFalse(runner.TryUpgradeBuilding("Pool"), "Pool is not purchased yet.");
            Assert.IsFalse(runner.TryUpgradeBuilding("Unknown"));
            Assert.IsFalse(runner.TryUpgradeBuilding(null));
            Assert.IsFalse(runner.TryGetUpgradePrice("Pool", out _, out _));

            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.AreEqual(resortValue, ResourceValues.getResortValue());
        }

        [Test]
        public void PriceIsTheNextLevelFromConfig()
        {
            // Build document §4.8: Lv1 -> Lv2 for 500, Lv2 -> Lv3 for 1200; Resort Value gains from SCRUM-158.
            Assert.IsTrue(runner.TryGetUpgradePrice("Reception", out int cost, out int gain));
            Assert.AreEqual(500, cost);
            Assert.AreEqual(100, gain);
            ResourceValues.addCoins(10000);
            Assert.IsTrue(runner.TryUpgradeBuilding("Reception"));
            Assert.IsTrue(runner.TryGetUpgradePrice("Reception", out cost, out gain));
            Assert.AreEqual(1200, cost);
            Assert.AreEqual(250, gain);

            Assert.IsTrue(runner.TryGetBuildingNeed("Reception", out NeedType need));
            Assert.AreEqual(NeedType.Rooms, need);
            Assert.IsFalse(runner.TryGetBuildingNeed("Pool", out _));
        }

        [TestCase(499, false, 1)]
        [TestCase(500, true, 0)]
        [TestCase(10000, true, 0)]
        public void S5AllowsUpgradeNowOnlyWithEnoughCoins(int coins, bool canConfirm, int missingCoins)
        {
            UpgradeSuggestionScreenData data = UpgradeSuggestionPresenter.Build(
                SuggestionForRestaurant(), NeedType.Food, 500, 100, coins, awaitingWave: true);

            Assert.AreEqual(canConfirm, data.CanConfirm);
            Assert.AreEqual(missingCoins, data.MissingCoins);
            Assert.AreEqual("Restaurant", data.BuildingId);
            Assert.AreEqual("Food", data.NeedTitle);
            Assert.AreEqual(1, data.CurrentLevel);
            Assert.AreEqual(2, data.TargetLevel);
            Assert.AreEqual(2, data.CurrentCapacity);
            Assert.AreEqual(4, data.TargetCapacity);
            Assert.AreEqual(500, data.Cost);
            Assert.AreEqual(100, data.ResortValueGain);
        }

        [Test]
        public void S5DisablesUpgradeNowOutsideAwaitingWave()
        {
            UpgradeSuggestionScreenData data = UpgradeSuggestionPresenter.Build(
                SuggestionForRestaurant(), NeedType.Food, 500, 100, 10000, awaitingWave: false);

            Assert.IsFalse(data.CanConfirm);
            Assert.AreEqual(0, data.MissingCoins);
        }

        [TestCase(NeedType.Rooms, "Rooms")]
        [TestCase(NeedType.Food, "Food")]
        [TestCase(NeedType.Drinks, "Drinks")]
        [TestCase(NeedType.Relax, "Relax")]
        [TestCase(NeedType.OceanView, "Ocean View")]
        public void S5UsesTheNeedTitlesOfS2(NeedType need, string title)
        {
            Assert.AreEqual(title, UpgradeSuggestionPresenter.GetNeedTitle(need));
        }

        [Test]
        public void S5RejectsMissingSuggestionOrNegativePrice()
        {
            BuildingUpgradeSuggestion suggestion = SuggestionForRestaurant();
            Assert.Throws<ArgumentNullException>(() =>
                UpgradeSuggestionPresenter.Build(null, NeedType.Food, 500, 100, 500, true));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                UpgradeSuggestionPresenter.Build(suggestion, NeedType.Food, -1, 100, 500, true));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                UpgradeSuggestionPresenter.Build(suggestion, NeedType.Food, 500, -1, 500, true));
        }

        // A real suggestion after a wave with a Food bottleneck, as in BuildingUpgradeSuggestionTests.
        private static BuildingUpgradeSuggestion SuggestionForRestaurant()
        {
            var levels = new[]
            {
                new LevelConfig { level = 1, capacity = 2 },
                new LevelConfig { level = 2, capacity = 4 },
                new LevelConfig { level = 3, capacity = 8 }
            };
            var simulation = new GameSimulation(bottleneckThreshold: 0);
            simulation.RegisterBuildingService(NeedType.Food, new BuildingService(levels, 1, 2f));
            var buildings = new Dictionary<string, NeedType> { { "Restaurant", NeedType.Food } };
            var wave = new WavesConfig { wave_id = 1, needs = new NeedsConfig { food = 20 } };
            var cycle = new GameCycle(simulation, new[] { wave, wave }, 2f,
                buildings, new HashSet<string>(buildings.Keys));

            cycle.StartNextWave();
            for (int ticks = 0; ticks < 2000 && cycle.CurrentState == GameState.WaveInProgress; ticks++)
                cycle.UpdateStep();

            BuildingUpgradeSuggestion suggestion = cycle.GetUpgradeSuggestion();
            Assert.NotNull(suggestion);
            return suggestion;
        }
    }
}
