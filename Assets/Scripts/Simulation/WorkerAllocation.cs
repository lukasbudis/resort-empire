using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ResortEmpire
{
    // Rozmiestnenie patri simulacii, nie povodnej konfiguracii ani scene.
    public sealed class WorkerAllocation
    {
        private readonly int maxWorkers;
        private readonly Dictionary<string, BuildingService> services = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> assignments = new(StringComparer.Ordinal);
        private readonly float unstaffedPerformanceMultiplier;

        // Zivy pohlad iba na citanie: kluc je dostupna budova, hodnota Worker ID alebo null.
        public IReadOnlyDictionary<string, string> Assignments { get; }
        public event Action<string, string, string> WorkerMoved;
    
        

        public WorkerAllocation(
            IReadOnlyDictionary<string, BuildingService> buildingServices,
            IEnumerable<global::WorkerInitialState> initialWorkers,
            float unstaffedPerformanceMultiplier,
            int maxWorkers = int.MaxValue)
        {
            if (maxWorkers <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxWorkers));

            this.maxWorkers = maxWorkers;



            if (buildingServices == null) throw new ArgumentNullException(nameof(buildingServices));
            if (initialWorkers == null) throw new ArgumentNullException(nameof(initialWorkers));
            if (float.IsNaN(unstaffedPerformanceMultiplier) || float.IsInfinity(unstaffedPerformanceMultiplier) ||
                unstaffedPerformanceMultiplier <= 0f || unstaffedPerformanceMultiplier >= 1f)
                throw new ArgumentOutOfRangeException(nameof(unstaffedPerformanceMultiplier));

            this.unstaffedPerformanceMultiplier = unstaffedPerformanceMultiplier;
            var uniqueServices = new HashSet<BuildingService>();
            foreach (var pair in buildingServices)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null || !uniqueServices.Add(pair.Value))
                    throw new ArgumentException("Budova musi mat platne ID a vlastnu obsluhu.", nameof(buildingServices));
                services.Add(pair.Key, pair.Value);
                assignments.Add(pair.Key, null);
            }

            var workerIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var worker in initialWorkers)
            {
                if (worker == null || string.IsNullOrWhiteSpace(worker.id) || !workerIds.Add(worker.id) ||
                    string.IsNullOrWhiteSpace(worker.buildingId) || !assignments.ContainsKey(worker.buildingId) ||
                    assignments[worker.buildingId] != null)
                    throw new ArgumentException("Neplatne alebo duplicitne rozmiestnenie Workerov.", nameof(initialWorkers));
                assignments[worker.buildingId] = worker.id;
            }
            if (workerIds.Count > this.maxWorkers)
                throw new ArgumentException(
                    "Počet Workerov prekračuje maxWorkers.",
                    nameof(initialWorkers));

            // V tejto kapitole je presne jedna dostupna budova bez Workera (FR-11).
            if (services.Count == 0 || workerIds.Count != services.Count - 1)
                throw new ArgumentException("Workerov musi byt o jedneho menej ako dostupnych budov.", nameof(initialWorkers));

            // Obsluhy zmenime az po overeni celeho vstupu, aby chyba nemenila ich vykon.
            foreach (var pair in services)
                pair.Value.SetPerformanceMultiplier(HasWorker(pair.Key) ? 1f : unstaffedPerformanceMultiplier);
            Assignments = new ReadOnlyDictionary<string, string>(assignments);
        }

        public bool HasWorker(string buildingId) =>
            buildingId != null && assignments.TryGetValue(buildingId, out var workerId) && workerId != null;

        /*internal bool TryAddStaffedBuilding(string buildingId, BuildingService service)
        {
            if (string.IsNullOrWhiteSpace(buildingId) || service == null ||
                services.ContainsKey(buildingId) || services.ContainsValue(service))
                return false;

            // Jedna budova je prazdna, takze pri troch budovach pribudne Worker3.
            int number = assignments.Count;
            string workerId;
            do
            {
                workerId = $"Worker{number++}";
            } while (assignments.ContainsValue(workerId));

            service.SetPerformanceMultiplier(1f);
            services.Add(buildingId, service);
            assignments.Add(buildingId, workerId);
            return true;
        }*/

        public string GetWorkerId(string buildingId)
        {
            if (buildingId == null || !assignments.TryGetValue(buildingId, out var workerId))
                throw new ArgumentException("Budova nie je dostupna.", nameof(buildingId));
            return workerId;
        }

        public string GetWorkerBuildingId(string workerId)
        {
            if (workerId != null)
                foreach (var pair in assignments)
                    if (pair.Value == workerId)
                        return pair.Key;
            throw new ArgumentException("Neznamy Worker.", nameof(workerId));
        }

        public bool CanMoveWorker(string fromBuildingId, string toBuildingId) =>
            HasWorker(fromBuildingId) && toBuildingId != null && fromBuildingId != toBuildingId &&
            assignments.TryGetValue(toBuildingId, out var targetWorker) && targetWorker == null;

        public bool TryMoveWorker(string fromBuildingId, string toBuildingId)
        {
            if (!CanMoveWorker(fromBuildingId, toBuildingId))
                return false;

            string workerId = assignments[fromBuildingId];
            services[fromBuildingId].SetPerformanceMultiplier(unstaffedPerformanceMultiplier);
            services[toBuildingId].SetPerformanceMultiplier(1f);
            assignments[fromBuildingId] = null;
            assignments[toBuildingId] = workerId;

            // UI dostane udalost az ked su oba vykony aj obe priradenia aktualne.
            WorkerMoved?.Invoke(workerId, fromBuildingId, toBuildingId);
            return true;
        }
        public bool CanAddStaffedBuilding(string buildingId, BuildingService service)
        {
            if (string.IsNullOrWhiteSpace(buildingId) ||
                service == null ||
                assignments.ContainsKey(buildingId) ||
                services.ContainsValue(service))
            {
                return false;
            }

            int workerCount = 0;
            foreach (string workerId in assignments.Values)
            {
                if (workerId != null)
                    workerCount++;
            }

            return workerCount < maxWorkers && FindNextWorkerId() != null;
        }

        public bool TryAddStaffedBuilding(string buildingId, BuildingService service)
        {
            if (!CanAddStaffedBuilding(buildingId, service))
                return false;

            string workerId = FindNextWorkerId();

            services.Add(buildingId, service);
            assignments.Add(buildingId, workerId);
            service.SetPerformanceMultiplier(1f);

            return true;
        }

        private string FindNextWorkerId()
        {
            for (int number = 1; number <= maxWorkers; number++)
            {
                string candidate = $"Worker{number}";

                if (!assignments.ContainsValue(candidate))
                    return candidate;
            }

            return null;
        }
    }
}
