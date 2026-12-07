using System.Collections.Generic;
using ResortEmpire;
using UnityEngine;
using System;

public sealed class ScreenFlowController : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private WaveCompleteScreenView waveCompleteScreen;
    [SerializeField] private UpgradeSuggestionScreen upgradeScreen;
    [SerializeField] private AreaPurchaseScreenView areaPurchaseScreen;

    private readonly Queue<string> newlyUnlockedAreas = new();
    private readonly HashSet<string> queuedAreaIds = new();

    private bool postWaveFlowActive;
    private bool waitingForUpgradeScreen;
    private bool waitingForAreaScreen;
    public event Action PostWaveFlowFinished;

    private void OnEnable()
    {
        if (runner == null)
        {
            Debug.LogError("ScreenFlowController nemá priradený SimulationRunner.", this);
            return;
        }

        runner.WaveCompleted += OnWaveCompleted;
        runner.AreaUnlocked += OnAreaUnlocked;

        if (waveCompleteScreen != null)
            waveCompleteScreen.RewardsClaimed += OnRewardsClaimed;

        if (upgradeScreen != null)
            upgradeScreen.Closed += OnUpgradeScreenClosed;

        if (areaPurchaseScreen != null)
            areaPurchaseScreen.Closed += OnAreaScreenClosed;
    }

    private void OnDisable()
    {
        if (runner != null)
        {
            runner.WaveCompleted -= OnWaveCompleted;
            runner.AreaUnlocked -= OnAreaUnlocked;
        }

        if (waveCompleteScreen != null)
            waveCompleteScreen.RewardsClaimed -= OnRewardsClaimed;

        if (upgradeScreen != null)
            upgradeScreen.Closed -= OnUpgradeScreenClosed;

        if (areaPurchaseScreen != null)
            areaPurchaseScreen.Closed -= OnAreaScreenClosed;
    }

    private void OnWaveCompleted(int waveId)
    {
        postWaveFlowActive = true;
        waitingForUpgradeScreen = false;
        waitingForAreaScreen = false;

        newlyUnlockedAreas.Clear();
        queuedAreaIds.Clear();

        // S3 sa zatvára už pri zmene GameState vo WorkerAllocationScreen.
        // S4 sa zobrazí cez jej vlastné prihlásenie na runner.WaveCompleted.
    }

    private void OnAreaUnlocked(string buildingId)
    {
        if (postWaveFlowActive &&
            !string.IsNullOrWhiteSpace(buildingId) &&
            queuedAreaIds.Add(buildingId))
        {
            newlyUnlockedAreas.Enqueue(buildingId);
        }
    }

    private void OnRewardsClaimed()
    {
        if (!postWaveFlowActive)
            return;

        if (upgradeScreen != null && upgradeScreen.TryShow())
        {
            waitingForUpgradeScreen = true;
            return;
        }

        ShowNextUnlockedAreaOrFinish();
    }

    private void OnUpgradeScreenClosed()
    {
        if (!postWaveFlowActive || !waitingForUpgradeScreen)
            return;

        waitingForUpgradeScreen = false;
        ShowNextUnlockedAreaOrFinish();
    }

    private void ShowNextUnlockedAreaOrFinish()
    {
        while (newlyUnlockedAreas.Count > 0)
        {
            string buildingId = newlyUnlockedAreas.Dequeue();

            if (runner.GetAreaState(buildingId) != AreaState.Unlocked ||
                areaPurchaseScreen == null)
            {
                continue;
            }

            areaPurchaseScreen.Open(buildingId);

            if (areaPurchaseScreen.IsOpen)
            {
                waitingForAreaScreen = true;
                return;
            }
        }

        FinishPostWaveFlow();
    }

    private void OnAreaScreenClosed()
    {
        if (!postWaveFlowActive || !waitingForAreaScreen)
            return;

        waitingForAreaScreen = false;
        ShowNextUnlockedAreaOrFinish();
    }

    private void FinishPostWaveFlow()
    {
        bool flowWasActive = postWaveFlowActive;

        postWaveFlowActive = false;
        waitingForUpgradeScreen = false;
        waitingForAreaScreen = false;

        if (flowWasActive)
            PostWaveFlowFinished?.Invoke();
    }
}