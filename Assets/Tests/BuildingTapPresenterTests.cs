using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    // SCRUM-167: tap on a building on S1 offers the upgrade and moving a Worker (FR-24, FR-26).
    public class BuildingTapPresenterTests
    {
        private static LevelConfig[] Levels() => new[]
        {
            new LevelConfig { level = 1, capacity = 3 },
            new LevelConfig { level = 2, capacity = 5 },
            new LevelConfig { level = 3, capacity = 7 }
        };

        private static GameCycle CreateCycle(int restaurantLevel = 1)
        {
            var simulation = new GameSimulation();
            simulation.RegisterBuildingService(NeedType.Food, new BuildingService(Levels(), restaurantLevel, 0.1f));
            simulation.RegisterBuildingService(NeedType.Relax, new BuildingService(Levels(), 1, 0.1f));
            var wave = new WavesConfig { wave_id = 1, needs = new NeedsConfig { food = 1 } };
            return new GameCycle(simulation, new[] { wave, wave }, 0.1f,
                new Dictionary<string, NeedType> { { "Restaurant", NeedType.Food }, { "Pool", NeedType.Relax } },
                new HashSet<string> { "Restaurant" });
        }

        [Test]
        public void TapBeforeWaveOpensMenuWhenUpgradeIsPossible()
        {
            Assert.AreEqual(BuildingTapAction.OpenActionMenu,
                BuildingTapPresenter.Resolve(GameState.AwaitingWave, true, true, false));
        }

        [Test]
        public void TapBeforeWaveOpensS3DirectlyWhenUpgradeIsNotPossible()
        {
            Assert.AreEqual(BuildingTapAction.OpenWorkerAllocation,
                BuildingTapPresenter.Resolve(GameState.AwaitingWave, true, false, false));
        }

        [TestCase(GameState.WaveInProgress)]
        [TestCase(GameState.AllWavesCompleted)]
        public void TapOutsideAwaitingWaveDoesNothing(GameState state)
        {
            Assert.AreEqual(BuildingTapAction.None, BuildingTapPresenter.Resolve(state, true, true, false));
            Assert.AreEqual(BuildingTapAction.None, BuildingTapPresenter.Resolve(state, true, false, false));
        }

        [Test]
        public void TapOnLockedBuildingOrWithOpenOverlayDoesNothing()
        {
            Assert.AreEqual(BuildingTapAction.None,
                BuildingTapPresenter.Resolve(GameState.AwaitingWave, false, true, false));
            Assert.AreEqual(BuildingTapAction.None,
                BuildingTapPresenter.Resolve(GameState.AwaitingWave, true, true, true));
        }

        [Test]
        public void BuildingUpgradeDescribesNextLevelOfTheTappedBuilding()
        {
            var cycle = CreateCycle();

            BuildingUpgradeSuggestion upgrade = cycle.GetBuildingUpgrade("Restaurant");

            Assert.IsNotNull(upgrade);
            Assert.AreEqual("Restaurant", upgrade.BuildingId);
            Assert.AreEqual(1, upgrade.CurrentLevel);
            Assert.AreEqual(2, upgrade.TargetLevel);
            Assert.AreEqual(3, upgrade.CurrentCapacity);
            Assert.AreEqual(5, upgrade.TargetCapacity);
        }

        [Test]
        public void BuildingUpgradeIsNullAtHighestLevelForLockedOrUnknownBuilding()
        {
            var cycle = CreateCycle(restaurantLevel: 3);

            Assert.IsNull(cycle.GetBuildingUpgrade("Restaurant"));
            Assert.IsNull(cycle.GetBuildingUpgrade("Pool"));
            Assert.IsNull(cycle.GetBuildingUpgrade("Unknown"));
            Assert.IsNull(cycle.GetBuildingUpgrade(null));
        }

        [Test]
        public void BuildingUpgradeIsNotOfferedDuringWave()
        {
            var cycle = CreateCycle();

            cycle.StartNextWave();

            Assert.AreEqual(GameState.WaveInProgress, cycle.CurrentState);
            Assert.IsNull(cycle.GetBuildingUpgrade("Restaurant"));
        }

        [Test]
        public void RunnerOffersUpgradeFromConfigUntilHighestLevel()
        {
            int originalCoins = ResourceValues.getCoins();
            int originalResortValue = ResourceValues.getResortValue();
            var owner = new GameObject("BuildingTapPresenterTest");
            try
            {
                var runner = owner.AddComponent<SimulationRunner>();
                if (runner.WorkerAssignments == null)
                    typeof(SimulationRunner).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(runner, null);

                Assert.IsTrue(runner.CanOfferUpgrade("Reception"));
                Assert.IsFalse(runner.CanOfferUpgrade("Pool"), "Locked building.");

                // Coins do not hide the offer; S5 disables Upgrade Now instead.
                ResourceValues.addCoins(-ResourceValues.getCoins());
                Assert.IsTrue(runner.CanOfferUpgrade("Reception"));

                Assert.IsTrue(runner.TryIncreaseBuildingCapacity("Reception"));
                Assert.IsTrue(runner.TryIncreaseBuildingCapacity("Reception"));
                Assert.IsFalse(runner.CanOfferUpgrade("Reception"), "Highest level.");
                Assert.IsNull(runner.GetBuildingUpgrade("Reception"));
            }
            finally
            {
                Object.DestroyImmediate(owner);
                ResourceValues.loadFromConfig();
                ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
                ResourceValues.addResortValue(originalResortValue);
            }
        }
    }
}
