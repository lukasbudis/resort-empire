using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// S1 building menu (SCRUM-167, FR-26): before the wave a tap on a building offers
// Upgrade (opens S5 for that building) and Move Worker (opens S3).
// Only one screen is shown at a time: the menu hides itself before opening S5 or S3,
// and closing S5 or S3 returns to S1. During the wave the menu is never shown (FR-24).
// This component sits on an always active object; only `content` is shown or hidden.
public class BuildingActionMenu : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private GameObject content;

    [Header("Obrazovky")]
    [SerializeField] private WorkerAllocationScreen allocationScreen;
    [SerializeField] private UpgradeSuggestionScreen upgradeScreen;
    [Tooltip("S9; when empty, it is found in the scene.")]
    [SerializeField] private AreaPurchaseScreenView areaPurchaseScreen;

    [Header("Menu")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Button upgradeButton;
    [SerializeField] private Button moveWorkerButton;
    [SerializeField] private Button closeButton;

    // Optional: tapping the dimmed background also closes the menu.
    [SerializeField] private Button dimButton;

    [Tooltip("Building names, the same as on S3 and S5.")]
    [SerializeField] private BuildingVisual[] visuals =
    {
        new() { buildingId = "Reception", title = "Reception" },
        new() { buildingId = "Restaurant", title = "Restaurant" },
        new() { buildingId = "BeachBar", title = "Beach Bar" },
        new() { buildingId = "Pool", title = "Pool" },
        new() { buildingId = "Bungalows", title = "Bungalows" }
    };

    private string buildingId;

    public bool IsOpen => buildingId != null;

    // True while the menu, S3, S5, S9 or S4 covers the map, so another tap on a building is ignored.
    // S4 is open exactly while the wave rewards wait for Claim (SCRUM-183).
    public bool IsAnyScreenOpen =>
        IsOpen
        || (allocationScreen != null && allocationScreen.IsOpen)
        || (upgradeScreen != null && upgradeScreen.IsOpen)
        || (areaPurchaseScreen != null && areaPurchaseScreen.IsOpen)
        || (runner != null && runner.HasUnclaimedWaveRewards);

    private void Awake()
    {
        if (areaPurchaseScreen == null)
            areaPurchaseScreen = FindFirstObjectByType<AreaPurchaseScreenView>(FindObjectsInactive.Include);

        if (content != null)
            content.SetActive(false);
    }

    private void OnEnable()
    {
        if (upgradeButton != null)
            upgradeButton.onClick.AddListener(OnUpgradeClicked);
        if (moveWorkerButton != null)
            moveWorkerButton.onClick.AddListener(OnMoveWorkerClicked);
        if (closeButton != null)
            closeButton.onClick.AddListener(Close);
        if (dimButton != null)
            dimButton.onClick.AddListener(Close);

        if (runner == null)
        {
            Debug.LogError("BuildingActionMenu nemá priradený SimulationRunner.", this);
            return;
        }

        runner.GameStateChanged += OnGameStateChanged;
    }

    private void OnDisable()
    {
        if (upgradeButton != null)
            upgradeButton.onClick.RemoveListener(OnUpgradeClicked);
        if (moveWorkerButton != null)
            moveWorkerButton.onClick.RemoveListener(OnMoveWorkerClicked);
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
        if (dimButton != null)
            dimButton.onClick.RemoveListener(Close);

        if (runner != null)
            runner.GameStateChanged -= OnGameStateChanged;
    }

    // Called by BuildingTapTarget. The decision what to open is in BuildingTapPresenter.
    public void HandleBuildingTap(string tappedBuildingId)
    {
        if (runner == null)
        {
            Debug.LogError("BuildingActionMenu nemá priradený SimulationRunner.", this);
            return;
        }

        bool available = runner.TryGetBuildingSeats(tappedBuildingId, out _, out _);
        bool canOfferUpgrade = available && upgradeScreen != null && runner.CanOfferUpgrade(tappedBuildingId);

        switch (BuildingTapPresenter.Resolve(runner.CurrentState, available, canOfferUpgrade, IsAnyScreenOpen))
        {
            case BuildingTapAction.OpenActionMenu:
                Open(tappedBuildingId);
                break;
            case BuildingTapAction.OpenWorkerAllocation:
                OpenWorkerAllocation(tappedBuildingId);
                break;
        }
    }

    public void Close()
    {
        buildingId = null;

        if (content != null)
            content.SetActive(false);
    }

    private void Open(string tappedBuildingId)
    {
        buildingId = tappedBuildingId;

        if (titleText != null)
            titleText.SetText(GetTitle(tappedBuildingId));

        if (content != null)
            content.SetActive(true);
    }

    private void OnUpgradeClicked()
    {
        string selected = buildingId;
        Close();

        if (selected == null || upgradeScreen == null)
            return;

        // The menu offers Upgrade only when it is possible, so this happens only if the state changed meanwhile.
        if (!upgradeScreen.TryShowFor(selected))
            Debug.Log($"Budovu {selected} teraz nemožno vylepšiť.", this);
    }

    private void OnMoveWorkerClicked()
    {
        string selected = buildingId;
        Close();

        if (selected != null)
            OpenWorkerAllocation(selected);
    }

    private void OpenWorkerAllocation(string targetBuildingId)
    {
        if (allocationScreen == null)
        {
            Debug.LogError("BuildingActionMenu nemá priradenú S3.", this);
            return;
        }

        allocationScreen.Open(targetBuildingId);
    }

    // The wave started while the menu was open: the menu disappears (FR-24).
    private void OnGameStateChanged(GameState state)
    {
        if (IsOpen && state != GameState.AwaitingWave)
            Close();
    }

    private string GetTitle(string id)
    {
        if (visuals != null)
        {
            foreach (BuildingVisual visual in visuals)
            {
                if (visual != null && visual.buildingId == id && !string.IsNullOrEmpty(visual.title))
                    return visual.title;
            }
        }

        return id;
    }

    [ContextMenu("Test: otvoriť menu pre Restaurant")]
    private void TestOpenRestaurant() => HandleBuildingTap("Restaurant");
}
