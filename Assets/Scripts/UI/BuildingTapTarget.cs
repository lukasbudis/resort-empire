using ResortEmpire;
using UnityEngine;
using UnityEngine.EventSystems;

// Building on the map in S1. Before the wave a tap opens the building menu with Upgrade and
// Move Worker (SCRUM-167, FR-26); at the highest level it opens S3 directly.
// Needs a Collider2D on this object and a Physics 2D Raycaster on the camera.
// During the wave S3 is opened from S2, so the map does not react then (FR-24).
[RequireComponent(typeof(Collider2D))]
public class BuildingTapTarget : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private string buildingId;
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private WorkerAllocationScreen allocationScreen;

    // SCRUM-167. Without it the tap opens S3 as before.
    [SerializeField] private BuildingActionMenu actionMenu;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (actionMenu != null)
        {
            actionMenu.HandleBuildingTap(buildingId);
            return;
        }

        if (runner == null || allocationScreen == null)
        {
            Debug.LogError("BuildingTapTarget nemá priradený runner alebo S3.", this);
            return;
        }

        if (runner.CurrentState != GameState.AwaitingWave || allocationScreen.IsOpen)
            return;

        allocationScreen.Open(buildingId);
    }
}
