using System.Collections;
using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Nápovedy prvého hrania (NFR-09, SCRUM-185). Tenký view nad FirstPlayHints: rozhodovanie
// je v Simulation, tu sa len posielajú udalosti hry a vykresľuje text.
// Objekt sa vytvorí sám v každej scéne so SimulationRunner-om (aj po New Game, ktorá scénu
// načíta znova), takže scéna ani prefaby sa nemenia. Vlastný Canvas nemá GraphicRaycaster
// a text ani pozadie nie sú raycast target: nápoveda nikdy neblokuje dotyk.
public sealed class HintOverlay : MonoBehaviour
{
    private const int SortingOrder = 1000;
    private const float PanelWidth = 860f;
    private const float BottleneckPanelWidth = 740f;
    private const float FontSize = 34f;

    private static readonly Color PanelColor = new Color(0.07f, 0.09f, 0.16f, 0.88f);
    private static readonly Color TextColor = new Color(1f, 0.98f, 0.92f, 1f);

    private SimulationRunner runner;
    private UpgradeSuggestionScreen upgradeScreen;
    private AreaPurchaseScreenView areaScreen;
    private WorkerAllocationScreen workerScreen;

    private FirstPlayHints hints;
    private RectTransform panel;
    private TextMeshProUGUI label;
    private float hideAt;
    private bool ready;
    private bool upgradeVisible;
    private bool areaVisible;
    private bool workerVisible;

    public FirstPlayHint CurrentHint => hints?.Current ?? FirstPlayHint.None;
    public string CurrentText => panel != null && panel.gameObject.activeSelf ? label.text : string.Empty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SimulationRunner sceneRunner = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<HintOverlay>(true) != null)
                return;

            if (sceneRunner == null)
                sceneRunner = root.GetComponentInChildren<SimulationRunner>(true);
        }

        if (sceneRunner == null)
            return;

        var owner = new GameObject(nameof(HintOverlay));
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<HintOverlay>().runner = sceneRunner;
    }

    private IEnumerator Start()
    {
        if (runner == null)
            runner = FindFirstObjectByType<SimulationRunner>();

        if (runner == null || !runner.isActiveAndEnabled)
        {
            enabled = false;
            yield break;
        }

        upgradeScreen = FindFirstObjectByType<UpgradeSuggestionScreen>(FindObjectsInactive.Include);
        areaScreen = FindFirstObjectByType<AreaPurchaseScreenView>(FindObjectsInactive.Include);
        workerScreen = FindFirstObjectByType<WorkerAllocationScreen>(FindObjectsInactive.Include);

        BuildUi();

        hints = new FirstPlayHints(UtilConfig.getBottleneckHintDelay);
        hints.CurrentChanged += Render;

        runner.GameStateChanged += hints.OnGameStateChanged;
        runner.NeedStateChanged += OnNeedStateChanged;
        runner.Ticked += hints.OnTick;
        runner.WorkerMoved += OnWorkerMoved;

        // Jeden snímok počkáme, aby prebehli Start() ostatných objektov (aj obnova uloženej hry).
        yield return null;

        ready = true;
        hints.OnGameReady(runner.CurrentState, runner.ActiveWaveId, runner.LastWaveResult != null);
    }

    private void OnDestroy()
    {
        if (runner != null && hints != null)
        {
            runner.GameStateChanged -= hints.OnGameStateChanged;
            runner.NeedStateChanged -= OnNeedStateChanged;
            runner.Ticked -= hints.OnTick;
            runner.WorkerMoved -= OnWorkerMoved;
        }
    }

    private void OnNeedStateChanged(NeedType need, NeedState state) => hints.OnNeedStateChanged(state);

    private void OnWorkerMoved(string workerId, string fromBuildingId, string toBuildingId) => hints.OnWorkerMoved();

    private void Update()
    {
        if (!ready)
            return;

        bool upgradeNow = upgradeScreen != null && upgradeScreen.IsOpen;
        if (upgradeNow != upgradeVisible)
        {
            upgradeVisible = upgradeNow;
            hints.OnUpgradeScreenVisibilityChanged(upgradeNow);
        }

        bool areaNow = areaScreen != null && areaScreen.IsOpen;
        if (areaNow != areaVisible)
        {
            areaVisible = areaNow;
            hints.OnAreaScreenVisibilityChanged(areaNow);
        }

        bool workerNow = workerScreen != null && workerScreen.IsOpen;
        if (workerNow != workerVisible)
        {
            workerVisible = workerNow;
            if (workerNow)
                hints.OnWorkerScreenOpened();
        }

        if (hints.Current != FirstPlayHint.None && Time.unscaledTime >= hideAt)
            hints.Dismiss();
    }

    private void Render(FirstPlayHint hint)
    {
        if (hint == FirstPlayHint.None)
        {
            panel.gameObject.SetActive(false);
            return;
        }

        label.text = FirstPlayHints.GetText(hint);
        Place(hint);
        panel.gameObject.SetActive(true);
        hideAt = Time.unscaledTime + FirstPlayHints.ResolveDisplaySeconds(UtilConfig.getHintDuration());
    }

    // Pozície v referenčnom rozlíšení 1920 × 1080, overené na snímkach 852 × 393 (2×):
    // nezakrývajú HUD, tlačidlo Start Wave ani hlavné tlačidlá S2, S5 a S9.
    private void Place(FirstPlayHint hint)
    {
        switch (hint)
        {
            case FirstPlayHint.FirstBottleneck:
                // S2 zaberá pravú časť obrazovky: dole vľavo na mape, vedľa tlačidla fast mode.
                SetAnchor(new Vector2(0f, 0f), new Vector2(260f, 30f), BottleneckPanelWidth);
                break;
            case FirstPlayHint.FirstUpgrade:
                // Pod kartou S5, nad okrajom obrazovky.
                SetAnchor(new Vector2(0.5f, 0f), new Vector2(0f, 10f), PanelWidth);
                break;
            case FirstPlayHint.FirstArea:
                // Medzi nadpisom S9 a kartou oblasti.
                SetAnchor(new Vector2(0.5f, 1f), new Vector2(0f, -150f), PanelWidth);
                break;
            default:
                // S1: dole v strede, naľavo od tlačidla Start Wave.
                SetAnchor(new Vector2(0.5f, 0f), new Vector2(0f, 30f), PanelWidth);
                break;
        }
    }

    private void SetAnchor(Vector2 anchor, Vector2 position, float width)
    {
        panel.anchorMin = anchor;
        panel.anchorMax = anchor;
        panel.pivot = anchor;
        panel.sizeDelta = new Vector2(width, panel.sizeDelta.y);
        panel.anchoredPosition = position;
    }

    private void BuildUi()
    {
        var canvasObject = new GameObject("HintCanvas", typeof(RectTransform));
        canvasObject.transform.SetParent(transform, false);

        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        var scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var panelObject = new GameObject("HintPanel", typeof(RectTransform));
        panelObject.transform.SetParent(canvasObject.transform, false);
        panel = (RectTransform)panelObject.transform;
        panel.sizeDelta = new Vector2(PanelWidth, 0f);

        var background = panelObject.AddComponent<Image>();
        background.color = PanelColor;
        background.raycastTarget = false;

        var layout = panelObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(32, 32, 20, 20);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        var fitter = panelObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var labelObject = new GameObject("HintText", typeof(RectTransform));
        labelObject.transform.SetParent(panelObject.transform, false);
        label = labelObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        label.fontSize = FontSize;
        label.color = TextColor;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.Normal;

        TMP_FontAsset font = FindGameFont();
        if (font != null)
            label.font = font;

        panelObject.SetActive(false);
    }

    // Písmo hry z existujúceho textu v scéne (Fredoka), inak predvolené písmo TMP.
    private static TMP_FontAsset FindGameFont()
    {
        TMP_FontAsset fallback = null;
        foreach (TMP_Text text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (text.font == null)
                continue;
            if (text.font.name.Contains("Fredoka"))
                return text.font;
            fallback ??= text.font;
        }
        return fallback;
    }
}
