using System.Collections.Generic;
using NUnit.Framework;

namespace ResortEmpire
{
    public class BuildingUpgradeSuggestionTests
    {
        private GameSimulation simulation;

        private GameCycle CreateCycle(int foodDemand, int drinksDemand, bool initializeWorkers = true)
        {
            var levels = new[]
            {
                new LevelConfig { level = 2, capacity = 4 },
                new LevelConfig { level = 1, capacity = 2 },
                new LevelConfig { level = 3, capacity = 8 }
            };
            simulation = new GameSimulation(bottleneckThreshold: 0);
            simulation.RegisterBuildingService(NeedType.Food, new BuildingService(levels, 1, 2f));
            simulation.RegisterBuildingService(NeedType.Drinks, new BuildingService(levels, 1, 1f));
            var buildings = new Dictionary<string, NeedType>
            {
                { "Restaurant", NeedType.Food }, { "BeachBar", NeedType.Drinks }
            };
            // Both services take the same time after applying the unstaffed multiplier.
            if (initializeWorkers)
                simulation.InitializeWorkers(buildings,
                    new[] { new WorkerInitialState { id = "Worker1", buildingId = "Restaurant" } }, 0.5f);
            var wave = new WavesConfig
            {
                wave_id = 1, needs = new NeedsConfig { food = foodDemand, drinks = drinksDemand }
            };
            var lastWave = new WavesConfig { wave_id = 2, needs = new NeedsConfig { food = 20 } };
            return new GameCycle(simulation, new[] { wave, lastWave }, 2f,
                buildings, new HashSet<string>(buildings.Keys));
        }

        private static void FinishWave(GameCycle cycle)
        {
            for (int ticks = 0; ticks < 2000 && cycle.CurrentState == GameState.WaveInProgress; ticks++)
                cycle.UpdateStep();
            Assert.AreNotEqual(GameState.WaveInProgress, cycle.CurrentState);
        }

        [TestCase(20, 0, NeedType.Food, "Restaurant")]
        [TestCase(0, 20, NeedType.Drinks, "BeachBar")]
        [TestCase(20, 20, NeedType.Drinks, "BeachBar")]
        public void SuggestsTheBuildingFromS4WithItsConfiguredSeats(
            int food, int drinks, NeedType expectedNeed, string expectedBuilding)
        {
            var cycle = CreateCycle(food, drinks);
            cycle.StartNextWave();
            FinishWave(cycle);
            Assert.AreEqual(expectedNeed, simulation.GetWaveSummary().NeedsImprovement);
            var suggestion = cycle.GetUpgradeSuggestion();
            Assert.NotNull(suggestion);
            Assert.AreEqual(expectedBuilding, suggestion.BuildingId);
            Assert.AreEqual(1, suggestion.CurrentLevel);
            Assert.AreEqual(2, suggestion.TargetLevel);
            Assert.AreEqual(2, suggestion.CurrentCapacity);
            Assert.AreEqual(4, suggestion.TargetCapacity);
            Assert.IsTrue(cycle.TryGetBuildingSeats(expectedBuilding, out int level, out int seats));
            Assert.AreEqual(1, level);
            Assert.AreEqual(2, seats);
        }

        [Test]
        public void SuggestsAnAvailableBuildingEvenWithoutWorkerAssignments()
        {
            var cycle = CreateCycle(20, 0, initializeWorkers: false);
            cycle.StartNextWave();
            FinishWave(cycle);
            Assert.IsNull(simulation.WorkerAssignments);
            Assert.AreEqual(NeedType.Food, simulation.GetWaveSummary().NeedsImprovement);
            Assert.AreEqual("Restaurant", cycle.GetUpgradeSuggestion()?.BuildingId);
        }

        [Test]
        public void NoSuggestionWhenTheCompletedWaveHadNoBottleneck()
        {
            var cycle = CreateCycle(1, 1);
            cycle.StartNextWave();
            FinishWave(cycle);
            Assert.IsNull(simulation.GetWaveSummary().NeedsImprovement);
            Assert.IsNull(cycle.GetUpgradeSuggestion());
        }

        [Test]
        public void ReadsLiveLevelsAndDoesNotFallBackToAnotherBottleneckAtLevelThree()
        {
            var cycle = CreateCycle(20, 20);
            cycle.StartNextWave();
            FinishWave(cycle);
            Assert.Greater(simulation.GetWaveSummary().BottleneckTicks[NeedType.Food], 0);
            Assert.IsTrue(cycle.TryIncreaseBuildingCapacity("BeachBar"));
            var suggestion = cycle.GetUpgradeSuggestion();
            Assert.NotNull(suggestion);
            Assert.AreEqual("BeachBar", suggestion.BuildingId);
            Assert.AreEqual(2, suggestion.CurrentLevel);
            Assert.AreEqual(3, suggestion.TargetLevel);
            Assert.AreEqual(4, suggestion.CurrentCapacity);
            Assert.AreEqual(8, suggestion.TargetCapacity);
            Assert.IsTrue(cycle.TryIncreaseBuildingCapacity("BeachBar"));
            Assert.IsNull(cycle.GetUpgradeSuggestion());
        }

        [Test]
        public void SuggestionIsOnlyAvailableBetweenCompletedAndUpcomingWaves()
        {
            var cycle = CreateCycle(20, 0);
            Assert.IsNull(cycle.GetUpgradeSuggestion());
            cycle.StartNextWave();
            FinishWave(cycle);
            Assert.NotNull(cycle.GetUpgradeSuggestion());
            cycle.StartNextWave();
            Assert.IsNull(cycle.GetUpgradeSuggestion());
            FinishWave(cycle);
            Assert.IsTrue(simulation.GetWaveSummary().HadBottleneck);
            Assert.AreEqual(GameState.AllWavesCompleted, cycle.CurrentState);
            Assert.IsNull(cycle.GetUpgradeSuggestion());
        }
    }
}
