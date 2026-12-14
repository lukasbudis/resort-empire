using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ResortEmpire
{
    // Uložená hra medzi vlnami (FR-33, NFR-02). Rozohraná vlna sa neukladá: po páde počas vlny
    // sa hra vráti do stavu pred jej štartom. Polia sú verejné kvôli JsonUtility.
    [Serializable]
    public class GameSaveData
    {
        public int version;

        // Počet odohraných vĺn, teda index ďalšej vlny v konfigurácii.
        public int completedWaves;
        public int coins;
        public int energy;
        public int resortValue;
        public bool fastMode;

        // Úrovne dostupných (kúpených) budov.
        public List<BuildingLevelSave> buildings = new List<BuildingLevelSave>();

        // Stav každej oblasti z konfigurácie vrátane počiatočných budov.
        public List<AreaSave> areas = new List<AreaSave>();

        // Kúpené oblasti v poradí nákupu; poradie určuje ID nového Worker-a (Worker3, Worker4).
        public List<string> purchaseOrder = new List<string>();

        // Každá dostupná budova a jej Worker; prázdny reťazec znamená budovu bez Worker-a.
        public List<WorkerAssignmentSave> workers = new List<WorkerAssignmentSave>();

        public List<string> shownHints = new List<string>();

        public bool hasLastWaveResult;
        public WaveResultSave lastWaveResult = new WaveResultSave();
        public bool waveRewardClaimed;
    }

    [Serializable]
    public class BuildingLevelSave
    {
        public string buildingId;
        public int level;
    }

    [Serializable]
    public class AreaSave
    {
        public string buildingId;
        public int state;
        public int offerState;
    }

    [Serializable]
    public class WorkerAssignmentSave
    {
        public string buildingId;
        public string workerId;
    }

    [Serializable]
    public class WaveResultSave
    {
        public int waveId;
        public int satisfactionPercent;
        public int rating;
        public int servedUnits;
        public int totalUnits;
        public int coinsReward;
        public int energyReward;
        public List<NeedTicksSave> bottleneckTicks = new List<NeedTicksSave>();
    }

    [Serializable]
    public class NeedTicksSave
    {
        public int need;
        public int ticks;
    }

    // Súbor s uloženou hrou: cesta, atómový zápis, načítanie a New Game.
    public static class GameSaveStore
    {
        public const int CurrentVersion = 1;
        public const string FileName = "resort_empire_save.json";

        // Dočasný súbor zápisu. Po prerušenom zápise môže byť jedinou úplnou kópiou stavu.
        public const string TemporarySuffix = ".tmp";

        // V Editore môžu testy presmerovať ukladanie mimo skutočnej uloženej hry vývojára.
        // Premenná procesu prežije reload domény pri vstupe do Play Mode, statické pole nie.
        public const string SaveDirectoryVariable = "RESORT_EMPIRE_SAVE_DIR";

        // Do súboru zapisuje len jeden SimulationRunner (ten, ktorý sa inicializoval posledný).
        // New Game vlastníka zruší, aby starý runner pred načítaním scény nič nezapísal.
        internal static object Owner { get; set; }

#if UNITY_EDITOR
        // Mimo Play Mode volajú SimulationRunner.Awake len testy cez reflexiu a čakajú novú hru;
        // uloženú hru si načítajú len testy ukladania, ktoré to zapnú.
        public static bool LoadOutsidePlayMode { get; set; }

        // Testy: správa sa ako platforma, na ktorej File.Replace nie je podporovaný.
        public static bool SimulateMissingFileReplace { get; set; }
#endif

        // Načítať uloženú hru pri štarte runnera? V hre (aj v Play Mode Editora) vždy.
        public static bool ShouldLoadOnStart
        {
            get
            {
#if UNITY_EDITOR
                if (LoadOutsidePlayMode)
                    return true;
#endif
                return Application.isPlaying;
            }
        }

        public static string SaveDirectory
        {
            get
            {
#if UNITY_EDITOR
                string overrideDirectory = Environment.GetEnvironmentVariable(SaveDirectoryVariable);
                if (!string.IsNullOrEmpty(overrideDirectory))
                    return overrideDirectory;
#endif
                return Application.persistentDataPath;
            }
        }

        public static string SavePath => Path.Combine(SaveDirectory, FileName);

        public static string TemporaryPath => SavePath + TemporarySuffix;

        public static bool Exists() => File.Exists(SavePath);

        // Zapíše najprv dočasný súbor a potom ním nahradí pôvodný, aby pád počas zápisu
        // nenechal rozpísaný JSON. Chyba zápisu hru nezhodí, len sa zaloguje.
        // V každom okamihu zápisu je na disku aspoň jedna úplná kópia: pôvodný súbor, alebo
        // dočasný súbor s novým stavom, z ktorého sa hra vie obnoviť (TryReadInterruptedWrite).
        public static bool Write(GameSaveData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            string path = SavePath;
            string temporaryPath = path + TemporarySuffix;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporaryPath, JsonUtility.ToJson(data, true));

                if (File.Exists(path))
                {
                    try
                    {
#if UNITY_EDITOR
                        if (SimulateMissingFileReplace)
                            throw new PlatformNotSupportedException();
#endif
                        File.Replace(temporaryPath, path, null);
                    }
                    catch (Exception replaceException) when (
                        replaceException is PlatformNotSupportedException ||
                        replaceException is IOException ||
                        replaceException is UnauthorizedAccessException)
                    {
                        // Záloha pre platformy bez atómového File.Replace. Pôvodný súbor sa
                        // nemaže, len prepíše, a dočasný súbor ostáva, kým prepis neskončí:
                        // po prerušení uprostred je úplný stav v dočasnom súbore.
                        File.Copy(temporaryPath, path, true);
                        File.Delete(temporaryPath);
                    }
                }
                else
                {
                    File.Move(temporaryPath, path);
                }

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Hru sa nepodarilo uložiť do '{path}': {exception.Message}");
                return false;
            }
        }

        // Vráti null, keď súbor chýba alebo sa nedá prečítať či rozparsovať. Obsah neoveruje,
        // na to slúži GameSaveValidator.
        public static GameSaveData TryRead() => TryReadFile(SavePath);

        // Stav z dočasného súboru, ktorý ostal po prerušenom zápise. Použije sa len vtedy,
        // keď hlavný súbor chýba alebo je neplatný.
        public static GameSaveData TryReadInterruptedWrite() => TryReadFile(TemporaryPath);

        // Po obnove z dočasného súboru z neho hneď spraví hlavný súbor. Ďalší zápis dočasný
        // súbor prepisuje, takže bez toho by jeho prerušenie zničilo jedinú platnú kópiu.
        // Dočasný súbor sa zmaže až po dokončení kópie.
        public static bool PromoteInterruptedWrite()
        {
            try
            {
                File.Copy(TemporaryPath, SavePath, true);
                File.Delete(TemporaryPath);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Obnovenú hru sa nepodarilo zapísať do '{SavePath}': {exception.Message}");
                return false;
            }
        }

        private static GameSaveData TryReadFile(string path)
        {
            if (!File.Exists(path))
                return null;

            try
            {
                string content = File.ReadAllText(path);

                if (string.IsNullOrWhiteSpace(content))
                {
                    Debug.LogWarning($"Uložená hra '{path}' je prázdna, začína sa nová hra.");
                    return null;
                }

                GameSaveData data = JsonUtility.FromJson<GameSaveData>(content);

                if (data == null)
                    Debug.LogWarning($"Uloženú hru '{path}' sa nepodarilo prečítať, začína sa nová hra.");

                return data;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Uložená hra '{path}' je poškodená ({exception.Message}), začína sa nová hra.");
                return null;
            }
        }

        public static void Delete()
        {
            string path = SavePath;

            try
            {
                if (File.Exists(path))
                    File.Delete(path);

                if (File.Exists(path + TemporarySuffix))
                    File.Delete(path + TemporarySuffix);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Uloženú hru '{path}' sa nepodarilo zmazať: {exception.Message}");
            }
        }

        // New Game: zmaže uloženú hru a vynuluje statický stav (Coins, Resort Value, Energy,
        // fast mode, zobrazené nápovedy). Volá sa pred opätovným načítaním scény.
        public static void ResetForNewGame()
        {
            Owner = null;

            if (global::UtilConfig.getConfig() == null)
                global::UtilConfig.loadConfig();

            global::UtilConfig.setFastMode(false);
            ResourceValues.loadFromConfig();
            HintProgress.Reset();
            Delete();
        }
    }

    // Kontrola obsahu uloženej hry voči konfigurácii. JsonUtility pri chýbajúcej sekcii nevráti
    // null, ale objekt s predvolenými hodnotami, preto sa kontroluje každé pole.
    public static class GameSaveValidator
    {
        public static bool TryValidate(
            GameSaveData data,
            global::MainConfig config,
            ICollection<string> initialBuildingIds,
            out string error)
        {
            error = Check(data, config, initialBuildingIds);
            return error == null;
        }

        private static string Check(GameSaveData data, global::MainConfig config, ICollection<string> initialBuildingIds)
        {
            if (data == null)
                return "chýbajú údaje";
            if (config == null || config.buildings == null || config.wave_settings == null ||
                config.wave_settings.waves == null || initialBuildingIds == null)
                return "chýba konfigurácia";
            if (data.version != GameSaveStore.CurrentVersion)
                return $"nepodporovaná verzia {data.version}";

            global::WavesConfig[] waves = config.wave_settings.waves;
            if (data.completedWaves < 0 || data.completedWaves > waves.Length)
                return $"neplatné číslo vlny {data.completedWaves}";
            if (data.coins < 0 || data.energy < 0 || data.resortValue < 0)
                return "záporné zdroje";

            var buildingConfigs = new Dictionary<string, global::BuildingsConfig>(StringComparer.Ordinal);
            foreach (global::BuildingsConfig building in config.buildings)
            {
                if (building != null && !string.IsNullOrEmpty(building.id))
                    buildingConfigs[building.id] = building;
            }

            int lastCompletedWaveId = data.completedWaves > 0 && waves[data.completedWaves - 1] != null
                ? waves[data.completedWaves - 1].wave_id
                : 0;

            // Oblasti: každá budova z konfigurácie práve raz.
            if (data.areas == null || data.areas.Count != buildingConfigs.Count)
                return "neúplný zoznam oblastí";

            var available = new HashSet<string>(StringComparer.Ordinal);
            var purchasedLater = new HashSet<string>(StringComparer.Ordinal);
            var seenAreas = new HashSet<string>(StringComparer.Ordinal);

            foreach (AreaSave area in data.areas)
            {
                if (area == null || area.buildingId == null || !buildingConfigs.ContainsKey(area.buildingId) ||
                    !seenAreas.Add(area.buildingId))
                    return "neznáma alebo duplicitná oblasť";
                if (!Enum.IsDefined(typeof(AreaState), area.state) ||
                    !Enum.IsDefined(typeof(AreaOfferState), area.offerState))
                    return $"neplatný stav oblasti '{area.buildingId}'";

                var state = (AreaState)area.state;
                var offerState = (AreaOfferState)area.offerState;
                bool initial = initialBuildingIds.Contains(area.buildingId);

                if (initial && state != AreaState.Purchased)
                    return $"počiatočná budova '{area.buildingId}' nie je kúpená";
                if (state != AreaState.Unlocked && offerState != AreaOfferState.None)
                    return $"ponuka oblasti '{area.buildingId}' bez sprístupnenia";
                if (!initial && state != AreaState.Locked)
                {
                    int unlockWave = buildingConfigs[area.buildingId].unlock_wave;
                    if (unlockWave <= 0 || lastCompletedWaveId < unlockWave)
                        return $"oblasť '{area.buildingId}' je sprístupnená pred svojou vlnou";
                }

                if (state == AreaState.Purchased)
                {
                    available.Add(area.buildingId);
                    if (!initial)
                        purchasedLater.Add(area.buildingId);
                }
            }

            // Poradie nákupu: presne kúpené oblasti mimo počiatočných.
            if (data.purchaseOrder == null || data.purchaseOrder.Count != purchasedLater.Count)
                return "poradie nákupu nesedí s kúpenými oblasťami";
            var seenPurchases = new HashSet<string>(StringComparer.Ordinal);
            foreach (string buildingId in data.purchaseOrder)
            {
                if (buildingId == null || !purchasedLater.Contains(buildingId) || !seenPurchases.Add(buildingId))
                    return "poradie nákupu nesedí s kúpenými oblasťami";
            }

            // Úrovne: každá dostupná budova práve raz, úroveň z konfigurácie.
            if (data.buildings == null || data.buildings.Count != available.Count)
                return "úrovne budov nesedia s dostupnými budovami";
            var seenLevels = new HashSet<string>(StringComparer.Ordinal);
            foreach (BuildingLevelSave building in data.buildings)
            {
                if (building == null || building.buildingId == null || !available.Contains(building.buildingId) ||
                    !seenLevels.Add(building.buildingId))
                    return "úrovne budov nesedia s dostupnými budovami";

                global::LevelConfig[] levels = buildingConfigs[building.buildingId].levels;
                if (building.level < 1 || levels == null ||
                    !Array.Exists(levels, level => level != null && level.level == building.level))
                    return $"neplatná úroveň {building.level} budovy '{building.buildingId}'";
            }

            // Worker-i: každá dostupná budova práve raz, Worker-ov o jedného menej (FR-11).
            if (data.workers == null || data.workers.Count != available.Count)
                return "rozmiestnenie Worker-ov nesedí s dostupnými budovami";
            var seenWorkerBuildings = new HashSet<string>(StringComparer.Ordinal);
            var seenWorkers = new HashSet<string>(StringComparer.Ordinal);
            int emptyBuildings = 0;
            foreach (WorkerAssignmentSave worker in data.workers)
            {
                if (worker == null || worker.buildingId == null || !available.Contains(worker.buildingId) ||
                    !seenWorkerBuildings.Add(worker.buildingId))
                    return "rozmiestnenie Worker-ov nesedí s dostupnými budovami";

                if (string.IsNullOrEmpty(worker.workerId))
                    emptyBuildings++;
                else if (!seenWorkers.Add(worker.workerId))
                    return $"Worker '{worker.workerId}' je v dvoch budovách";
            }
            if (emptyBuildings != 1)
                return "práve jedna dostupná budova má byť bez Worker-a";

            if (data.shownHints == null)
                return "chýba zoznam nápovied";

            // Výsledok poslednej vlny existuje práve po odohraní aspoň jednej vlny.
            if (data.hasLastWaveResult != (data.completedWaves > 0))
                return "výsledok poslednej vlny nesedí s číslom vlny";
            if (data.hasLastWaveResult)
            {
                WaveResultSave result = data.lastWaveResult;
                if (result == null || result.waveId != lastCompletedWaveId)
                    return "výsledok patrí inej vlne";
                if (result.satisfactionPercent < 0 || result.satisfactionPercent > 100 ||
                    !IsKnownRating(config, result.rating) ||
                    result.servedUnits < 0 || result.totalUnits < result.servedUnits ||
                    result.coinsReward < 0 || result.energyReward < 0)
                    return "neplatné hodnoty výsledku vlny";
                if (result.bottleneckTicks == null)
                    return "chýba zhrnutie vlny";
                var seenNeeds = new HashSet<int>();
                foreach (NeedTicksSave ticks in result.bottleneckTicks)
                {
                    if (ticks == null || !Enum.IsDefined(typeof(NeedType), ticks.need) || ticks.ticks < 0 ||
                        !seenNeeds.Add(ticks.need))
                        return "neplatné zhrnutie vlny";
                }
            }
            else if (data.waveRewardClaimed)
            {
                return "vyzdvihnutá odmena bez výsledku vlny";
            }

            return null;
        }

        // -1 vráti getWaveRating mimo rozsahu; inak hodnotenie z wave_rating v konfigurácii (1 až 6).
        private static bool IsKnownRating(global::MainConfig config, int rating)
        {
            if (rating == -1)
                return true;

            global::WaveRatingConfig[] ratings = config.wave_settings.wave_rating;
            return ratings != null && Array.Exists(ratings, item => item != null && item.rating == rating);
        }

        public static WaveCompleteResult ToWaveCompleteResult(WaveResultSave result)
        {
            var ticks = new Dictionary<NeedType, int>();
            foreach (NeedTicksSave entry in result.bottleneckTicks)
                ticks[(NeedType)entry.need] = entry.ticks;

            return new WaveCompleteResult(
                result.waveId,
                result.satisfactionPercent,
                result.rating,
                result.servedUnits,
                result.totalUnits,
                result.coinsReward,
                result.energyReward,
                WaveSummary.FromBottleneckTicks(ticks));
        }

        public static WaveResultSave FromWaveCompleteResult(WaveCompleteResult result)
        {
            var save = new WaveResultSave
            {
                waveId = result.WaveId,
                satisfactionPercent = result.SatisfactionPercent,
                rating = result.Rating,
                servedUnits = result.ServedUnits,
                totalUnits = result.TotalUnits,
                coinsReward = result.CoinsReward,
                energyReward = result.EnergyReward
            };

            if (result.Summary != null)
            {
                foreach (var pair in result.Summary.BottleneckTicks)
                    save.bottleneckTicks.Add(new NeedTicksSave { need = (int)pair.Key, ticks = pair.Value });
            }

            return save;
        }
    }
}
