using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // Chapter 3 without graphics (SCRUM-171), on SimulationRunner with config.json as in the game.
    // The numbers are read from config.json, so the scenarios follow balancing changes:
    // - an area that is unlocked but not bought stays out of the next wave and its forecast (WR9),
    // - buying it through TryBuyArea costs its price, adds Resort Value and brings the building,
    //   its Worker and its need into the next wave and its forecast (AC7a, AC7b),
    // - an upgrade after a wave with a bottleneck adds seats at once, costs its price, adds
    //   Resort Value and shortens the next wave (FR-23 to FR-26).
    public class ResortGrowthScenarioTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int MaxStepsPerWave = 100000;

        // Needs of the buildings the game starts with: Reception, Restaurant and Beach Bar.
        private static readonly NeedType[] StartingNeeds = { NeedType.Rooms, NeedType.Food, NeedType.Drinks };

        private readonly List<GameObject> owners = new List<GameObject>();
        private int originalCoins;
        private int originalResortValue;
        private int originalEnergy;

        [SetUp]
        public void RememberResources()
        {
            originalCoins = ResourceValues.getCoins();
            originalResortValue = ResourceValues.getResortValue();
            originalEnergy = ResourceValues.getEnergy();
        }

        [TearDown]
        public void Restore()
        {
            foreach (GameObject owner in owners)
                Object.DestroyImmediate(owner);
            owners.Clear();

            // SimulationRunner.Awake reloads Coins, Resort Value and Energy from config.json.
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
            ResourceValues.addEnergy(originalEnergy);
        }

        [TestCase("Pool", NeedType.Relax)]
        [TestCase("Bungalows", NeedType.OceanView)]
        public void UnlockedAreaThatIsNotBoughtStaysOutOfTheNextWave(string buildingId, NeedType need)
        {
            SimulationRunner runner = PlayUntilUnlocked(buildingId, need, out int nextWaveId);

            WaveForecast forecast = runner.GetNextWaveForecast();
            Assert.AreEqual(nextWaveId, forecast.WaveId);
            Assert.IsFalse(forecast.Rows.Any(row => row.Need == need),
                $"{need} of {buildingId}, which is not bought, is in the forecast of wave {nextWaveId}.");

            PlayWave(runner);

            Assert.AreEqual(Units(nextWaveId, StartingNeeds), runner.LastWaveResult.TotalUnits,
                $"Wave {nextWaveId} should have only the units of the starting buildings.");
            Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState(buildingId), "A wave does not buy the area.");
        }

        // AC7a (Pool) and AC7b (Bungalows). It is also the control for the test above: once the area
        // is bought, the same probes find its need.
        [TestCase("Pool", NeedType.Relax)]
        [TestCase("Bungalows", NeedType.OceanView)]
        public void BuyingAnAreaPaysItsPriceAndAddsBuildingWorkerAndNeed(string buildingId, NeedType need)
        {
            SimulationRunner runner = PlayUntilUnlocked(buildingId, need, out int nextWaveId);
            int cost = UtilConfig.getBuildingUnlockCost(buildingId);
            int resortValueGain = UtilConfig.getBuildingUnlockResortValue(buildingId);
            Assert.Greater(cost, 0, $"config.json has no price for {buildingId}.");

            ResourceValues.addCoins(cost - 1 - ResourceValues.getCoins());
            Assert.IsFalse(runner.TryBuyArea(buildingId), "One Coin short.");
            Assert.AreEqual(cost - 1, ResourceValues.getCoins());
            Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState(buildingId));

            ResourceValues.addCoins(1);
            int resortValue = ResourceValues.getResortValue();
            var purchased = new List<string>();
            runner.BuildingPurchased += purchased.Add;

            Assert.IsTrue(runner.TryBuyArea(buildingId));

            Assert.AreEqual(0, ResourceValues.getCoins(), "The area costs exactly its price.");
            Assert.AreEqual(resortValue + resortValueGain, ResourceValues.getResortValue());
            Assert.AreEqual(AreaState.Purchased, runner.GetAreaState(buildingId));
            CollectionAssert.AreEqual(new[] { buildingId }, purchased);
            Assert.IsTrue(runner.HasWorker(buildingId), $"{buildingId} should come with its own Worker (FR-12).");
            ResourceValues.addCoins(cost);
            Assert.IsFalse(runner.TryBuyArea(buildingId), "An area is bought only once.");
            Assert.AreEqual(cost, ResourceValues.getCoins());

            List<WaveForecastRow> rows = runner.GetNextWaveForecast().Rows.Where(row => row.Need == need).ToList();
            Assert.AreEqual(1, rows.Count, $"{need} is missing in the forecast of wave {nextWaveId}.");
            Assert.AreEqual(Units(nextWaveId, need), rows[0].Volume);

            PlayWave(runner);

            Assert.AreEqual(Units(nextWaveId, StartingNeeds.Append(need).ToArray()), runner.LastWaveResult.TotalUnits);
        }

        [Test]
        public void AreaCannotBeBoughtWhileLockedOrDuringAWave()
        {
            SimulationRunner runner = CreateRunner();
            ResourceValues.addCoins(100000);
            int coins = ResourceValues.getCoins();

            Assert.IsFalse(runner.TryBuyArea("Pool"), "Pool is locked until its unlock wave.");
            Assert.AreEqual(coins, ResourceValues.getCoins());

            int unlockWave = UtilConfig.getBuildingUnlockWave("Pool");
            for (int wave = 1; wave <= unlockWave; wave++)
                PlayWave(runner);
            Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState("Pool"));

            Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState);
            coins = ResourceValues.getCoins();
            Assert.IsFalse(runner.TryBuyArea("Pool"), "An area is bought only between waves (FR-30).");

            Assert.AreEqual(coins, ResourceValues.getCoins());
            Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState("Pool"));
        }

        [Test]
        public void UpgradeAfterBottleneckAddsSeatsAtOnceAndShortensTheNextWave()
        {
            SimulationRunner withoutUpgrade = CreateRunner();
            PlayWave(withoutUpgrade);
            PlayWave(withoutUpgrade);
            int stepsWithoutUpgrade = PlayWave(withoutUpgrade);

            SimulationRunner runner = CreateRunner();
            PlayWave(runner);
            PlayWave(runner);

            // What S5 offers after wave 2 (FR-25).
            BuildingUpgradeSuggestion suggestion = runner.GetUpgradeSuggestion();
            Assert.IsNotNull(suggestion, "Wave 2 should end with a bottleneck and an upgrade suggestion.");
            string buildingId = suggestion.BuildingId;
            Assert.IsTrue(runner.TryGetBuildingSeats(buildingId, out int level, out int seats));
            Assert.AreEqual(suggestion.CurrentCapacity, seats);

            int cost = UtilConfig.getBuildingUpgradeCost(buildingId, level + 1);
            int resortValueGain = UtilConfig.getBuildingUpgradeResortValue(buildingId, level + 1);
            Assert.Greater(cost, 0, $"config.json has no price for level {level + 1} of {buildingId}.");
            ResourceValues.addCoins(cost - ResourceValues.getCoins());
            int resortValue = ResourceValues.getResortValue();
            var seatChanges = new List<int>();
            runner.BuildingCapacityChanged += (id, capacity) =>
            {
                if (id == buildingId)
                    seatChanges.Add(capacity);
            };

            Assert.IsTrue(runner.TryUpgradeBuilding(buildingId));

            // The seats change at once, before the next wave, and the map label is told (FR-27).
            Assert.IsTrue(runner.TryGetBuildingSeats(buildingId, out int levelAfter, out int seatsAfter));
            Assert.AreEqual(level + 1, levelAfter);
            Assert.AreEqual(suggestion.TargetCapacity, seatsAfter);
            Assert.Greater(seatsAfter, seats);
            CollectionAssert.AreEqual(new[] { seatsAfter }, seatChanges);
            Assert.AreEqual(0, ResourceValues.getCoins(), "The upgrade costs exactly its price.");
            Assert.AreEqual(resortValue + resortValueGain, ResourceValues.getResortValue());

            int steps = PlayWave(runner);

            Assert.Less(steps, stepsWithoutUpgrade, "More seats should shorten wave 3.");
        }

        private SimulationRunner CreateRunner()
        {
            var owner = new GameObject("ResortGrowthScenarioRunner");
            owners.Add(owner);
            var runner = owner.AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);
            Assert.IsNotNull(runner.WorkerAssignments, "SimulationRunner did not start from config.json.");
            return runner;
        }

        // Plays waves up to the unlock wave of the area in config.json (3 for Pool, 6 for Bungalows).
        private SimulationRunner PlayUntilUnlocked(string buildingId, NeedType need, out int nextWaveId)
        {
            // SimulationRunner.Awake loads config.json, so the runner comes first.
            SimulationRunner runner = CreateRunner();
            int unlockWave = UtilConfig.getBuildingUnlockWave(buildingId);
            Assert.Greater(unlockWave, 0, $"{buildingId} has no unlock wave in config.json.");
            nextWaveId = UtilConfig.getWaveByIndex(unlockWave).wave_id;
            Assert.Greater(Units(nextWaveId, need), 0,
                $"Wave {nextWaveId} in config.json does not ask for {need}, so it cannot show WR9.");

            var unlocked = new List<string>();
            runner.AreaUnlocked += unlocked.Add;

            for (int wave = 1; wave <= unlockWave; wave++)
            {
                Assert.AreEqual(AreaState.Locked, runner.GetAreaState(buildingId), $"{buildingId} before wave {wave}.");
                PlayWave(runner);
            }

            Assert.AreEqual(AreaState.Unlocked, runner.GetAreaState(buildingId));
            CollectionAssert.Contains(unlocked, buildingId);
            return runner;
        }

        // Plays the next wave to its end in steps of 0.1 s, as SimulationRunner.Update does.
        // As on S4, the reward of the previous wave is claimed first (SCRUM-184).
        private static int PlayWave(SimulationRunner runner)
        {
            var cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);
            if (runner.HasUnclaimedWaveRewards)
                Assert.IsTrue(runner.ClaimWaveRewards());
            runner.StartNextWave();
            Assert.AreEqual(GameState.WaveInProgress, runner.CurrentState, "The wave did not start.");

            int steps = 0;
            while (runner.CurrentState == GameState.WaveInProgress)
            {
                if (steps++ >= MaxStepsPerWave)
                    Assert.Fail($"Wave {runner.ActiveWaveId} did not end.");
                cycle.UpdateStep();
            }
            return steps;
        }

        private static int Units(int waveId, params NeedType[] needs)
        {
            NeedsConfig wave = UtilConfig.getWaveById(waveId).needs;
            int units = 0;
            foreach (NeedType need in needs)
            {
                switch (need)
                {
                    case NeedType.Rooms: units += wave.rooms; break;
                    case NeedType.Food: units += wave.food; break;
                    case NeedType.Drinks: units += wave.drinks; break;
                    case NeedType.Relax: units += wave.relax; break;
                    case NeedType.OceanView: units += wave.ocean_view; break;
                }
            }
            return units;
        }
    }
}
