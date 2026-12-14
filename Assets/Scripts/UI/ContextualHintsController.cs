using System.Collections.Generic;
using ResortEmpire;
using TMPro;
using UnityEngine;

public sealed class ContextualHintsController : MonoBehaviour
{
    private const string IntroHint = "intro";
    private const string BottleneckHint = "bottleneck";
    private const string UpgradeHint = "upgrade";
    private const string AreaHint = "area";

    // Príznaky žijú v pamäti počas aktuálnej relácie hry.
    private static readonly HashSet<string> ShownHints = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetHintsOnPlaySessionStart()
    {
        ShownHints.Clear();
    }

    [Header("References")]
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private UpgradeSuggestionScreen upgradeScreen;
    [SerializeField] private AreaPurchaseScreenView areaPurchaseScreen;

    [Header("Hint UI")]
    [SerializeField] private GameObject hintContent;
    [SerializeField] private CanvasGroup hintCanvasGroup;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private float visibleSeconds = 6f;

    [Header("English hint text")]
    [SerializeField]
    private string introText =
        "Grow your resort by serving guests. Tap START WAVE to begin.";

    [SerializeField]
    private string bottleneckText =
        "Tap a need to open staff assignment and move a Worker.";

    [SerializeField]
    private string upgradeText =
        "Upgrading a building adds more seats for guests.";

    [SerializeField]
    private string areaText =
        "This area adds a new building, its Need, and one Worker.";

    private bool bottleneckOpportunityUsed;
    private bool bottleneckTimerRunning;
    private float bottleneckElapsed;
    private float hintRemaining;

    public static void ResetForNewGame()
    {
        ShownHints.Clear();
    }

    private void Awake()
    {
        HideHint();

        if (runner == null)
            Debug.LogError("ContextualHintsController nemá priradený SimulationRunner.", this);

        if (hintContent == null || hintText == null)
            Debug.LogError("ContextualHintsController nemá priradený hintContent alebo hintText.", this);
    }

    private void OnEnable()
    {
        if (runner != null)
        {
            runner.NeedStateChanged += OnNeedStateChanged;
            runner.WorkerMoved += OnWorkerMoved;
            runner.GameStateChanged += OnGameStateChanged;
        }

        if (upgradeScreen != null)
            upgradeScreen.UpgradeCompleted += OnUpgradeCompleted;

        if (areaPurchaseScreen != null)
            areaPurchaseScreen.Opened += OnAreaOpened;
    }

    private void OnDisable()
    {
        if (runner != null)
        {
            runner.NeedStateChanged -= OnNeedStateChanged;
            runner.WorkerMoved -= OnWorkerMoved;
            runner.GameStateChanged -= OnGameStateChanged;
        }

        if (upgradeScreen != null)
            upgradeScreen.UpgradeCompleted -= OnUpgradeCompleted;

        if (areaPurchaseScreen != null)
            areaPurchaseScreen.Opened -= OnAreaOpened;
    }

    private void Start()
    {
        if (runner != null && runner.CurrentState == GameState.AwaitingWave)
            ShowOnce(IntroHint, introText);
    }

    private void Update()
    {
        if (hintRemaining > 0f)
        {
            hintRemaining -= Time.unscaledDeltaTime;

            if (hintRemaining <= 0f)
                HideHint();
        }

        if (!bottleneckTimerRunning ||
            runner == null ||
            !runner.CanAdvanceWaveTime)
        {
            return;
        }

        bottleneckElapsed += Time.unscaledDeltaTime;

        if (bottleneckElapsed >= UtilConfig.getBottleneckHintDelaySeconds())
        {
            bottleneckTimerRunning = false;
            ShowOnce(BottleneckHint, bottleneckText);
        }
    }

    private void OnNeedStateChanged(NeedType need, NeedState state)
    {
        if (state != NeedState.Bottleneck ||
            bottleneckOpportunityUsed ||
            ShownHints.Contains(BottleneckHint))
        {
            return;
        }

        // Iba prvý bottleneck v tejto hernej relácii spustí odpočet.
        bottleneckOpportunityUsed = true;
        bottleneckElapsed = 0f;
        bottleneckTimerRunning = true;
    }

    private void OnWorkerMoved(string workerId, string fromBuildingId, string toBuildingId)
    {
        if (bottleneckTimerRunning)
            bottleneckTimerRunning = false;
    }

    private void OnGameStateChanged(GameState state)
    {
        // Pri pozastavení sa odpočet len zastaví cez CanAdvanceWaveTime.
        if (state == GameState.AwaitingWave || state == GameState.AllWavesCompleted)
            bottleneckTimerRunning = false;
    }

    private void OnUpgradeCompleted()
    {
        ShowOnce(UpgradeHint, upgradeText);
    }

    private void OnAreaOpened(string buildingId)
    {
        ShowOnce(AreaHint, areaText);
    }

    private void ShowOnce(string hintId, string message)
    {
        if (!ShownHints.Add(hintId))
            return;

        ShowHint(message);
    }

    private void ShowHint(string message)
    {
        if (hintContent == null || hintText == null)
            return;

        hintText.text = message;
        hintRemaining = Mathf.Max(0.1f, visibleSeconds);

        if (hintCanvasGroup != null)
        {
            hintCanvasGroup.alpha = 1f;
            hintCanvasGroup.interactable = false;
            hintCanvasGroup.blocksRaycasts = false;
        }

        hintContent.SetActive(true);
    }

    private void HideHint()
    {
        hintRemaining = 0f;

        if (hintCanvasGroup != null)
            hintCanvasGroup.alpha = 0f;

        if (hintContent != null)
            hintContent.SetActive(false);
    }
}