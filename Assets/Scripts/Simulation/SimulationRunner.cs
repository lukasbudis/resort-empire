using System;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;

namespace ResortEmpire
{
    public enum BoostResult
    {
        Unavailable,
        AlreadyUsed,
        NotEnoughEnergy,
        Started
    }

    public class SimulationRunner : MonoBehaviour
    {
        private const float TickInterval = GameSimulation.TickSeconds;

        [SerializeField]
        private string[] initiallyAvailableBuildingIds = { "Reception", "Restaurant", "BeachBar" };
        [SerializeField] private int initialBuildingLevel = 1;

        private global::MainConfig config;
        private GameSimulation simulation;
        private GameCycle gameCycle;
        private float accumulatedTime;
        private int resumedFrame = -1;

        private readonly Dictionary<string, NeedType> buildingNeeds = new();
        private readonly HashSet<string> availableBuildingIds = new();

        // Fasáda smerom k UI a starým komponentom
        public GameState CurrentState => gameCycle?.CurrentState ?? GameState.AwaitingWave;
        public int ActiveWaveId => gameCycle?.ActiveWaveId ?? 0;
        // SCRUM-183: príchod hostí aktuálnej vlny skončil (fáza Draining), pre oznam na S2.
        public bool AllGuestsArrived => CurrentState.HasActiveWave() && simulation?.CurrentWave?.Phase == WavePhase.Draining;

        // The first delta after returning can include time spent in the background.
        public bool CanAdvanceWaveTime => CurrentState == GameState.WaveInProgress &&
            simulation != null && !simulation.IsPaused && Time.frameCount != resumedFrame;

        public event Action<GameState> GameStateChanged;
        public event Action<NeedType, NeedState> NeedStateChanged;
        public event Action<int> WaveCompleted;
        
        public event Action Ticked;
        public event Action<string> AreaUnlocked;
        public event Action<string> BuildingPurchased;

        public bool IsBoostUsed(NeedType need) => simulation?.IsBoostUsed(need) ?? false;
        public float GetBoostRemainingSeconds(NeedType need) => simulation?.GetBoostRemainingSeconds(need) ?? 0f;

        public BoostResult TryStartBoost(NeedType need)
        {
            if (CurrentState != GameState.WaveInProgress || simulation == null || simulation.IsPaused)
                return BoostResult.Unavailable;
            if (simulation.IsBoostUsed(need))
                return BoostResult.AlreadyUsed;
            if (!simulation.NeedStates.TryGetValue(need, out var state) ||
                (state != NeedState.Bottleneck && state != NeedState.Recovering) ||
                !simulation.TryGetBuildingService(need, out _))
                return BoostResult.Unavailable;

            int cost = UtilConfig.getSpeedUpCost();
            if (!ResourceValues.canSubtractsEnergy(cost))
                return BoostResult.NotEnoughEnergy;

            // Publish the boost before the synchronous OnEnergyChanged callback can retry it.
            if (!simulation.StartBoost(need))
                return BoostResult.Unavailable;
            ResourceValues.subtractsEnergy(cost);
            return BoostResult.Started;
        }

        // Verejna fasada pre S3 a mapu; UI nemeni konfiguraciu ani obsluhy priamo.
        public IReadOnlyDictionary<string, string> WorkerAssignments => simulation?.WorkerAssignments;
        public event Action<string, string, string> WorkerMoved;
        // FR-27: (buildingId, nova kapacita) po vylepseni alebo kupe budovy.
        public event Action<string, int> BuildingCapacityChanged;
        public bool HasWorker(string buildingId) => simulation?.HasWorker(buildingId) ?? false;
        public string GetWorkerId(string buildingId) => RequireSimulation().GetWorkerId(buildingId);
        public string GetWorkerBuildingId(string workerId) => RequireSimulation().GetWorkerBuildingId(workerId);
        public string GetBuildingIdForNeed(NeedType need) => simulation?.GetBuildingIdForNeed(need);
        public bool CanMoveWorker(string fromBuildingId, string toBuildingId) =>
            CurrentState != GameState.AllWavesCompleted &&
            (simulation?.CanMoveWorker(fromBuildingId, toBuildingId) ?? false);
        public bool TryMoveWorker(string fromBuildingId, string toBuildingId) =>
            CurrentState != GameState.AllWavesCompleted &&
            (simulation?.TryMoveWorker(fromBuildingId, toBuildingId) ?? false);

        private GameSimulation RequireSimulation() =>
            simulation ?? throw new InvalidOperationException("Simulacia nie je inicializovana.");

        public bool TryAddPurchasedBuilding(string buildingId)
        {
            if (gameCycle != null && gameCycle.TryAddPurchasedBuilding(buildingId))
            {
                RequestSave();
                BuildingPurchased?.Invoke(buildingId);
                return true;
            }
            return false;
        }
        public bool TryBuyArea(string buildingId)
{
            if (gameCycle == null ||
                CurrentState != GameState.AwaitingWave ||
                gameCycle.GetAreaState(buildingId) != AreaState.Unlocked)
            {
                return false;
            }

            int cost = global::UtilConfig.getBuildingUnlockCost(buildingId);
            int resortValueGain =
                global::UtilConfig.getBuildingUnlockResortValue(buildingId);

            if (cost < 0 ||
                resortValueGain < 0 ||
                ResourceValues.getCoins() < cost ||
                !gameCycle.CanAddPurchasedBuilding(buildingId))
            {
                return false;
            }

            // If the building cannot be added after the payment, the price and Resort Value
            // are returned (SCRUM-184). The check above should make that impossible.
            // An exception from a listener of BuildingCapacityChanged comes after the building
            // is added, so it keeps the payment and the building together.
            bool paid = false;
            bool purchased;
            BeginSaveBatch();
            try
            {
                purchased = ResourceValues.TryPurchase(cost, resortValueGain, () =>
                {
                    paid = true;
                    return gameCycle.TryAddPurchasedBuilding(buildingId);
                });
            }
            finally
            {
                EndSaveBatch();
            }

            if (!purchased)
            {
                if (paid)
                {
                    Debug.LogError(
                        $"Predkontrola nákupu oblasti '{buildingId}' nebola konzistentná, platba je vrátená.",
                        this);
                }

                return false;
            }

            BuildingPurchased?.Invoke(buildingId);
            return true;
        }

        public bool TryGetBuildingSeats(string buildingId, out int level, out int capacity)
        {
            level = capacity = 0;
            return gameCycle != null && gameCycle.TryGetBuildingSeats(buildingId, out level, out capacity);
        }

        // Simulacna cast vylepsenia. Ekonomiku nakupu riesi volajuci.
        public bool TryIncreaseBuildingCapacity(string buildingId) =>
            gameCycle?.TryIncreaseBuildingCapacity(buildingId) ?? false;

        // Need of an available building, e.g. for the capacity label on S5.
        public bool TryGetBuildingNeed(string buildingId, out NeedType need)
        {
            need = default;
            return buildingId != null && availableBuildingIds.Contains(buildingId)
                && buildingNeeds.TryGetValue(buildingId, out need);
        }

        // Price of the next level from config (FR-24, FR-25); false when the building
        // is not available or has no next level.
        public bool TryGetUpgradePrice(string buildingId, out int cost, out int resortValueGain)
        {
            cost = resortValueGain = 0;
            if (gameCycle == null || !gameCycle.TryGetBuildingSeats(buildingId, out int level, out _))
                return false;

            int targetLevel = level + 1;
            int configuredCost = UtilConfig.getBuildingUpgradeCost(buildingId, targetLevel);
            int configuredGain = UtilConfig.getBuildingUpgradeResortValue(buildingId, targetLevel);
            if (configuredCost < 0 || configuredGain < 0)
                return false;

            cost = configuredCost;
            resortValueGain = configuredGain;
            return true;
        }

        // Upgrade from S5 (SCRUM-165), from the building on S1 (SCRUM-167) and from tests (SCRUM-171).
        // Only in AWAITING_WAVE, below level 3 and with enough Coins: takes the price, adds
        // Resort Value and seats. Otherwise nothing changes and the result is false.
        public bool TryUpgradeBuilding(string buildingId)
        {
            BeginSaveBatch();
            try
            {
                return TryUpgradeBuildingCore(buildingId);
            }
            finally
            {
                EndSaveBatch();
            }
        }

        private bool TryUpgradeBuildingCore(string buildingId)
        {
            if (gameCycle == null || !gameCycle.CanIncreaseBuildingCapacity(buildingId)
                || !TryGetUpgradePrice(buildingId, out int cost, out int resortValueGain)
                || !ResourceValues.canSubtractsCoins(cost)
                || !ResourceValues.TryPurchase(cost, resortValueGain))
                return false;

            if (gameCycle.TryIncreaseBuildingCapacity(buildingId))
                return true;

            // Not reachable after CanIncreaseBuildingCapacity (same rules, one thread). If it ever
            // happens, the Coins are returned; Resort Value never decreases (SCRUM-158), so its gain stays.
            ResourceValues.addCoins(cost);
            Debug.LogError($"Vylepsenie budovy '{buildingId}' sa nepodarilo; Coins boli vratene, Resort Value nie.", this);
            return false;
        }

        private void InitializeWorkers()
        {
            var availableNeeds = new Dictionary<string, NeedType>(StringComparer.Ordinal);
            foreach (string buildingId in availableBuildingIds)
                availableNeeds.Add(buildingId, buildingNeeds[buildingId]);
            simulation.InitializeWorkers(availableNeeds, config.workers,
                config.workerConfig.unstaffedPerformanceMultiplier, config.workerConfig.maxWorkers);
            simulation.WorkerMoved += (workerId, from, to) => WorkerMoved?.Invoke(workerId, from, to);
        }
        // Udaje pre hodnotenie su dostupne aj po dobehu, az do startu dalsej vlny.
        public IReadOnlyList<UnitWaitingTime> GetWaitingTimesThisWave(NeedType need) =>
            RequireSimulation().GetWaitingTimesThisWave(need);

        // Zhrnutie vlny pre S4 a S5; platne po dobehu az do startu dalsej vlny.
        public WaveSummary GetWaveSummary() => RequireSimulation().GetWaveSummary();

        public BuildingUpgradeSuggestion GetUpgradeSuggestion() => gameCycle?.GetUpgradeSuggestion();

        // SCRUM-167: upgrade offered after tapping a building on S1. Null when it cannot be upgraded now.
        public BuildingUpgradeSuggestion GetBuildingUpgrade(string buildingId) =>
            gameCycle?.GetBuildingUpgrade(buildingId);

        // The S1 menu shows Upgrade when the next level exists and has a price; Coins are checked on S5.
        public bool CanOfferUpgrade(string buildingId) =>
            GetBuildingUpgrade(buildingId) != null && TryGetUpgradePrice(buildingId, out _, out _);

        public NeedsPanelData GetNeedsPanelData()
        {
            if (simulation?.CurrentWave == null || !CurrentState.HasActiveWave())
                return null;

            return NeedsPanelPresenter.Build(
                ActiveWaveId,
                simulation.CurrentWave.TotalDemand,
                simulation.ServedThisWave,
                simulation.NeedStates,
                simulation.GetBoostRemainingSeconds,
                simulation.IsBoostUsed);
        }

        private void Awake()
        {
            global::UtilConfig.loadConfig();
            config = global::UtilConfig.getConfig();

            if (!HasRequiredConfig())
            {
                enabled = false;
                return;
            }

            // Uložená hra sa načíta skôr, ako UI v Start prečíta stav (SCRUM-181).
            GameSaveStore.Owner = this;
            GameSaveData save = GameSaveStore.ShouldLoadOnStart ? LoadValidSave() : null;

            try
            {
                // Projekt má vypnutý reload domény pri vstupe do Play Mode, statický stav teda
                // prežije aj medzi dvoma spusteniami. Preto sa nastaví vždy: z uloženej hry,
                // alebo na hodnoty novej hry (Coins, Resort Value a Energy nastaví BuildSimulation).
                if (save != null)
                {
                    UtilConfig.setFastMode(save.fastMode);
                }
                else
                {
                    UtilConfig.setFastMode(false);
                    HintProgress.Reset();
                }

                BuildSimulation();

                if (save != null && !TryApplySave(save))
                {
                    Debug.LogWarning("Uloženú hru sa nepodarilo obnoviť, začína sa nová hra.", this);
                    UtilConfig.setFastMode(false);
                    HintProgress.Reset();
                    BuildSimulation();
                    save = null;
                }
            }
            catch (Exception exception)
            {
                Debug.LogError($"Simulation sa nepodarilo inicializovať: {exception.Message}", this);
                enabled = false;
                return;
            }

            restoredUnclaimedWaveResult = save != null && HasUnclaimedWaveRewards;
            lastSnapshot = save;
            SubscribeSaveTriggers();
        }

        private void BuildSimulation()
        {
            buildingNeeds.Clear();
            availableBuildingIds.Clear();
            LastWaveResult = null;
            waveRewardClaimed = false;

            simulation = new GameSimulation(config.needStateConfig.bottleneckThreshold);
            simulation.NeedStateChanged += ForwardNeedStateChanged;

            RegisterBuildingServices();
            SetInitialAvailableBuildings();
            InitializeWorkers();
            ResourceValues.loadFromConfig();

            gameCycle = new GameCycle(
                simulation,
                config.wave_settings.waves,
                UtilConfig.getWaveTimer(),
                buildingNeeds,
                availableBuildingIds,
                UtilConfig.getBuildingUnlockWaves()
            );

            gameCycle.GameStateChanged += state => GameStateChanged?.Invoke(state);
            gameCycle.BuildingCapacityChanged += (buildingId, capacity) =>
                BuildingCapacityChanged?.Invoke(buildingId, capacity);
            gameCycle.WaveCompleted += HandleWaveCompleted;
            gameCycle.AreaUnlocked += id => AreaUnlocked?.Invoke(id);
            gameCycle.WaveCompletionFinished += _ => RequestSave();
            // gameCycle.WaveCompleted += waveId => WaveCompleted?.Invoke(waveId);
        }

        private void Start()
        {
            AnnounceRestoredWaveResult();

            GameStateChanged += state => Debug.Log($"Game state: {state}");
            NeedStateChanged += (need, state) => Debug.Log($"Need {need}: {state}");
            WaveCompleted += waveId => Debug.Log($"Wave {waveId} completed");
        }

        private bool HasRequiredConfig()
        {
            if (config == null || config.needStateConfig == null || config.buildings == null ||
                config.workers == null || config.workerConfig == null || config.wave_settings == null || config.wave_settings.waves == null ||
                config.wave_settings.waves.Length == 0)
            {
                Debug.LogError("Konfigurácii chýbajú budovy, worker-i alebo vlny.", this);
                return false;
            }
            return true;
        }

        private void RegisterBuildingServices()
        {
            foreach (global::BuildingsConfig building in config.buildings)
            {
                if (building == null || string.IsNullOrWhiteSpace(building.id))
                    throw new InvalidOperationException("Config contains an invalid building.");

                if (!TryParseNeed(building.need, out NeedType need))
                    throw new InvalidOperationException($"Unknown need '{building.need}' on building '{building.id}'.");

                float performance = global::UtilConfig.GetBuildingPerformanceMultiplier(config, building.id);
                var service = new BuildingService(building.levels, initialBuildingLevel,
                    UtilConfig.getServiceTimeById(building.id), performance);

                simulation.RegisterBuildingService(need, service);
                buildingNeeds.Add(building.id, need);
            }
        }

        private void SetInitialAvailableBuildings()
        {
            foreach (string buildingId in initiallyAvailableBuildingIds)
            {
                if (!buildingNeeds.ContainsKey(buildingId))
                    throw new InvalidOperationException($"Initial building '{buildingId}' not found in config.");

                availableBuildingIds.Add(buildingId);
            }
        }

        private void HandleWaveCompleted(int completedWaveId)
        {
            GetPatienceLimits(out float patienceGrace, out float patienceFloorAfter);
            int satisfaction = WaveSatisfactionCalculator.CalculatePercent(
                simulation,
                config.wave_settings,
                patienceGrace,
                patienceFloorAfter);

            int rating = UtilConfig.getWaveRating(satisfaction);

            int servedUnits = 0;
            foreach (int count in simulation.ServedThisWave.Values)
                servedUnits += count;

            int totalUnits = 0;
            foreach (int count in simulation.CurrentWave.TotalDemand.Values)
                totalUnits += count;

            LastWaveResult = new WaveCompleteResult(
                completedWaveId,
                satisfaction,
                rating,
                servedUnits,
                totalUnits,
                RewardUtil.getRewardCoinsByUnits(totalUnits, satisfaction),
                RewardUtil.getRewardEnergy(satisfaction),
                simulation.GetWaveSummary());

            waveRewardClaimed = false;
            WaveCompleted?.Invoke(completedWaveId);
            Debug.Log($"S4 diagnostics: wave={completedWaveId}, satisfaction={satisfaction}, rating={rating}");
        }

        // Fast mode makes every wait ten times shorter, so it needs its own patience limits
        // from config_fast.json (1 s and 3 s instead of 10 s and 30 s). Without them almost
        // every fast wave is Perfect (SCRUM-184). Missing fast values fall back to config.json.
        private void GetPatienceLimits(out float grace, out float floorAfter)
        {
            grace = UtilConfig.getPatienceGrace();
            floorAfter = UtilConfig.getPatienceFloorAfter();

            if (grace < 0f || floorAfter <= grace)
            {
                grace = config.wave_settings.patience_grace;
                floorAfter = config.wave_settings.patience_floor_after;
            }
        }

        [ContextMenu("Start Next Wave")]
        public void StartNextWave()
        {
            if (CurrentState == GameState.AllWavesCompleted)
                return;

            if (simulation == null || CurrentState != GameState.AwaitingWave)
                return;

            if (gameCycle == null) return;

            // The S4 reward is claimed first, otherwise its Coins and Energy would be lost (SCRUM-184).
            if (HasUnclaimedWaveRewards)
            {
                Debug.LogWarning("The next wave starts only after the S4 reward is claimed.", this);
                return;
            }

            try
            {
                // Stav pred vlnou: po páde počas vlny sa hra vráti sem (SCRUM-181).
                RequestSave();
                gameCycle.StartNextWave();
                
                if (CurrentState != GameState.WaveInProgress)
                    return;

                accumulatedTime = 0f;

                foreach (string buildingId in availableBuildingIds)
                {
                    if (buildingNeeds.TryGetValue(buildingId, out var need))
                        NeedStateChanged?.Invoke(need, simulation.GetNeedState(need));
                }
            }
            catch (Exception exception)
            {
                Debug.LogError($"Vlnu sa nepodarilo spustiť: {exception.Message}", this);
            }
        }

        private void Update()
        {
            if (!CanAdvanceWaveTime)
                return;

            accumulatedTime += Time.deltaTime;

            while (accumulatedTime >= TickInterval && CanAdvanceWaveTime)
            {
                gameCycle.UpdateStep();
                accumulatedTime -= TickInterval;
                Ticked?.Invoke();
            }
        }

        private void ForwardNeedStateChanged(NeedType need, NeedState state) => NeedStateChanged?.Invoke(need, state);
        public void PauseSimulation() => simulation?.Pause();
        public void ResumeSimulation() => simulation?.Resume();

        public void PauseForBackground() => gameCycle?.PauseForBackground();

        public void ResumeFromBackground()
        {
            if (CurrentState != GameState.WavePaused)
                return;

            resumedFrame = Time.frameCount;
            gameCycle.ResumeFromBackground();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                PauseForBackground();
            else
                ResumeFromBackground();
        }

#if UNITY_EDITOR
        [ContextMenu("Toggle Background Pause")]
        private void ToggleBackgroundPause()
        {
            if (CurrentState == GameState.WavePaused)
                ResumeFromBackground();
            else
                PauseForBackground();
        }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Demo controls (SCRUM-190), only in the Editor and in development builds.
        // They play waves with the same steps as Update, only without waiting for real time.
        private const int MaxDemoStepsPerWave = 100000;

        // Plays the running wave to its end at once. S4 then opens as after a normal wave.
        public bool FinishWaveForDemo()
        {
            if (gameCycle == null || simulation == null || simulation.IsPaused ||
                CurrentState != GameState.WaveInProgress)
            {
                return false;
            }

            accumulatedTime = 0f;

            for (int step = 0; step < MaxDemoStepsPerWave && CurrentState == GameState.WaveInProgress; step++)
            {
                gameCycle.UpdateStep();
                Ticked?.Invoke();
            }

            return CurrentState != GameState.WaveInProgress;
        }

        // Plays waves up to the end of the given wave. Rewards of the waves before it are
        // claimed on the way; the reward of the given wave waits on S4, so the game goes on
        // with S4, S5 and S9 as after a wave played by hand.
        public bool SkipToEndOfWaveForDemo(int waveId)
        {
            if (gameCycle == null || simulation == null || simulation.IsPaused)
                return false;

            bool skipped = false;

            // Each wave takes two passes: one starts it, the next one plays it to its end.
            for (int pass = 0; pass < 2 * waveId + 2; pass++)
            {
                if (CurrentState == GameState.WaveInProgress)
                {
                    if (ActiveWaveId > waveId || !FinishWaveForDemo())
                        return skipped;

                    skipped = true;
                    continue;
                }

                if (CurrentState != GameState.AwaitingWave ||
                    (LastWaveResult != null && LastWaveResult.WaveId >= waveId))
                {
                    return skipped;
                }

                if (HasUnclaimedWaveRewards)
                    ClaimWaveRewards();

                StartNextWave();

                if (CurrentState != GameState.WaveInProgress)
                    return skipped;
            }

            return skipped;
        }
#endif

        private static bool TryParseNeed(string value, out NeedType need)
        {
            switch (value?.Trim().ToLowerInvariant())
            {
                case "rooms": need = NeedType.Rooms; return true;
                case "food": need = NeedType.Food; return true;
                case "drinks": need = NeedType.Drinks; return true;
                case "relax": need = NeedType.Relax; return true;
                case "ocean_view": need = NeedType.OceanView; return true;
                default: need = default; return false;
            }
        }

        [ContextMenu("Log Wave Diagnostics")]
        private void LogWaveDiagnostics()
        {
            if (simulation == null || gameCycle == null) return;
            var wave = simulation.CurrentWave;
            if (wave == null) return;

            int expectedTicks = Mathf.RoundToInt(UtilConfig.getWaveTimer() / TickInterval);
            Debug.Log($"Wave diagnostics: state={CurrentState}, paused={simulation.IsPaused}, ticks={simulation.TickCount}, wave={ActiveWaveId}, phase={wave.Phase}, elapsed={wave.ElapsedTicks}/{expectedTicks}, allNeedsSatisfied={simulation.AllNeedsSatisfied}", this);
        }

        public void UpdateFastMode()
        {
            simulation.UpdateFastMode();
            gameCycle.UpdateFastMode();
            RequestSave();
        }

        public WaveForecast GetNextWaveForecast()
        {
            return gameCycle?.GetNextWaveForecast();
        }
        public WaveCompleteResult LastWaveResult { get; private set; }

        private bool waveRewardClaimed;

        // True after a wave until its S4 reward is claimed; StartNextWave waits for it.
        public bool HasUnclaimedWaveRewards => LastWaveResult != null && !waveRewardClaimed;

        public bool ClaimWaveRewards()
        {
            if (LastWaveResult == null || waveRewardClaimed)
                return false;

            BeginSaveBatch();
            try
            {
                waveRewardClaimed = true;
                ResourceValues.addCoins(LastWaveResult.CoinsReward);
                ResourceValues.addEnergy(LastWaveResult.EnergyReward);
                RequestSave();
            }
            finally
            {
                EndSaveBatch();
            }
            return true;
        }

        public AreaState GetAreaState(string buildingId) => gameCycle?.GetAreaState(buildingId) ?? AreaState.Locked;
        public AreaOfferState GetAreaOfferState(string buildingId) => gameCycle?.GetAreaOfferState(buildingId) ?? AreaOfferState.None;

        public void OpenAreaOffer(string buildingId)
        {
            gameCycle?.OpenAreaOffer(buildingId);
            RequestSave();
        }

        public void CloseAreaOffer(string buildingId)
        {
            gameCycle?.CloseAreaOffer(buildingId);
            RequestSave();
        }

        public bool UnlockAreaDebug(string buildingId)
        {
            bool unlocked = gameCycle?.UnlockAreaDebug(buildingId) ?? false;
            if (unlocked)
                RequestSave();
            return unlocked;
        }

        // ---- Ukladanie hry medzi vlnami (SCRUM-181, FR-33, NFR-02) ----

        // Posledný stav medzi vlnami. Počas vlny sa do neho zapisujú len zobrazené nápovedy,
        // aby sa rozohraná vlna neukladala.
        private GameSaveData lastSnapshot;
        private int saveBatchDepth;
        private bool savePending;
        private bool saveTriggersSubscribed;
        private bool restoredUnclaimedWaveResult;

        private bool IsSaveOwner => ReferenceEquals(GameSaveStore.Owner, this);

        private GameSaveData LoadValidSave()
        {
            GameSaveData save = GameSaveStore.TryRead();
            string error = null;

            if (save != null && GameSaveValidator.TryValidate(save, config, initiallyAvailableBuildingIds, out error))
                return save;

            // Hlavný súbor chýba alebo je neplatný. Po prerušenom zápise môže byť úplný stav
            // ešte v dočasnom súbore.
            GameSaveData interrupted = GameSaveStore.TryReadInterruptedWrite();
            if (interrupted != null &&
                GameSaveValidator.TryValidate(interrupted, config, initiallyAvailableBuildingIds, out _))
            {
                Debug.LogWarning("Uložená hra sa obnovila z dočasného súboru po prerušenom zápise.", this);
                GameSaveStore.PromoteInterruptedWrite();
                return interrupted;
            }

            if (save != null)
                Debug.LogWarning($"Uložená hra je neplatná ({error}), začína sa nová hra.", this);

            return null;
        }

        // Obnoví stav rovnakými cestami ako pri hraní: sprístupnenie a kúpa oblastí, vylepšenia,
        // presuny Worker-ov. Pri akomkoľvek nesúlade vráti false a Awake začne novú hru.
        private bool TryApplySave(GameSaveData save)
        {
            try
            {
                foreach (AreaSave area in save.areas)
                {
                    if (initiallyAvailableBuildingIds.Contains(area.buildingId) ||
                        (AreaState)area.state == AreaState.Locked)
                        continue;

                    AreaOfferState offer = (AreaState)area.state == AreaState.Unlocked
                        ? (AreaOfferState)area.offerState
                        : AreaOfferState.None;
                    if (!gameCycle.RestoreUnlockedArea(area.buildingId, offer))
                        return false;
                }

                foreach (string buildingId in save.purchaseOrder)
                {
                    if (!gameCycle.TryAddPurchasedBuilding(buildingId))
                        return false;
                }

                foreach (BuildingLevelSave building in save.buildings)
                {
                    while (true)
                    {
                        if (!gameCycle.TryGetBuildingSeats(building.buildingId, out int level, out _))
                            return false;
                        if (level == building.level)
                            break;
                        if (level > building.level || !gameCycle.TryIncreaseBuildingCapacity(building.buildingId))
                            return false;
                    }
                }

                var targetWorkers = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (WorkerAssignmentSave worker in save.workers)
                    targetWorkers[worker.buildingId] = string.IsNullOrEmpty(worker.workerId) ? null : worker.workerId;
                if (!TryArrangeWorkers(targetWorkers))
                    return false;

                WaveCompleteResult lastResult = save.hasLastWaveResult
                    ? GameSaveValidator.ToWaveCompleteResult(save.lastWaveResult)
                    : null;
                if (!gameCycle.RestoreWaveProgress(save.completedWaves, lastResult?.Summary))
                    return false;

                LastWaveResult = lastResult;
                waveRewardClaimed = lastResult != null && save.waveRewardClaimed;
                ResourceValues.Restore(save.coins, save.resortValue, save.energy);
                HintProgress.Restore(save.shownHints);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Chyba pri obnove uloženej hry: {exception.Message}", this);
                return false;
            }
        }

        // S jedným voľným miestom sa dá cez presuny dosiahnuť každé rozmiestnenie.
        private bool TryArrangeWorkers(Dictionary<string, string> target)
        {
            IReadOnlyDictionary<string, string> current = simulation.WorkerAssignments;
            if (current == null || current.Count != target.Count)
                return false;

            var currentWorkers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in current)
            {
                if (!target.ContainsKey(pair.Key))
                    return false;
                if (pair.Value != null)
                    currentWorkers.Add(pair.Value);
            }

            var targetWorkers = new HashSet<string>(target.Values.Where(id => id != null), StringComparer.Ordinal);
            if (!currentWorkers.SetEquals(targetWorkers))
                return false;

            for (int guard = 0; guard < 4 * target.Count + 4; guard++)
            {
                string hole = current.First(pair => pair.Value == null).Key;
                string wanted = target[hole];

                if (wanted != null)
                {
                    if (!simulation.TryMoveWorker(simulation.GetWorkerBuildingId(wanted), hole))
                        return false;
                    continue;
                }

                string mismatched = current.FirstOrDefault(pair => pair.Value != target[pair.Key]).Key;
                if (mismatched == null)
                    return true;
                if (!simulation.TryMoveWorker(mismatched, hole))
                    return false;
            }

            return false;
        }

        private void SubscribeSaveTriggers()
        {
            if (saveTriggersSubscribed)
                return;

            saveTriggersSubscribed = true;
            ResourceValues.OnCoinsChanged += OnResourceChanged;
            ResourceValues.OnEnergyChanged += OnResourceChanged;
            ResourceValues.OnResortValueChanged += OnResourceChanged;
            HintProgress.Changed += OnHintsChanged;
            BuildingCapacityChanged += OnBuildingCapacityChangedForSave;
            WorkerMoved += OnWorkerMovedForSave;
        }

        private void UnsubscribeSaveTriggers()
        {
            if (!saveTriggersSubscribed)
                return;

            saveTriggersSubscribed = false;
            ResourceValues.OnCoinsChanged -= OnResourceChanged;
            ResourceValues.OnEnergyChanged -= OnResourceChanged;
            ResourceValues.OnResortValueChanged -= OnResourceChanged;
            HintProgress.Changed -= OnHintsChanged;
            BuildingCapacityChanged -= OnBuildingCapacityChangedForSave;
            WorkerMoved -= OnWorkerMovedForSave;
        }

        private void OnDestroy()
        {
            UnsubscribeSaveTriggers();
            if (IsSaveOwner)
                GameSaveStore.Owner = null;
        }

        private void OnResourceChanged(int _) => RequestSave();
        private void OnBuildingCapacityChangedForSave(string buildingId, int capacity) => RequestSave();
        private void OnWorkerMovedForSave(string workerId, string from, string to) => RequestSave();

        private void OnHintsChanged()
        {
            if (!CanWriteSave())
                return;

            if (!CurrentState.HasActiveWave())
            {
                RequestSave();
                return;
            }

            // Počas vlny sa zapíše posledný stav medzi vlnami, len s novými nápovedami.
            if (lastSnapshot != null)
            {
                lastSnapshot.shownHints = HintProgress.GetShown();
                GameSaveStore.Write(lastSnapshot);
            }
        }

        // Runner zničený v testoch (Edit Mode nevolá OnDestroy) ani runner po New Game nezapisuje.
        private bool CanWriteSave()
        {
            if (this == null)
            {
                UnsubscribeSaveTriggers();
                return false;
            }

            return IsSaveOwner && simulation != null && gameCycle != null;
        }

        private void BeginSaveBatch() => saveBatchDepth++;

        private void EndSaveBatch()
        {
            saveBatchDepth--;
            if (saveBatchDepth == 0 && savePending)
            {
                savePending = false;
                RequestSave();
            }
        }

        // Uloží stav, ak práve nebeží vlna. Rozohraná vlna sa neukladá (mimo rozsahu FR-33).
        private void RequestSave()
        {
            if (!CanWriteSave() || CurrentState.HasActiveWave())
                return;

            if (saveBatchDepth > 0)
            {
                savePending = true;
                return;
            }

            GameSaveData snapshot = CaptureSave();

            // Uprostred dokončovania vlny (napríklad keď nápoveda zmení stav v GameStateChanged)
            // je číslo vlny už zvýšené, ale výsledok vlny ešte nie je uložený. Taký súbor by sa pri
            // štarte zahodil ako neplatný, preto sa nezapíše; úplný stav sa zapíše o chvíľu.
            if (!GameSaveValidator.TryValidate(snapshot, config, initiallyAvailableBuildingIds, out _))
                return;

            lastSnapshot = snapshot;
            GameSaveStore.Write(lastSnapshot);
        }

        // Stav medzi vlnami, ktorý sa zapisuje do súboru.
        public GameSaveData CaptureSave()
        {
            if (simulation == null || gameCycle == null)
                throw new InvalidOperationException("Simulacia nie je inicializovana.");
            if (CurrentState.HasActiveWave())
                throw new InvalidOperationException("Rozohraná vlna sa neukladá.");

            var save = new GameSaveData
            {
                version = GameSaveStore.CurrentVersion,
                completedWaves = gameCycle.CurrentWaveNumber,
                coins = ResourceValues.getCoins(),
                energy = ResourceValues.getEnergy(),
                resortValue = ResourceValues.getResortValue(),
                fastMode = UtilConfig.getFastMode(),
                shownHints = HintProgress.GetShown(),
                hasLastWaveResult = LastWaveResult != null,
                waveRewardClaimed = LastWaveResult != null && waveRewardClaimed
            };

            if (LastWaveResult != null)
                save.lastWaveResult = GameSaveValidator.FromWaveCompleteResult(LastWaveResult);

            foreach (string buildingId in buildingNeeds.Keys.OrderBy(id => id, StringComparer.Ordinal))
            {
                save.areas.Add(new AreaSave
                {
                    buildingId = buildingId,
                    state = (int)gameCycle.GetAreaState(buildingId),
                    offerState = (int)gameCycle.GetAreaOfferState(buildingId)
                });

                if (gameCycle.TryGetBuildingSeats(buildingId, out int level, out _))
                    save.buildings.Add(new BuildingLevelSave { buildingId = buildingId, level = level });
            }

            save.purchaseOrder.AddRange(gameCycle.PurchasedBuildingOrder);

            foreach (var pair in simulation.WorkerAssignments.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                save.workers.Add(new WorkerAssignmentSave { buildingId = pair.Key, workerId = pair.Value ?? "" });

            return save;
        }

        // Po načítaní s nevyzdvihnutou odmenou sa S4 a tok po vlne zopakujú ako po dobehu vlny:
        // WaveCompleted otvorí S4, AreaUnlocked zaradí S9 pre oblasti s otvorenou ponukou.
        private void AnnounceRestoredWaveResult()
        {
            if (!restoredUnclaimedWaveResult)
                return;

            restoredUnclaimedWaveResult = false;
            if (!HasUnclaimedWaveRewards)
                return;

            WaveCompleted?.Invoke(LastWaveResult.WaveId);

            // S9 sa po vlne ponúka len pre oblasť, ktorú sprístupnila práve táto vlna. Staršia
            // oblasť s neuzavretou ponukou ostáva dostupná ťuknutím na stavenisko.
            foreach (string buildingId in buildingNeeds.Keys.ToList())
            {
                if (GetAreaState(buildingId) == AreaState.Unlocked &&
                    GetAreaOfferState(buildingId) == AreaOfferState.Open &&
                    UtilConfig.getBuildingUnlockWave(buildingId) == LastWaveResult.WaveId)
                {
                    AreaUnlocked?.Invoke(buildingId);
                }
            }
        }
    }
}
