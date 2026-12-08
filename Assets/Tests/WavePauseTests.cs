using System.Collections.Generic;
using NUnit.Framework;

namespace ResortEmpire
{
    public class WavePauseTests
    {
        private GameSimulation simulation;
        private GameCycle cycle;
        private BuildingService rooms;

        [SetUp]
        public void SetUp()
        {
            simulation = new GameSimulation();
            rooms = new BuildingService(1, 0.5f);
            simulation.RegisterBuildingService(NeedType.Rooms, rooms);
            simulation.RegisterBuildingService(NeedType.Drinks, new BuildingService(1, 1f));
            var map = new Dictionary<string, NeedType>
            {
                { "Reception", NeedType.Rooms }, { "BeachBar", NeedType.Drinks }
            };
            simulation.InitializeWorkers(map,
                new[] { new WorkerInitialState { id = "Worker1", buildingId = "Reception" } }, 0.5f);
            var waves = new[] { new WavesConfig { wave_id = 1, needs = new NeedsConfig { rooms = 10 } } };
            cycle = new GameCycle(simulation, waves, 1f, map, new HashSet<string>(map.Keys));
        }

        private void Step(int count)
        {
            for (int i = 0; i < count; i++) cycle.UpdateStep();
        }

        [TestCase(4, WavePhase.Incoming)]
        [TestCase(12, WavePhase.Draining)]
        public void PausePreservesQueueServiceProgressAndExactCompletionTick(int ticks, WavePhase phase)
        {
            cycle.StartNextWave();
            Step(ticks);
            var wave = simulation.CurrentWave;
            Assert.AreEqual(phase, wave.Phase);
            int queued = rooms.WaitingCount;
            int seated = rooms.GetActiveUnitId(0);
            int elapsed = wave.ElapsedTicks;
            int completed = 0;
            cycle.WaveCompleted += _ => completed++;

            cycle.PauseForBackground();
            Step(100);
            simulation.Step();
            cycle.StartNextWave();
            Assert.AreEqual(GameState.WavePaused, cycle.CurrentState);
            Assert.AreEqual(1, cycle.ActiveWaveId);
            Assert.AreSame(wave, simulation.CurrentWave);
            Assert.AreEqual(elapsed, wave.ElapsedTicks);
            Assert.AreEqual(ticks, simulation.TickCount);
            Assert.AreEqual(ticks, rooms.ElapsedTicks);
            Assert.AreEqual(queued, rooms.WaitingCount);
            Assert.AreEqual(seated, rooms.GetActiveUnitId(0));
            Assert.AreEqual(0, completed);

            cycle.ResumeFromBackground();
            Step(49 - ticks);
            Assert.AreEqual(9, rooms.TotalServed);
            Assert.AreEqual(GameState.WaveInProgress, cycle.CurrentState);
            Step(1);
            Assert.AreEqual(10, rooms.TotalServed);
            Assert.AreEqual(50, simulation.TickCount);
            Assert.AreEqual(1, completed);
            Assert.AreEqual(GameState.AllWavesCompleted, cycle.CurrentState);
        }

        [Test]
        public void PauseInsideLastNeedEventDefersCompletionAndDoesNotFreezeNextWave()
        {
            var waves = new[]
            {
                new WavesConfig { wave_id = 1, needs = new NeedsConfig { rooms = 1 } },
                new WavesConfig { wave_id = 2, needs = new NeedsConfig { rooms = 1 } }
            };
            cycle = new GameCycle(simulation, waves, 0.1f,
                new Dictionary<string, NeedType> { { "Reception", NeedType.Rooms } },
                new HashSet<string> { "Reception" });
            var completed = new List<int>();
            cycle.WaveCompleted += completed.Add;
            simulation.NeedStateChanged += (_, state) =>
            {
                if (state == NeedState.Satisfied && cycle.ActiveWaveId == 1)
                    cycle.PauseForBackground();
            };
            cycle.StartNextWave();
            Step(10);
            Assert.AreEqual(GameState.WavePaused, cycle.CurrentState);
            Assert.IsEmpty(completed);
            Assert.AreEqual(5, simulation.TickCount);

            cycle.ResumeFromBackground();
            cycle.ResumeFromBackground();
            Assert.AreEqual(GameState.AwaitingWave, cycle.CurrentState);
            Assert.AreEqual(5, simulation.TickCount);
            Assert.IsFalse(simulation.IsPaused);
            cycle.StartNextWave();
            Step(5);
            Assert.AreEqual(GameState.AllWavesCompleted, cycle.CurrentState);
            CollectionAssert.AreEqual(new[] { 1, 2 }, completed);
        }

        [Test]
        public void DuplicateNotificationsAndCallbacksOutsideWaveAreIgnored()
        {
            var states = new List<GameState>();
            cycle.GameStateChanged += states.Add;
            cycle.ResumeFromBackground();
            cycle.PauseForBackground();
            Assert.IsFalse(simulation.IsPaused);
            cycle.StartNextWave();
            cycle.ResumeFromBackground();
            cycle.PauseForBackground();
            cycle.PauseForBackground();
            cycle.ResumeFromBackground();
            cycle.ResumeFromBackground();
            Step(60);
            cycle.PauseForBackground();
            cycle.ResumeFromBackground();
            CollectionAssert.AreEqual(new[]
            {
                GameState.WaveInProgress, GameState.WavePaused,
                GameState.WaveInProgress, GameState.AllWavesCompleted
            }, states);
            Assert.IsFalse(simulation.IsPaused);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ManualPauseAndBackgroundPauseAreIndependent(bool manualFirst)
        {
            cycle.StartNextWave();
            if (manualFirst) simulation.Pause();
            cycle.PauseForBackground();
            if (!manualFirst) simulation.Pause();
            cycle.ResumeFromBackground();
            Assert.AreEqual(GameState.WaveInProgress, cycle.CurrentState);
            Assert.IsTrue(simulation.IsPaused);
            Step(1);
            Assert.AreEqual(0, simulation.TickCount);
            Assert.IsTrue(simulation.TryMoveWorker("Reception", "BeachBar"));
            simulation.Resume();
            Step(1);
            Assert.AreEqual(1, simulation.TickCount);
        }

        [Test]
        public void ManualResumeCannotBypassBackgroundPauseOrMoveWorkers()
        {
            cycle.StartNextWave();
            int moves = 0;
            simulation.WorkerMoved += (_, _, _) => moves++;
            cycle.PauseForBackground();
            simulation.Resume();
            Assert.IsTrue(simulation.IsPaused);
            Assert.IsFalse(simulation.CanMoveWorker("Reception", "BeachBar"));
            Assert.IsFalse(simulation.TryMoveWorker("Reception", "BeachBar"));
            Assert.AreEqual("Reception", simulation.GetWorkerBuildingId("Worker1"));
            Assert.AreEqual(0, moves);
            cycle.ResumeFromBackground();
            Assert.IsTrue(simulation.CanMoveWorker("Reception", "BeachBar"));
            Assert.IsTrue(simulation.TryMoveWorker("Reception", "BeachBar"));
            Assert.AreEqual(1, moves);
        }
    }
}
