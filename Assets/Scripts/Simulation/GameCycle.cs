using System;
using System.Collections.Generic;

namespace ResortEmpire
{
    public enum GameState
    {
        AwaitingWave,
        WaveInProgress,
        AllWavesCompleted,
        WavePaused
    }

    public static class GameStateExtensions
    {
        public static bool HasActiveWave(this GameState state) =>
            state == GameState.WaveInProgress || state == GameState.WavePaused;
    }

    public class GameCycle
    {
        private readonly GameSimulation simulation;
        private readonly global::WavesConfig[] waves;
        private float waveTimer; //Odstanene read only kvoli fastMode
        private readonly Dictionary<string, NeedType> buildingNeeds;
        private readonly HashSet<string> availableBuildingIds;
        private readonly Dictionary<string, int> areaUnlockWaves;
        private readonly Dictionary<string, AreaState> areaStates = new Dictionary<string, AreaState>();
        private readonly Dictionary<string, AreaOfferState> areaOfferStates = new Dictionary<string, AreaOfferState>();
        private readonly List<string> purchasedBuildingOrder = new List<string>();

        // Zhrnutie poslednej vlny z uloženej hry; po načítaní simulácia ešte nemá vlnu (SCRUM-181).
        private WaveSummary restoredWaveSummary;


        private int nextWaveIndex;

        public GameState CurrentState { get; private set; } = GameState.AwaitingWave;
        public int CurrentWaveNumber => nextWaveIndex;
        public int ActiveWaveId { get; private set; }

        public event Action<GameState> GameStateChanged;
        public event Action<int> WaveCompleted;
        public event Action<string> AreaUnlocked;

        // Po úplnom dokončení vlny vrátane sprístupnenia oblastí; vtedy sa hra ukladá (SCRUM-181).
        public event Action<int> WaveCompletionFinished;

        // Oblasti kúpené počas hry v poradí nákupu (bez počiatočných budov).
        public IReadOnlyList<string> PurchasedBuildingOrder => purchasedBuildingOrder;

        // FR-27: mapa ukazuje pocet miest pri budove. Vola sa po vylepseni aj po kupe budovy
        // s id budovy a novou kapacitou; neuspesny pokus ju nevyvola.
        public event Action<string, int> BuildingCapacityChanged;

        public GameCycle(
            GameSimulation simulation, 
            global::WavesConfig[] waves, 
            float waveTimer,
            Dictionary<string, NeedType> buildingNeeds,
            HashSet<string> availableBuildingIds,
            Dictionary<string, int> areaUnlockWaves = null)
        {
            this.simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            this.waves = waves ?? throw new ArgumentNullException(nameof(waves));
            this.waveTimer = waveTimer;
            this.buildingNeeds = buildingNeeds ?? throw new ArgumentNullException(nameof(buildingNeeds));
            this.availableBuildingIds = availableBuildingIds ?? throw new ArgumentNullException(nameof(availableBuildingIds));
            this.areaUnlockWaves = areaUnlockWaves ?? new Dictionary<string, int>();
            
            foreach (string buildingId in this.buildingNeeds.Keys)
            {
                if (this.availableBuildingIds.Contains(buildingId))
                {
                    areaStates[buildingId] = AreaState.Purchased;
                    areaOfferStates[buildingId] = AreaOfferState.None;
                }
                else
                {
                    areaStates[buildingId] = AreaState.Locked;
                    areaOfferStates[buildingId] = AreaOfferState.None;
                }
            }
        }

        private bool TryGetAvailableService(string buildingId, out BuildingService service)
        {
            service = null;
            return buildingId != null && availableBuildingIds.Contains(buildingId)
                && buildingNeeds.TryGetValue(buildingId, out var need)
                && simulation.TryGetBuildingService(need, out service);
        }

        public bool TryGetBuildingSeats(string buildingId, out int level, out int capacity)
        {
            bool found = TryGetAvailableService(buildingId, out var service);
            level = service?.Level ?? 0;
            capacity = service?.Capacity ?? 0;
            return found;
        }

        // Same rules as TryIncreaseBuildingCapacity without changing anything, so a purchase
        // can be checked before Coins are taken (SCRUM-165).
        public bool CanIncreaseBuildingCapacity(string buildingId) =>
            CurrentState == GameState.AwaitingWave
            && TryGetAvailableService(buildingId, out var service)
            && service.GetNextUpgradeLevel() != null;

        public bool TryIncreaseBuildingCapacity(string buildingId)
        {
            if (CurrentState != GameState.AwaitingWave
                || !TryGetAvailableService(buildingId, out var service)
                || !service.TryIncreaseCapacity())
                return false;

            BuildingCapacityChanged?.Invoke(buildingId, service.Capacity);
            return true;
        }

        public BuildingUpgradeSuggestion GetUpgradeSuggestion()
        {
            if (CurrentState != GameState.AwaitingWave)
                return null;

            WaveSummary summary = simulation.CurrentWave != null
                ? simulation.GetWaveSummary()
                : restoredWaveSummary;
            if (summary == null)
                return null;

            var need = summary.NeedsImprovement;
            if (!need.HasValue)
                return null;

            if (!simulation.TryGetBuildingService(need.Value, out _))
                return null;

            foreach (var building in buildingNeeds)
            {
                if (building.Value == need.Value && availableBuildingIds.Contains(building.Key))
                    return GetBuildingUpgrade(building.Key);
            }
            return null;
        }

        // SCRUM-167: the upgrade offered after tapping a building on S1 (FR-26).
        // Null during the wave (FR-24), at the highest level, or for a locked or unknown building.
        public BuildingUpgradeSuggestion GetBuildingUpgrade(string buildingId)
        {
            if (CurrentState != GameState.AwaitingWave || !TryGetAvailableService(buildingId, out var service))
                return null;

            var next = service.GetNextUpgradeLevel();
            return next == null
                ? null
                : new BuildingUpgradeSuggestion(buildingId, service.Level, next.level, service.Capacity, next.capacity);
        }

        public void StartNextWave()
        {
            if (CurrentState != GameState.AwaitingWave)
                return;

            if (nextWaveIndex >= waves.Length)
            {
                SetGameState(GameState.AllWavesCompleted);
                return;
            }

            global::WavesConfig wave = waves[nextWaveIndex];

            if (wave == null || wave.needs == null)
                throw new InvalidOperationException($"Vlna na indexe {nextWaveIndex} nemá definované needy.");

            var availableNeeds = new HashSet<NeedType>();
            foreach (string buildingId in availableBuildingIds)
            {
                if (buildingNeeds.TryGetValue(buildingId, out var need))
                    availableNeeds.Add(need);
            }

            var demand = new Dictionary<NeedType, int>();
            foreach (NeedType need in availableNeeds)
                demand[need] = GetDemand(wave.needs, need);

            simulation.StartWave(demand, availableNeeds, waveTimer);
            restoredWaveSummary = null;

            ActiveWaveId = wave.wave_id;
            nextWaveIndex++;

            SetGameState(GameState.WaveInProgress);
        }

        public void PauseForBackground()
        {
            if (CurrentState != GameState.WaveInProgress)
                return;

            simulation.SetBackgroundPaused(true);
            SetGameState(GameState.WavePaused);
        }

        public void ResumeFromBackground()
        {
            if (CurrentState != GameState.WavePaused)
                return;

            simulation.SetBackgroundPaused(false);
            // A listener can pause during the final NeedStateChanged notification.
            // Finish that step once, without charging an extra tick on return.
            if (simulation.AllNeedsSatisfied)
                CompleteWave();
            else
                SetGameState(GameState.WaveInProgress);
        }

        public void UpdateStep()
        {
            if (CurrentState != GameState.WaveInProgress || simulation.IsPaused)
                return;

            simulation.Step();

            if (CurrentState == GameState.WaveInProgress && simulation.AllNeedsSatisfied)
            {
                CompleteWave();
            }
        }

        private void CompleteWave()
        {
            simulation.EndBoosts();
            int completedWaveId = ActiveWaveId;
            ActiveWaveId = 0;

            GameState nextState = nextWaveIndex < waves.Length
                ? GameState.AwaitingWave
                : GameState.AllWavesCompleted;

            SetGameState(nextState);
            WaveCompleted?.Invoke(completedWaveId);

            foreach (var entry in areaUnlockWaves)
            {
                string buildingId = entry.Key;
                int unlockWave = entry.Value;

                if (unlockWave > 0 && completedWaveId >= unlockWave && GetAreaState(buildingId) == AreaState.Locked)
                {
                    areaStates[buildingId] = AreaState.Unlocked;
                    areaOfferStates[buildingId] = AreaOfferState.Open;
                    AreaUnlocked?.Invoke(buildingId);
                }
            }

            WaveCompletionFinished?.Invoke(completedWaveId);
        }

        private void SetGameState(GameState newState)
        {
            if (CurrentState == newState)
                return;

            CurrentState = newState;
            GameStateChanged?.Invoke(newState);
        }

        // Nakup uz overil podmienky oblasti a cenu. Tu sa meni len simulacia.
        public bool TryAddPurchasedBuilding(string buildingId)
        {
            if (!CanAddPurchasedBuilding(buildingId))
                return false;

            NeedType need = buildingNeeds[buildingId];

            if (!simulation.TryAddPurchasedBuilding(buildingId, need))
                return false;

            availableBuildingIds.Add(buildingId);
            areaStates[buildingId] = AreaState.Purchased;
            areaOfferStates[buildingId] = AreaOfferState.None;
            purchasedBuildingOrder.Add(buildingId);

            if (TryGetBuildingSeats(buildingId, out _, out int capacity))
                BuildingCapacityChanged?.Invoke(buildingId, capacity);

            return true;
        }
        public bool CanAddPurchasedBuilding(string buildingId)
{
            if (CurrentState != GameState.AwaitingWave ||
                string.IsNullOrWhiteSpace(buildingId) ||
                GetAreaState(buildingId) != AreaState.Unlocked ||
                availableBuildingIds.Contains(buildingId) ||
                !buildingNeeds.TryGetValue(buildingId, out NeedType need))
            {
                return false;
            }

            return simulation.CanAddPurchasedBuilding(buildingId, need);
        }

        private static int GetDemand(global::NeedsConfig needs, NeedType need)
        {
            switch (need)
            {
                case NeedType.Rooms: return needs.rooms;
                case NeedType.Food: return needs.food;
                case NeedType.Drinks: return needs.drinks;
                case NeedType.Relax: return needs.relax;
                case NeedType.OceanView: return needs.ocean_view;
                default: return 0;
            }
        }
        
        public void UpdateFastMode()
        {
            waveTimer = UtilConfig.getWaveTimer();
        }
        public WaveForecast GetNextWaveForecast()
        {
            if (CurrentState != GameState.AwaitingWave ||
                nextWaveIndex >= waves.Length)
            {
                return null;
            }

            global::WavesConfig wave = waves[nextWaveIndex];

            if (wave == null || wave.needs == null)
                return null;

            var availableNeeds = new HashSet<NeedType>();

            foreach (string buildingId in availableBuildingIds)
            {
                if (buildingNeeds.TryGetValue(buildingId, out NeedType need))
                    availableNeeds.Add(need);
            }

            NeedType[] displayOrder =
            {
                NeedType.Rooms,
                NeedType.Drinks,
                NeedType.Food,
                NeedType.Relax,
                NeedType.OceanView
            };

            var rows = new List<WaveForecastRow>();

            foreach (NeedType need in displayOrder)
            {
                if (!availableNeeds.Contains(need))
                    continue;

                int volume = GetDemand(wave.needs, need);

                if (volume > 0)
                    rows.Add(new WaveForecastRow(need, volume));
            }

            return new WaveForecast(wave.wave_id, rows);
        }

        public AreaState GetAreaState(string buildingId)
        {
            if (string.IsNullOrEmpty(buildingId) || !areaStates.TryGetValue(buildingId, out var state))
                return AreaState.Locked;

            return state;
        }

        public AreaOfferState GetAreaOfferState(string buildingId)
        {
            if (string.IsNullOrEmpty(buildingId) || !areaOfferStates.TryGetValue(buildingId, out var offerState))
                return AreaOfferState.None;

            return offerState;
        }

        public void OpenAreaOffer(string buildingId)
        {
            if (GetAreaState(buildingId) == AreaState.Unlocked)
                areaOfferStates[buildingId] = AreaOfferState.Open;
        }

        public void CloseAreaOffer(string buildingId)
        {
            if (GetAreaState(buildingId) == AreaState.Unlocked)
                areaOfferStates[buildingId] = AreaOfferState.Closed;
        }
        // Načítanie uloženej hry (SCRUM-181): sprístupní zamknutú oblasť s uloženým stavom
        // ponuky, bez udalosti AreaUnlocked. Kúpu potom obnoví TryAddPurchasedBuilding.
        public bool RestoreUnlockedArea(string buildingId, AreaOfferState offerState)
        {
            if (CurrentState != GameState.AwaitingWave || nextWaveIndex != 0 ||
                GetAreaState(buildingId) != AreaState.Locked)
                return false;

            areaStates[buildingId] = AreaState.Unlocked;
            areaOfferStates[buildingId] = offerState;
            return true;
        }

        // Načítanie uloženej hry (SCRUM-181): nastaví počet odohraných vĺn a zhrnutie poslednej
        // vlny pre návrh na S5. Len raz, na novom cykle pred prvou vlnou.
        public bool RestoreWaveProgress(int completedWaves, WaveSummary lastWaveSummary)
        {
            if (CurrentState != GameState.AwaitingWave || nextWaveIndex != 0 ||
                completedWaves < 0 || completedWaves > waves.Length)
                return false;

            nextWaveIndex = completedWaves;
            restoredWaveSummary = completedWaves > 0 ? lastWaveSummary : null;

            if (nextWaveIndex >= waves.Length)
                SetGameState(GameState.AllWavesCompleted);

            return true;
        }

        public bool UnlockAreaDebug(string buildingId)
        {
            if (GetAreaState(buildingId) != AreaState.Locked)
                return false;

            areaStates[buildingId] = AreaState.Unlocked;
            areaOfferStates[buildingId] = AreaOfferState.Open;
            AreaUnlocked?.Invoke(buildingId);
            return true;
        }
    }
}
