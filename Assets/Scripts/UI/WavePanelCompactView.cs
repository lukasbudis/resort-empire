using System.Collections.Generic;
using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Zbalenie panelu vlny. Panel S2 počas vlny zakrýva pravú časť ostrova aj HUD s Coins
// a Energy. Šípka vpravo hore ho zbalí a rozbalí. Zbalený panel nahradí pás hore v strede:
// ikona a obslúžené/spolu pre každý need vlny, farba podľa stavu (BOTTLENECK červená).
// Ťuknutie na need v páse otvorí S3 ako ťuknutie na riadok panelu. Voľba platí aj pre ďalšie
// vlny, nová hra začína s rozbaleným panelom. Všetko vzniká za behu na vlastnom Canvase,
// scéna ani prefaby sa nemenia.
public sealed class WavePanelCompactView : MonoBehaviour
{
    public const string ObjectName = "WavePanelCompactView";
    public const string CollapseLabel = ">";
    public const string ExpandLabel = "<";

    // Nad obrazovkami scény (najviac 10), pod nápovedami (1000).
    private const int SortingOrder = 40;
    private const int MaxItems = 5;
    private const float ItemWidth = 150f;
    private const float BarHeight = 64f;

    private static readonly Vector2 HandleSize = new Vector2(64f, 64f);
    private static readonly Vector2 HandleOnPanel = new Vector2(-14f, -14f);
    private static readonly Vector2 HandleUnderHud = new Vector2(-14f, -120f);
    private static readonly Color PlateColor = new Color(0.07f, 0.09f, 0.16f, 0.85f);
    private static readonly Color InProgressColor = Color.white;
    private static readonly Color BottleneckColor = new Color(1f, 0.36f, 0.36f);
    private static readonly Color RecoveringColor = new Color(0.25f, 0.9f, 0.82f);
    private static readonly Color DoneColor = new Color(0.3f, 0.9f, 0.6f);

    private sealed class Item
    {
        public GameObject Root;
        public RectTransform Rect;
        public Image Icon;
        public TMP_Text Text;
        public NeedType Need;
    }

    private readonly List<Item> items = new List<Item>();
    private NeedsPanel panel;
    private SimulationRunner runner;
    private WorkerAllocationScreen allocationScreen;
    private GameObject handleObject;
    private RectTransform handleRect;
    private TMP_Text handleLabel;
    private GameObject barObject;
    private RectTransform barRect;
    private bool dirty = true;

    public bool IsCollapsed { get; private set; }
    public Button HandleButton { get; private set; }
    public bool IsHandleVisible => handleObject != null && handleObject.activeSelf;
    public bool IsBarVisible => barObject != null && barObject.activeSelf;

    public int VisibleItemCount
    {
        get
        {
            int count = 0;
            foreach (Item item in items)
            {
                if (item.Root.activeSelf)
                    count++;
            }

            return count;
        }
    }

    public string GetItemText(int index) => items[index].Text.text;
    public Color GetItemColor(int index) => items[index].Text.color;
    public Button GetItemButton(int index) => items[index].Root.GetComponent<Button>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return;

        NeedsPanel needsPanel = null;
        SimulationRunner simulationRunner = null;
        WorkerAllocationScreen allocation = null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == ObjectName)
                return;
            if (needsPanel == null)
                needsPanel = root.GetComponentInChildren<NeedsPanel>(true);
            if (simulationRunner == null)
                simulationRunner = root.GetComponentInChildren<SimulationRunner>(true);
            if (allocation == null)
                allocation = root.GetComponentInChildren<WorkerAllocationScreen>(true);
        }

        if (needsPanel == null || simulationRunner == null)
            return;

        var owner = new GameObject(ObjectName, typeof(RectTransform));
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.AddComponent<WavePanelCompactView>().Setup(needsPanel, simulationRunner, allocation);
    }

    private void Setup(NeedsPanel needsPanel, SimulationRunner simulationRunner, WorkerAllocationScreen allocation)
    {
        panel = needsPanel;
        runner = simulationRunner;
        allocationScreen = allocation;

        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        BuildHandle();
        BuildBar();

        runner.Ticked += MarkDirty;
        Apply();
    }

    private void OnDestroy()
    {
        if (runner != null)
            runner.Ticked -= MarkDirty;
    }

    private void MarkDirty() => dirty = true;

    public void Toggle()
    {
        IsCollapsed = !IsCollapsed;
        dirty = true;
        Apply();
    }

    private void Update() => Apply();

    // Stav sa odvodzuje každý snímok z hry, takže nezáleží na poradí odberateľov udalostí.
    private void Apply()
    {
        if (runner == null || panel == null)
            return;

        bool waveActive = runner.CurrentState.HasActiveWave();
        bool allocationOpen = allocationScreen != null && allocationScreen.IsOpen;
        bool collapsed = waveActive && IsCollapsed;

        if (panel.IsHidden != collapsed)
            panel.SetHidden(collapsed);

        bool showHandle = waveActive && !allocationOpen;
        if (handleObject.activeSelf != showHandle)
            handleObject.SetActive(showHandle);

        handleRect.anchoredPosition = IsCollapsed ? HandleUnderHud : HandleOnPanel;
        handleLabel.SetText(IsCollapsed ? ExpandLabel : CollapseLabel);

        bool showBar = collapsed && !allocationOpen;
        if (barObject.activeSelf != showBar)
        {
            barObject.SetActive(showBar);
            dirty = true;
        }

        if (showBar && dirty)
            RenderBar();
    }

    private void RenderBar()
    {
        dirty = false;
        NeedsPanelData data = runner.GetNeedsPanelData();
        int count = data?.Rows == null ? 0 : Mathf.Min(data.Rows.Count, MaxItems);

        barRect.sizeDelta = new Vector2(count * ItemWidth + 20f, BarHeight);

        for (int index = 0; index < items.Count; index++)
        {
            Item item = items[index];
            bool used = index < count;

            if (item.Root.activeSelf != used)
                item.Root.SetActive(used);
            if (!used)
                continue;

            NeedRowData row = data.Rows[index];
            item.Need = row.Need;
            item.Rect.anchoredPosition = new Vector2((index - (count - 1) / 2f) * ItemWidth, 0f);
            item.Icon.sprite = panel.GetIcon(row.Need);
            item.Icon.enabled = item.Icon.sprite != null;
            item.Text.SetText($"{row.Served}/{row.Total}");
            item.Text.color = GetColor(row.Status);
        }
    }

    private static Color GetColor(NeedRowStatus status)
    {
        switch (status)
        {
            case NeedRowStatus.Bottleneck: return BottleneckColor;
            case NeedRowStatus.Recovering: return RecoveringColor;
            case NeedRowStatus.Done: return DoneColor;
            default: return InProgressColor;
        }
    }

    private void BuildHandle()
    {
        handleObject = new GameObject("Handle", typeof(RectTransform));
        handleRect = (RectTransform)handleObject.transform;
        handleRect.SetParent(transform, false);
        handleRect.anchorMin = handleRect.anchorMax = handleRect.pivot = new Vector2(1f, 1f);
        handleRect.sizeDelta = HandleSize;
        handleRect.anchoredPosition = HandleOnPanel;

        var plate = handleObject.AddComponent<Image>();
        plate.color = PlateColor;
        HandleButton = handleObject.AddComponent<Button>();
        HandleButton.targetGraphic = plate;
        HandleButton.onClick.AddListener(Toggle);

        handleLabel = CreateText(handleRect, 40f, TextAlignmentOptions.Center);
        handleLabel.rectTransform.anchorMin = Vector2.zero;
        handleLabel.rectTransform.anchorMax = Vector2.one;
        handleLabel.rectTransform.offsetMin = handleLabel.rectTransform.offsetMax = Vector2.zero;
        handleLabel.SetText(CollapseLabel);
    }

    private void BuildBar()
    {
        barObject = new GameObject("NeedsBar", typeof(RectTransform));
        barRect = (RectTransform)barObject.transform;
        barRect.SetParent(transform, false);
        barRect.anchorMin = barRect.anchorMax = barRect.pivot = new Vector2(0.5f, 1f);
        barRect.anchoredPosition = new Vector2(0f, -14f);
        barRect.sizeDelta = new Vector2(MaxItems * ItemWidth + 20f, BarHeight);
        barObject.AddComponent<Image>().color = PlateColor;

        for (int index = 0; index < MaxItems; index++)
        {
            var item = new Item { Root = new GameObject("Need" + index, typeof(RectTransform)) };
            item.Rect = (RectTransform)item.Root.transform;
            item.Rect.SetParent(barRect, false);
            item.Rect.sizeDelta = new Vector2(ItemWidth, BarHeight);

            // Priehľadná plocha cez celú položku berie ťuknutie.
            var hit = item.Root.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            var button = item.Root.AddComponent<Button>();
            button.targetGraphic = hit;
            Item captured = item;
            button.onClick.AddListener(() => panel.OpenAllocation(captured.Need));

            var iconObject = new GameObject("Icon", typeof(RectTransform));
            var iconRect = (RectTransform)iconObject.transform;
            iconRect.SetParent(item.Rect, false);
            iconRect.sizeDelta = new Vector2(44f, 44f);
            iconRect.anchoredPosition = new Vector2(-46f, 0f);
            item.Icon = iconObject.AddComponent<Image>();
            item.Icon.preserveAspect = true;
            item.Icon.raycastTarget = false;

            item.Text = CreateText(item.Rect, 32f, TextAlignmentOptions.MidlineLeft);
            item.Text.rectTransform.sizeDelta = new Vector2(100f, BarHeight);
            item.Text.rectTransform.anchoredPosition = new Vector2(30f, 0f);

            items.Add(item);
        }

        barObject.SetActive(false);
    }

    private TMP_Text CreateText(RectTransform parent, float size, TextAlignmentOptions alignment)
    {
        var textObject = new GameObject("Text", typeof(RectTransform));
        textObject.transform.SetParent(parent, false);
        var text = textObject.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = panel != null ? panel.Font : null;
        if (font != null)
            text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        text.enableWordWrapping = false;
        return text;
    }
}
