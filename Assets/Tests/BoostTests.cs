using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ResortEmpire
{
    public class BuildingBoostTests
    {
        [Test]
        public void BoostHalvesServiceTimeWithoutAddingSeatsAndRestoresNormalSpeed()
        {
            var service = new BuildingService(1, 1f);
            service.AddArrivals(2);
            service.SetBoostMultiplier(2f);
            Assert.AreEqual(1, service.Capacity);
            Assert.AreEqual(1, service.WaitingCount);
            Assert.AreEqual(0.2, service.ServiceRatePerTick, 1e-9);
            for (int i = 0; i < 4; i++) service.Step();
            Assert.AreEqual(0, service.TotalServed);
            service.Step();
            Assert.AreEqual(1, service.TotalServed);

            service.SetBoostMultiplier(1f);
            Assert.AreEqual(0.1, service.ServiceRatePerTick, 1e-9);
            for (int i = 0; i < 9; i++) service.Step();
            Assert.AreEqual(1, service.TotalServed);
            service.Step();
            Assert.AreEqual(2, service.TotalServed);
        }

        [Test]
        public void SeatedUnitKeepsWorkAcrossBothSpeedChanges()
        {
            var service = new BuildingService(1, 1f);
            service.AddArrivals(1);
            int id = service.GetActiveUnitId(0);
            for (int i = 0; i < 3; i++) service.Step(); // 30 %
            service.SetBoostMultiplier(2f);
            for (int i = 0; i < 2; i++) service.Step(); // 70 %
            service.SetBoostMultiplier(1f);
            service.Step();
            service.Step();
            Assert.AreEqual(id, service.GetActiveUnitId(0));
            service.Step();
            Assert.AreEqual(1, service.TotalServed);
            Assert.AreEqual(8, service.ElapsedTicks);
        }

        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidBoostLeavesCurrentRateUnchanged(float multiplier)
        {
            var service = new BuildingService(1, 1f);
            service.SetBoostMultiplier(2f);
            Assert.Throws<ArgumentOutOfRangeException>(() => service.SetBoostMultiplier(multiplier));
            Assert.AreEqual(0.2, service.ServiceRatePerTick, 1e-9);
        }

        [Test]
        public void WorkerMoveAndFastModePreserveBoostOnItsBuilding()
        {
            var sim = new GameSimulation();
            var rooms = new BuildingService(1, 2f);
            var drinks = new BuildingService(1, 2f);
            sim.RegisterBuildingService(NeedType.Rooms, rooms);
            sim.RegisterBuildingService(NeedType.Drinks, drinks);
            sim.InitializeWorkers(new Dictionary<string, NeedType>
                { { "Reception", NeedType.Rooms }, { "BeachBar", NeedType.Drinks } },
                new[] { new WorkerInitialState { id = "Worker1", buildingId = "Reception" } }, 0.5f);
            rooms.SetBoostMultiplier(2f);
            Assert.IsTrue(sim.TryMoveWorker("Reception", "BeachBar"));
            Assert.AreEqual(1.0 / 20, rooms.ServiceRatePerTick, 1e-9);
            Assert.AreEqual(1f, drinks.BoostMultiplier);
            rooms.UpdateFastMode(0.4f, rooms.PerformanceMultiplier);
            Assert.AreEqual(1.0 / 4, rooms.ServiceRatePerTick, 1e-9);
            rooms.SetBoostMultiplier(1f);
            Assert.AreEqual(1.0 / 8, rooms.ServiceRatePerTick, 1e-9);
        }
    }

    public class WaveBoostTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private const NeedType Rooms = NeedType.Rooms;
        private SimulationRunner runner;
        private GameCycle cycle;
        private GameSimulation simulation;
        private bool originalFastMode;
        private int originalEnergy, originalCoins, originalResortValue;

        [SetUp]
        public void SetUp()
        {
            originalFastMode = UtilConfig.getFastMode();
            originalEnergy = ResourceValues.getEnergy();
            originalCoins = ResourceValues.getCoins();
            originalResortValue = ResourceValues.getResortValue();
            UtilConfig.setFastMode(false);
            runner = new GameObject("WaveBoostTests").AddComponent<SimulationRunner>();
            if (runner.WorkerAssignments == null)
                typeof(SimulationRunner).GetMethod("Awake", Members).Invoke(runner, null);
            cycle = (GameCycle)typeof(SimulationRunner).GetField("gameCycle", Members).GetValue(runner);
            simulation = (GameSimulation)typeof(SimulationRunner).GetField("simulation", Members).GetValue(runner);
            // 36 / 900 = 0.04 arrivals per tick, between normal (0.025) and boosted (0.05) service.
            var waves = UtilConfig.getConfig().wave_settings.waves;
            waves[0].needs = new NeedsConfig { rooms = 36, drinks = 24 };
            waves[1].needs = new NeedsConfig { rooms = 36 };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(runner.gameObject);
            UtilConfig.loadConfig();
            UtilConfig.setFastMode(originalFastMode);
            ResourceValues.loadFromConfig();
            ResourceValues.addCoins(originalCoins - ResourceValues.getCoins());
            ResourceValues.addResortValue(originalResortValue);
            ResourceValues.subtractsEnergy(ResourceValues.getEnergy());
            ResourceValues.addEnergy(originalEnergy);
        }

        private void Step(int count)
        {
            for (int i = 0; i < count; i++) cycle.UpdateStep();
        }

        private void Until(Func<bool> condition)
        {
            for (int i = 0; i < 10000 && !condition(); i++) cycle.UpdateStep();
            Assert.IsTrue(condition(), "Expected wave condition was not reached.");
        }

        private void StartAtBottleneck()
        {
            runner.StartNextWave();
            Until(() => simulation.GetNeedState(Rooms) == NeedState.Bottleneck);
            Assert.AreEqual(WavePhase.Incoming, simulation.CurrentWave.Phase);
        }

        [TestCase(false, 150)]
        [TestCase(true, 15)]
        public void IncomingBoostRecoversAndExpiresAfterExactlyConfiguredTicks(bool fast, int ticks)
        {
            UtilConfig.setFastMode(fast);
            runner.UpdateFastMode();
            ResourceValues.addEnergy(9);
            StartAtBottleneck();
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(Rooms));
            Assert.AreEqual(6, ResourceValues.getEnergy());
            Assert.AreEqual(BoostResult.AlreadyUsed, runner.TryStartBoost(Rooms));
            var snapshot = runner.GetNeedsPanelData().Rows.Single(row => row.Need == Rooms);
            Assert.AreEqual(ticks / 10f, snapshot.BoostRemainingSeconds, 1e-5f);
            Step(1);
            Assert.AreEqual(NeedState.Recovering, simulation.GetNeedState(Rooms));
            Step(ticks - 2);
            Assert.AreEqual(0.1f, runner.GetBoostRemainingSeconds(Rooms), 1e-5f);
            Assert.AreEqual(13, simulation.ServedThisWave[Rooms]);
            Step(1);
            Assert.AreEqual(14, simulation.ServedThisWave[Rooms], "Last boosted tick must finish the seated unit.");
            Assert.AreEqual(0f, runner.GetBoostRemainingSeconds(Rooms));
            Step(fast ? 10 : 100);
            Assert.AreEqual(16, simulation.ServedThisWave[Rooms], "Service must return to its original speed.");
            Assert.AreEqual(NeedState.Bottleneck, simulation.GetNeedState(Rooms));
            Assert.IsTrue(runner.IsBoostUsed(Rooms));
            Assert.AreEqual(BoostResult.AlreadyUsed, runner.TryStartBoost(Rooms));
            Assert.AreEqual(6, ResourceValues.getEnergy());
            Assert.AreEqual(ticks / 10f, snapshot.BoostRemainingSeconds, 1e-5f);
        }

        [Test]
        public void UnrepresentableDurationDoesNotSpendEnergyOrReserveTheBuilding()
        {
            ResourceValues.addEnergy(3);
            StartAtBottleneck();
            UtilConfig.getConfig().energy_settings.boost_duration = 1e18f;
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(Rooms));
            Assert.IsFalse(runner.IsBoostUsed(Rooms));
            Assert.AreEqual(3, ResourceValues.getEnergy());
            Step(1);
            Assert.AreEqual(NeedState.Bottleneck, simulation.GetNeedState(Rooms));
        }

        [Test]
        public void UnavailableOrUnfundedAttemptsNeverSpendOrReserveBoost()
        {
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(Rooms));
            runner.StartNextWave();
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(Rooms));
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(NeedType.Relax));
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost((NeedType)999));
            Until(() => simulation.GetNeedState(Rooms) == NeedState.Bottleneck);
            ResourceValues.addEnergy(2);
            Assert.AreEqual(BoostResult.NotEnoughEnergy, runner.TryStartBoost(Rooms));
            Assert.IsFalse(runner.IsBoostUsed(Rooms));
            Assert.AreEqual(0f, runner.GetBoostRemainingSeconds(Rooms));
            Assert.AreEqual(2, ResourceValues.getEnergy());
            ResourceValues.addEnergy(1);
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(Rooms));
            Assert.AreEqual(0, ResourceValues.getEnergy());
        }

        [Test]
        public void SimultaneousBoostsAreIndependentAndPauseFreezesBoth()
        {
            ResourceValues.addEnergy(6);
            StartAtBottleneck();
            Until(() => simulation.GetNeedState(NeedType.Drinks) == NeedState.Bottleneck);
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(Rooms));
            Step(10);
            runner.PauseSimulation();
            Assert.AreEqual(BoostResult.Unavailable, runner.TryStartBoost(NeedType.Drinks));
            Step(200);
            Assert.AreEqual(14f, runner.GetBoostRemainingSeconds(Rooms), 1e-5f);
            Assert.AreEqual(3, ResourceValues.getEnergy());
            runner.ResumeSimulation();
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(NeedType.Drinks));
            Step(140);
            Assert.AreEqual(0f, runner.GetBoostRemainingSeconds(Rooms));
            Assert.AreEqual(1f, runner.GetBoostRemainingSeconds(NeedType.Drinks), 1e-5f);
            Assert.AreEqual(0, ResourceValues.getEnergy());
        }

        [Test]
        public void DrainingBoostEndsBeforeCompletionEventAndIsReusableNextWave()
        {
            var settings = UtilConfig.getConfig().energy_settings;
            settings.boost_duration = 600f;
            settings.speed_up_cost = 4;
            ResourceValues.addEnergy(8);
            StartAtBottleneck();
            Until(() => simulation.CurrentWave.Phase == WavePhase.Draining);
            Assert.AreEqual(NeedState.Recovering, simulation.GetNeedState(Rooms));
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(Rooms));
            Assert.AreEqual(600f, runner.GetBoostRemainingSeconds(Rooms), 1e-5f);
            bool ended = false;
            runner.WaveCompleted += _ => ended = runner.GetBoostRemainingSeconds(Rooms) == 0f;
            Until(() => runner.CurrentState == GameState.AwaitingWave);
            Assert.IsTrue(ended);
            Assert.AreEqual(4, ResourceValues.getEnergy());
            Assert.IsTrue(runner.ClaimWaveRewards());
            StartAtBottleneck();
            Assert.IsFalse(runner.IsBoostUsed(Rooms));
            Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(Rooms));
        }

        [Test]
        public void EnergyChangedCannotChargeTwiceForTheSameBuilding()
        {
            ResourceValues.addEnergy(6);
            StartAtBottleneck();
            BoostResult retry = BoostResult.Unavailable;
            void Retry(int balance)
            {
                ResourceValues.OnEnergyChanged -= Retry;
                retry = runner.TryStartBoost(Rooms);
            }
            ResourceValues.OnEnergyChanged += Retry;
            try
            {
                Assert.AreEqual(BoostResult.Started, runner.TryStartBoost(Rooms));
                Assert.AreEqual(BoostResult.AlreadyUsed, retry);
                Assert.AreEqual(3, ResourceValues.getEnergy());
            }
            finally { ResourceValues.OnEnergyChanged -= Retry; }
        }
    }
}
