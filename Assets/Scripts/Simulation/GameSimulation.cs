
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;

namespace ResortEmpire
{
    public class GameSimulation
    {
        internal const float TickSeconds = 0.1f;
        private readonly Dictionary<NeedType, BuildingService> buildingServices = new();
        // Expired entries stay until the wave ends: one boost per building per wave.
        private readonly Dictionary<NeedType, int> boostEndTicks = new();
        private readonly Dictionary<NeedType, NeedStateMachine> needStates = new();
        private readonly Dictionary<NeedType, NeedState> needStateValues = new();

        // BuildingService.TotalServed counts across waves, so S2 subtracts the value at wave start.
        private readonly Dictionary<NeedType, int> servedAtWaveStart = new();
        private readonly Dictionary<NeedType, int> servedThisWave = new();
        private readonly int bottleneckThreshold;
        private readonly Dictionary<NeedType, int> waitingTimesAtWaveStart = new();
        private readonly Dictionary<NeedType, int> bottleneckTicks = new();
        private readonly ReadOnlyDictionary<NeedType, int> bottleneckTicksView;

        public int TickCount { get; private set; } = 0;
        private bool manuallyPaused;
        private bool backgroundPaused;
        public bool IsPaused => manuallyPaused || backgroundPaused;

        public WaveModel CurrentWave { get; private set; }

        public bool AllNeedsSatisfied =>
            CurrentWave != null &&
            CurrentWave.Phase == WavePhase.Draining &&
            needStates.Values.All(state => state.State == NeedState.Satisfied);

        // Needs of the current wave only (FR-36).
        public IReadOnlyDictionary<NeedType, NeedState> NeedStates => needStateValues;
        public IReadOnlyDictionary<NeedType, int> ServedThisWave => servedThisWave;

        // Simulation steps each need of the current wave has spent in BOTTLENECK (FR-20).
        // A read-only view; unlike the summary it also lists needs without demand.
        public IReadOnlyDictionary<NeedType, int> BottleneckTicksThisWave => bottleneckTicksView;

        public event Action<NeedType, NeedState> NeedStateChanged;
        

        // The threshold comes from config.json (needStateConfig.bottleneckThreshold).
        public GameSimulation(
            int bottleneckThreshold = NeedStateMachine.DefaultBottleneckThreshold)
        {
            if (bottleneckThreshold < 0)
                throw new ArgumentOutOfRangeException(nameof(bottleneckThreshold));

            this.bottleneckThreshold = bottleneckThreshold;
            bottleneckTicksView = new ReadOnlyDictionary<NeedType, int>(bottleneckTicks);
        }

        private WorkerAllocation workers;
        private readonly Dictionary<string, NeedType> workerBuildingNeeds = new(StringComparer.Ordinal);
        public IReadOnlyDictionary<string, string> WorkerAssignments => workers?.Assignments;
        public event Action<string, string, string> WorkerMoved;

        // Inicializacia prebehne raz pred prvou vlnou, iba pre dostupne budovy.
        public void InitializeWorkers(
            IReadOnlyDictionary<string, NeedType> buildingNeeds,
            IEnumerable<global::WorkerInitialState> initialWorkers,
            float unstaffedPerformanceMultiplier,
            int maxWorkers = int.MaxValue)
        {
            
            if (workers != null || CurrentWave != null)
                throw new InvalidOperationException("Workerov treba inicializovat raz pred prvou vlnou.");
            if (buildingNeeds == null) throw new ArgumentNullException(nameof(buildingNeeds));
            var services = new Dictionary<string, BuildingService>(StringComparer.Ordinal);
            foreach (var pair in buildingNeeds)
            {
                if (!buildingServices.TryGetValue(pair.Value, out var service))
                    throw new ArgumentException("Budova nema registrovanu obsluhu.", nameof(buildingNeeds));
                services.Add(pair.Key, service);
            }
            var initialized = new WorkerAllocation(services, initialWorkers, unstaffedPerformanceMultiplier, maxWorkers);
            foreach (var pair in buildingNeeds)
                workerBuildingNeeds.Add(pair.Key, pair.Value);
            workers = initialized;
            workers.WorkerMoved += (workerId, from, to) => WorkerMoved?.Invoke(workerId, from, to);
        }

        public bool HasWorker(string buildingId) => workers?.HasWorker(buildingId) ?? false;
        public string GetWorkerId(string buildingId) => RequireWorkers().GetWorkerId(buildingId);
        public string GetWorkerBuildingId(string workerId) => RequireWorkers().GetWorkerBuildingId(workerId);
        public bool CanMoveWorker(string fromBuildingId, string toBuildingId) =>
            !backgroundPaused && (workers?.CanMoveWorker(fromBuildingId, toBuildingId) ?? false);
        public bool TryMoveWorker(string fromBuildingId, string toBuildingId) =>
            !backgroundPaused && (workers?.TryMoveWorker(fromBuildingId, toBuildingId) ?? false);

        public string GetBuildingIdForNeed(NeedType need)
        {
            foreach (var pair in workerBuildingNeeds)
                if (pair.Value == need) return pair.Key;
            return null;
        }

        internal bool TryAddPurchasedBuilding(string buildingId, NeedType need)
        {
            if (!CanAddPurchasedBuilding(buildingId, need))
                return false;

            BuildingService service = buildingServices[need];

            if (!workers.TryAddStaffedBuilding(buildingId, service))
                return false;

            workerBuildingNeeds.Add(buildingId, need);
            return true;
        }
        internal bool CanAddPurchasedBuilding(string buildingId, NeedType need)
{
            return workers != null &&
                !string.IsNullOrWhiteSpace(buildingId) &&
                !workerBuildingNeeds.ContainsKey(buildingId) &&
                buildingServices.TryGetValue(need, out var service) &&
                workers.CanAddStaffedBuilding(buildingId, service);
        }

        private WorkerAllocation RequireWorkers() =>
            workers ?? throw new InvalidOperationException("Workeri nie su inicializovani.");
        public void RegisterBuildingService(NeedType need, BuildingService service)
        {
            if (service == null)
                throw new ArgumentNullException(nameof(service));

            if (workers != null)
                throw new InvalidOperationException("Po inicializacii Workerov sa obsluhy nemenia.");

            buildingServices[need] = service;
        }

        internal bool TryGetBuildingService(NeedType need, out BuildingService service) =>
            buildingServices.TryGetValue(need, out service);

        public bool IsBoostUsed(NeedType need) => boostEndTicks.ContainsKey(need);

        public float GetBoostRemainingSeconds(NeedType need) =>
            boostEndTicks.TryGetValue(need, out int endTick)
                ? Math.Max(0, endTick - TickCount) * TickSeconds
                : 0f;

        internal bool StartBoost(NeedType need)
        {
            double ticks = Math.Ceiling(UtilConfig.getBoostDuration() / TickSeconds);
            float multiplier = UtilConfig.getBoostSpeedMultiplier();
            if (!double.IsFinite(ticks) || ticks < 1 || ticks > int.MaxValue - TickCount ||
                !float.IsFinite(multiplier) || multiplier < 1f)
                return false;

            buildingServices[need].SetBoostMultiplier(multiplier);
            boostEndTicks.Add(need, TickCount + (int)ticks);
            return true;
        }

        internal void EndBoosts()
        {
            foreach (var need in boostEndTicks.Keys)
                buildingServices[need].SetBoostMultiplier(1f);
            boostEndTicks.Clear();
        }

        public void StartWave(
            Dictionary<NeedType, int> demand,
            IEnumerable<NeedType> availableNeeds,
            float arrivalSeconds = 90f)
        {
            CurrentWave = new WaveModel(
                demand,
                availableNeeds,
                arrivalSeconds
            );

            CurrentWave.NeedArrived += OnNeedArrived;

            EndBoosts();
            needStates.Clear();
            needStateValues.Clear();
            servedAtWaveStart.Clear();
            servedThisWave.Clear();
            waitingTimesAtWaveStart.Clear();
            bottleneckTicks.Clear();

            foreach (var need in CurrentWave.TotalDemand.Keys)
            {
                var machine = new NeedStateMachine(bottleneckThreshold);
                needStates[need] = machine;
                needStateValues[need] = machine.State;

                servedAtWaveStart[need] = buildingServices.TryGetValue(need, out var service)
                    ? service.TotalServed
                    : 0;
                servedThisWave[need] = 0;
                waitingTimesAtWaveStart[need] = service?.WaitingTimes.Count ?? 0;
                bottleneckTicks[need] = 0;
            }
        }

        // Summary of the current or just finished wave for S4 and S5 (FR-20, FR-25).
        // It is a snapshot and stays valid until the next StartWave.
        public WaveSummary GetWaveSummary()
        {
            if (CurrentWave == null)
                throw new InvalidOperationException("No wave has been started yet.");

            // A need without demand in this wave neither went well nor needs improvement.
            var ticks = new Dictionary<NeedType, int>();
            foreach (var pair in CurrentWave.TotalDemand)
            {
                if (pair.Value > 0)
                    ticks[pair.Key] = bottleneckTicks[pair.Key];
            }

            return WaveSummary.FromBottleneckTicks(ticks);
        }

        // Snapshot usadenych jednotiek tejto vlny pre SCRUM-131; predosle vlny sa nemiesaju.
        public IReadOnlyList<UnitWaitingTime> GetWaitingTimesThisWave(NeedType need)
        {
            if (CurrentWave == null)
                throw new InvalidOperationException("Vlna este nebola spustena.");
            if (!waitingTimesAtWaveStart.TryGetValue(need, out int start))
                throw new ArgumentException("Need nie je sucastou aktualnej vlny.", nameof(need));
            if (!buildingServices.TryGetValue(need, out var service))
                return Array.Empty<UnitWaitingTime>();

            var result = new UnitWaitingTime[service.WaitingTimes.Count - start];
            for (int i = 0; i < result.Length; i++)
                result[i] = service.WaitingTimes[start + i];
            return Array.AsReadOnly(result);
        }
        public NeedState GetNeedState(NeedType need)
        {
            if (!needStates.TryGetValue(need, out var state))
                throw new ArgumentException($"Need {need} is not part of the current wave.", nameof(need));

            return state.State;
        }

        private void OnNeedArrived(NeedType need, int count)
        {
            if (!buildingServices.ContainsKey(need))
                throw new InvalidOperationException($"No building service registered for need {need}.");

            if (buildingServices.TryGetValue(need, out var service))
            {
                service.AddArrivalsForStep(count);
            }
        }

        public void Step()
        {
            if (IsPaused)
            {
                return;
            }

            TickCount++;

            CurrentWave?.Step();

            foreach (var service in buildingServices.Values)
            {
                service.Step();
            }

            // The final boosted tick still serves guests. Report the new rate to FR-09 immediately.
            foreach (var boost in boostEndTicks)
                if (boost.Value == TickCount)
                    buildingServices[boost.Key].SetBoostMultiplier(1f);

            UpdateServedCounts();
            UpdateNeedStates();
        }

        private void UpdateServedCounts()
        {
            foreach (var pair in servedAtWaveStart)
            {
                if (buildingServices.TryGetValue(pair.Key, out var service))
                    servedThisWave[pair.Key] = service.TotalServed - pair.Value;
            }
        }

        private void UpdateNeedStates()
        {
            if (CurrentWave == null)
                return;

            WaveModel wave = CurrentWave;
            bool arrivalClosed = wave.Phase == WavePhase.Draining;
            var changes = new List<(NeedType need, NeedState state)>();

            foreach (var pair in needStates)
            {
                buildingServices.TryGetValue(pair.Key, out var service);

                if (pair.Value.Update(
                    arrivalClosed,
                    service?.WaitingCount ?? 0,
                    service?.ActiveCount ?? 0,
                    service?.ServiceRatePerTick ?? 0.0,
                    wave.GetArrivalRatePerTick(pair.Key)))
                {
                    changes.Add((pair.Key, pair.Value.State));
                }
            }

            foreach (var change in changes)
                needStateValues[change.need] = change.state;

            // A step counts as time in BOTTLENECK when the need ends it in that state (FR-20).
            // Counted before the events, so their handlers already see this step included.
            foreach (var pair in needStates)
            {
                if (pair.Value.State == NeedState.Bottleneck)
                    bottleneckTicks[pair.Key]++;
            }

            // Raised after the loop, so a handler may start the next wave;
            // the remaining changes of the finished wave are then dropped.
            foreach (var change in changes)
            {
                if (CurrentWave != wave)
                    break;

                NeedStateChanged?.Invoke(change.need, change.state);
            }
        }

        // A manual pause allows staffing between ticks and survives a trip to the background.
        public void Pause() => manuallyPaused = true;
        public void Resume() => manuallyPaused = false;
        internal void SetBackgroundPaused(bool paused) => backgroundPaused = paused;

        public void UpdateFastMode()
        {
            foreach (var (needType, service) in buildingServices)
            {
                string needTypeString = needType switch
                    {
                        NeedType.Rooms => "rooms",
                        NeedType.Food => "food",
                        NeedType.Drinks => "drinks",
                        NeedType.Relax => "relax",
                        NeedType.OceanView => "ocean_view",
                        _ => needType.ToString().ToLower()
                    };

                // Fast mode meni iba cas, nie vykon podla povodnej konfiguracie.
                service.UpdateFastMode(
                    UtilConfig.getServiceTimeByNeedType(needTypeString),
                    service.PerformanceMultiplier
                    );
            }
        }
    }
}
