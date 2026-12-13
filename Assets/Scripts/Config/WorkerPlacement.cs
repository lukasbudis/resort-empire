using System;
using ResortEmpire;
using UnityEngine;

public class WorkerPlacement : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private BuildingWorkerPoint[] buildingPoints;
    [SerializeField] private WorkerActor[] workers;

    private void OnEnable()
    {
        if (runner != null)
        {
            runner.WorkerMoved += OnWorkerMoved;
            runner.BuildingPurchased += OnBuildingPurchased;
        }
    }

    private void OnDisable()
    {
        if (runner != null)
        {
            runner.WorkerMoved -= OnWorkerMoved;
            runner.BuildingPurchased -= OnBuildingPurchased;
        }
    }

    public void Apply(MainConfig config)
    {
        if (config == null || config.workers == null)
        {
            Debug.LogError("Konfigurácia neobsahuje zoznam workerov.", this);
            return;
        }

        foreach (WorkerActor worker in workers)
        {
            if (worker != null)
                worker.gameObject.SetActive(false);
        }

        // Rozmiestnenie zo simulácie, ktorá už môže obsahovať uloženú hru, presuny
        // aj Worker-ov kúpených oblastí (SCRUM-181). Konfigurácia je len záloha.
        var assignments = runner != null ? runner.WorkerAssignments : null;
        if (assignments != null)
        {
            foreach (var assignment in assignments)
            {
                if (assignment.Value != null)
                    PlaceWorker(assignment.Value, assignment.Key);
            }
            return;
        }

        foreach (WorkerInitialState workerState in config.workers)
        {
            if (workerState != null)
                PlaceWorker(workerState.id, workerState.buildingId);
        }
    }

    private void OnWorkerMoved(string workerId, string fromBuildingId, string toBuildingId)
    {
        PlaceWorker(workerId, toBuildingId);
    }

    private void PlaceWorker(string workerId, string buildingId)
    {
        WorkerActor worker = Array.Find(
            workers,
            item => item != null && item.workerId == workerId);

        BuildingWorkerPoint building = Array.Find(
            buildingPoints,
            item => item != null && item.buildingId == buildingId);

        if (worker == null)
        {
            Debug.LogError($"Worker '{workerId}' sa nenašiel v scéne.", this);
            return;
        }

        if (building == null || building.workerPoint == null)
        {
            Debug.LogError($"Miesto pre budovu '{buildingId}' sa nenašlo.", this);
            return;
        }

        // The Worker belongs to the building where it works. Each actor starts under its own
        // slot, but the first bought area gets Worker3 whichever area it is; under the hidden
        // PoolSlot, Worker3 would stay invisible at Bungalows (SCRUM-184). The building's
        // ConstructionSiteView shows its slot after the purchase.
        worker.transform.SetParent(building.workerPoint, true);
        worker.transform.position = building.workerPoint.position;
        worker.gameObject.SetActive(true);
    }
    private void OnBuildingPurchased(string buildingId)
    {
        if (runner != null && runner.HasWorker(buildingId))
        {
            string workerId = runner.GetWorkerId(buildingId);
            PlaceWorker(workerId, buildingId);
        }
    }
}