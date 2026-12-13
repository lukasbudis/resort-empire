using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System;

public sealed class AreaPurchaseScreenView : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private GameObject content;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text needText;
    [SerializeField] private TMP_Text workerText;
    [SerializeField] private TMP_Text costText;
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private Button unlockButton;
    [SerializeField] private Button laterButton;

    [Header("English UI text")]
    [SerializeField] private string titleFormat = "{0} Area";
    [SerializeField] private string needFormat = "Adds: {0} Demand";
    [SerializeField] private string workerFormat = "+1 Worker";
    [SerializeField] private string costFormat = "{0} Coins";
    [SerializeField] private string missingCoinsFormat = MissingCoinsText.DefaultFormat;
    [SerializeField] private string unavailableMessage = "This area cannot be purchased right now.";

    private string buildingId;
    public event Action Closed;
    public bool IsOpen => !string.IsNullOrEmpty(buildingId);

    private void Awake()
    {
        if (content != null)
            content.SetActive(false);
    }

    private void OnEnable()
    {
        if (unlockButton != null)
            unlockButton.onClick.AddListener(Unlock);
        if (laterButton != null)
            laterButton.onClick.AddListener(Later);

        // SCRUM-183: chýbajúce Coins sa prepočítajú pri každej zmene a štart vlny S9 zavrie.
        ResourceValues.OnCoinsChanged += OnCoinsChanged;
        if (runner != null)
            runner.GameStateChanged += OnGameStateChanged;
    }

    private void OnDisable()
    {
        if (unlockButton != null)
            unlockButton.onClick.RemoveListener(Unlock);
        if (laterButton != null)
            laterButton.onClick.RemoveListener(Later);

        ResourceValues.OnCoinsChanged -= OnCoinsChanged;
        if (runner != null)
            runner.GameStateChanged -= OnGameStateChanged;
    }

    private void OnCoinsChanged(int coins)
    {
        if (IsOpen)
            Refresh();
    }

    // A purchase is possible only in AWAITING_WAVE; a starting wave closes S9 as Later does.
    private void OnGameStateChanged(GameState state)
    {
        if (IsOpen && state != GameState.AwaitingWave)
            Later();
    }

    // Connect ConstructionSiteView.onSiteTapped to this string method.
    public void Open(string areaBuildingId)
    {
        if (runner == null || content == null || string.IsNullOrWhiteSpace(areaBuildingId))
        {
            Debug.LogError("AreaPurchaseScreenView is missing a reference or building ID.", this);
            return;
        }

        if (runner.CurrentState != GameState.AwaitingWave ||
            runner.GetAreaState(areaBuildingId) != AreaState.Unlocked)
        {
            return;
        }

        buildingId = areaBuildingId;
        runner.OpenAreaOffer(buildingId);
        Refresh();
        content.SetActive(true);
    }

    private void Refresh()
    {
        global::BuildingsConfig building = global::UtilConfig.getBuildingsById(buildingId);
        int cost = global::UtilConfig.getBuildingUnlockCost(buildingId);

        if (building == null || cost < 0)
        {
            if (titleText != null)
                titleText.text = string.Format(titleFormat, buildingId);
            if (needText != null)
                needText.text = string.Empty;
            if (workerText != null)
                workerText.text = string.Empty;
            if (costText != null)
                costText.text = string.Empty;
            if (messageText != null)
                messageText.text = unavailableMessage;
            if (unlockButton != null)
                unlockButton.interactable = false;
            return;
        }

        if (titleText != null)
            titleText.text = string.Format(titleFormat, buildingId);
        if (needText != null)
            needText.text = string.Format(needFormat, FormatNeed(building.need));
        if (workerText != null)
            workerText.text = workerFormat;
        AreaPurchaseScreenData data = AreaPurchasePresenter.Build(
            cost, global::ResourceValues.getCoins(), runner.CurrentState == GameState.AwaitingWave);

        if (costText != null)
            costText.text = string.Format(costFormat, data.Cost);
        if (messageText != null)
            messageText.text = MissingCoinsText.Format(data.MissingCoins, missingCoinsFormat);
        if (unlockButton != null)
            unlockButton.interactable = data.CanConfirm;
    }

    private void Unlock()
    {
        if (runner == null || string.IsNullOrEmpty(buildingId))
            return;

        if (runner.TryBuyArea(buildingId))
        {
            Hide();
            return;
        }

        int cost = global::UtilConfig.getBuildingUnlockCost(buildingId);
        int currentCoins = global::ResourceValues.getCoins();

        if (messageText != null && cost >= 0 && currentCoins < cost)
            messageText.text = MissingCoinsText.Format(MissingCoinsText.GetMissing(cost, currentCoins), missingCoinsFormat);
        else if (messageText != null)
            messageText.text = unavailableMessage;
    }

    private void Later()
    {
        if (runner != null && !string.IsNullOrEmpty(buildingId))
            runner.CloseAreaOffer(buildingId);

        Hide();
    }

    private void Hide()
    {
        if (content != null)
            content.SetActive(false);

        buildingId = null;
        Closed?.Invoke();
    }

    private static string FormatNeed(string need)
    {
        if (string.IsNullOrWhiteSpace(need))
            return "New";

        string label = need.Replace('_', ' ');
        return char.ToUpperInvariant(label[0]) + label.Substring(1);
    }
}
