using System;
using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// S5 Upgrade Suggestion (FR-25). After the wave the screen flow (SCRUM-166) calls TryShow():
// it returns false when there is nothing to suggest, so the flow goes on to S9 or S1.
// Before the wave S5 also opens for a building tapped on S1 via TryShowFor() (SCRUM-167).
// Closed fires after Upgrade Now or Later; OpenedFromMap tells the flow which case it was.
// The decisions are in UpgradeSuggestionPresenter and SimulationRunner.TryUpgradeBuilding.
public class UpgradeSuggestionScreen : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private GameObject content;

    [Header("Card")]
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text capacityLabelText;
    [SerializeField] private string capacityLabelFormat = "{0} Capacity";
    [SerializeField] private TMP_Text capacityValueText;
    [SerializeField] private string capacityValueFormat = "<color=#451A03>{0}</color> → <color=#10B981>{1}</color>";
    [SerializeField] private TMP_Text costText;
    [SerializeField] private TMP_Text resortValueText;
    [SerializeField] private string resortValueFormat = "+{0} Resort Value";

    [Header("Buttons")]
    [SerializeField] private Button upgradeNowButton;
    [SerializeField] private Button laterButton;

    [Tooltip("Building name and image, the same as on S3.")]
    [SerializeField] private BuildingVisual[] visuals;

    private BuildingUpgradeSuggestion suggestion;

    public event Action Closed;
    public bool IsOpen => suggestion != null;

    // True when S5 was opened from the building menu on S1, not after the wave.
    public bool OpenedFromMap { get; private set; }

    private void Awake()
    {
        if (runner == null)
            runner = FindFirstObjectByType<SimulationRunner>();

        if (content != null && !IsOpen)
            content.SetActive(false);
    }

    private void OnEnable()
    {
        if (upgradeNowButton != null)
            upgradeNowButton.onClick.AddListener(OnUpgradeNowClicked);

        if (laterButton != null)
            laterButton.onClick.AddListener(Close);

        ResourceValues.OnCoinsChanged += OnCoinsChanged;
    }

    private void OnDisable()
    {
        if (upgradeNowButton != null)
            upgradeNowButton.onClick.RemoveListener(OnUpgradeNowClicked);

        if (laterButton != null)
            laterButton.onClick.RemoveListener(Close);

        ResourceValues.OnCoinsChanged -= OnCoinsChanged;
    }

    // Shows S5 for the building from Needs improvement (FR-25). False when S5 is skipped.
    public bool TryShow()
    {
        if (runner == null)
        {
            Debug.LogError("S5 nemá priradený SimulationRunner.", this);
            return false;
        }

        OpenedFromMap = false;
        return Show(runner.GetUpgradeSuggestion());
    }

    // SCRUM-167: S5 for the building tapped on S1 (FR-26). False when it cannot be upgraded now.
    public bool TryShowFor(string buildingId)
    {
        if (runner == null)
        {
            Debug.LogError("S5 nemá priradený SimulationRunner.", this);
            return false;
        }

        OpenedFromMap = true;
        return Show(runner.GetBuildingUpgrade(buildingId));
    }

    private bool Show(BuildingUpgradeSuggestion next)
    {
        if (next == null || !runner.TryGetUpgradePrice(next.BuildingId, out _, out _))
            return false;

        suggestion = next;

        if (content != null)
            content.SetActive(true);

        Render();
        return true;
    }

    // Later, or after a successful upgrade.
    public void Close()
    {
        if (!IsOpen)
            return;

        suggestion = null;

        if (content != null)
            content.SetActive(false);

        Closed?.Invoke();
    }

    private void OnUpgradeNowClicked()
    {
        if (!IsOpen)
            return;

        if (runner.TryUpgradeBuilding(suggestion.BuildingId))
            Close();
        else
            Render();
    }

    private void OnCoinsChanged(int coins)
    {
        if (IsOpen)
            Render();
    }

    private void Render()
    {
        if (!runner.TryGetUpgradePrice(suggestion.BuildingId, out int cost, out int resortValueGain))
        {
            Close();
            return;
        }

        runner.TryGetBuildingNeed(suggestion.BuildingId, out NeedType need);
        UpgradeSuggestionScreenData data = UpgradeSuggestionPresenter.Build(
            suggestion, need, cost, resortValueGain, ResourceValues.getCoins());

        BuildingVisual visual = FindVisual(data.BuildingId);

        if (nameText != null)
            nameText.SetText(visual != null && !string.IsNullOrEmpty(visual.title) ? visual.title : data.BuildingId);

        if (iconImage != null && visual != null && visual.icon != null)
            iconImage.sprite = visual.icon;

        if (capacityLabelText != null)
            capacityLabelText.SetText(string.Format(capacityLabelFormat, data.NeedTitle));

        if (capacityValueText != null)
            capacityValueText.SetText(string.Format(capacityValueFormat, data.CurrentCapacity, data.TargetCapacity));

        if (costText != null)
            costText.SetText(data.Cost.ToString());

        if (resortValueText != null)
            resortValueText.SetText(string.Format(resortValueFormat, data.ResortValueGain));

        if (upgradeNowButton != null)
            upgradeNowButton.interactable = data.CanConfirm;
    }

    private BuildingVisual FindVisual(string buildingId)
    {
        if (visuals == null)
            return null;

        foreach (BuildingVisual visual in visuals)
        {
            if (visual != null && visual.buildingId == buildingId)
                return visual;
        }

        return null;
    }
}
