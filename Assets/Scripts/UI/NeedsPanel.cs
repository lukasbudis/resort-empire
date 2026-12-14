using System;
using ResortEmpire;
using TMPro;
using UnityEngine;

[Serializable]
public class NeedVisual
{
    public NeedType need;
    public string title;
    public Sprite icon;
    public string bottleneckWarning;
}

// S2 panel: visible only while a wave runs, shows the needs of that wave (FR-35, FR-36).
// No satisfaction score during the wave (NFR-04).
// This component sits on an always active object; only `content` is shown or hidden,
// so the panel keeps listening to the runner while hidden.
public class NeedsPanel : MonoBehaviour
{
    [SerializeField] private SimulationRunner runner;
    [SerializeField] private GameObject content;
    [SerializeField] private TMP_Text headerText;
    [SerializeField] private string headerFormat = NeedsPanelPresenter.InProgressHeaderFormat;
    [SerializeField] private string allGuestsArrivedFormat = NeedsPanelPresenter.AllGuestsArrivedHeaderFormat;

    // FR-37: tapping a need opens S3 for the building that serves it.
    [SerializeField] private WorkerAllocationScreen allocationScreen;

    // FR-41: bublina s chýbajúcou Energy nad tlačidlom Speed Up.
    [SerializeField] private EnergyShortagePopup energyPopup;

    // Exactly NeedsPanelPresenter.MaxRows slots, placed in the prefab in display order.
    [SerializeField] private NeedRow[] slots = new NeedRow[NeedsPanelPresenter.MaxRows];
    [SerializeField] private NeedVisual[] visuals =
    {
        new() { need = NeedType.Rooms, title = "Rooms", bottleneckWarning = "Reception Queue Growing" },
        new() { need = NeedType.Drinks, title = "Drinks", bottleneckWarning = "Beach Bar Queue Growing" },
        new() { need = NeedType.Food, title = "Food", bottleneckWarning = "Restaurant Queue Growing" },
        new() { need = NeedType.Relax, title = "Relax", bottleneckWarning = "Pool Queue Growing" },
        new() { need = NeedType.OceanView, title = "Ocean View", bottleneckWarning = "Bungalows Queue Growing" }
    };

    private bool dirty;

    // Skrytý panel beží ďalej, len ho nie je vidno a neberie ťuknutia, takže je vidno ostrov
    // a HUD. O skrytí rozhoduje WavePanelCompactView (šípka vpravo hore).
    private CanvasGroup contentGroup;

    public bool IsHidden { get; private set; }

    public TMP_FontAsset Font => headerText != null ? headerText.font : null;

    public Sprite GetIcon(NeedType need)
    {
        foreach (NeedVisual visual in visuals)
        {
            if (visual != null && visual.need == need)
                return visual.icon;
        }

        return null;
    }

    // To isté ako ťuknutie na riadok needu: otvorí S3 pre jeho budovu.
    public void OpenAllocation(NeedType need) => OnNeedTapped(need);

    public void SetHidden(bool hidden)
    {
        IsHidden = hidden;

        if (content == null)
            return;

        if (contentGroup == null && !content.TryGetComponent(out contentGroup))
            contentGroup = content.AddComponent<CanvasGroup>();

        contentGroup.alpha = hidden ? 0f : 1f;
        contentGroup.interactable = !hidden;
        contentGroup.blocksRaycasts = !hidden;

        if (hidden && energyPopup != null)
            energyPopup.Hide();
    }

    // Testovací náhľad Speed Up (ContextMenu): mení len vzhľad riadku s needom previewNeed,
    // nikdy nespustí boost ani nezmení Energy.
    private SpeedUpDisplay? previewDisplay;
    private NeedType previewNeed;
    private float previewBoostSeconds;
    private int previewStartFrame;

    private void OnEnable()
    {
        foreach (NeedRow slot in slots)
        {
            if (slot == null)
                continue;

            slot.Tapped += OnNeedTapped;
            slot.SpeedUpTapped += OnSpeedUpTapped;
        }

        ResourceValues.OnEnergyChanged += OnEnergyChanged;

        if (runner == null)
        {
            Debug.LogError("NeedsPanel nemá priradený SimulationRunner.", this);
            return;
        }

        runner.GameStateChanged += OnGameStateChanged;
        runner.WorkerMoved += OnWorkerMoved;
        runner.Ticked += MarkDirty;

        OnGameStateChanged(runner.CurrentState);
    }

    private void OnDisable()
    {
        foreach (NeedRow slot in slots)
        {
            if (slot == null)
                continue;

            slot.Tapped -= OnNeedTapped;
            slot.SpeedUpTapped -= OnSpeedUpTapped;
        }

        ResourceValues.OnEnergyChanged -= OnEnergyChanged;

        if (runner == null)
            return;

        runner.GameStateChanged -= OnGameStateChanged;
        runner.WorkerMoved -= OnWorkerMoved;
        runner.Ticked -= MarkDirty;
    }

    private void OnValidate()
    {
        if (slots == null || slots.Length != NeedsPanelPresenter.MaxRows)
            Debug.LogError($"NeedsPanel musí mať presne {NeedsPanelPresenter.MaxRows} slotov.", this);
    }

    private void OnGameStateChanged(GameState state)
    {
        bool waveActive = state.HasActiveWave();

        if (content != null)
            content.SetActive(waveActive);

        if (waveActive)
        {
            Render();
        }
        else
        {
            dirty = false;
            previewDisplay = null;

            if (energyPopup != null)
                energyPopup.Hide();
        }
    }

    // FR-39, FR-41: boost sa spustí, alebo bublina ukáže, koľko Energy chýba. Obsluha beží ďalej.
    private void OnSpeedUpTapped(NeedType need, RectTransform button)
    {
        if (runner == null)
            return;

        if (previewDisplay == SpeedUpDisplay.Offer && need == previewNeed)
        {
            OnPreviewSpeedUpTapped(need, button);
            return;
        }

        BoostResult result = runner.TryStartBoost(need);

        if (energyPopup != null)
        {
            if (result == BoostResult.NotEnoughEnergy)
                energyPopup.Show(need, button, UtilConfig.getSpeedUpCost(), ResourceValues.getEnergy());
            else
                energyPopup.Hide();
        }

        if (result == BoostResult.Unavailable)
            Debug.Log($"Speed Up pre {need} teraz nie je dostupný.", this);

        // Started: tlačidlo sa hneď zmení na odpočet. AlreadyUsed a Unavailable: tlačidlo zmizne.
        Render();
    }

    private void OnEnergyChanged(int energy)
    {
        if (energyPopup != null)
            energyPopup.OnEnergyChanged(UtilConfig.getSpeedUpCost(), energy);
    }

    private void OnNeedTapped(NeedType need)
    {
        if (allocationScreen == null)
        {
            Debug.LogError("NeedsPanel nemá priradenú obrazovku S3.", this);
            return;
        }

        allocationScreen.Open(need);
    }

    private void MarkDirty()
    {
        dirty = true;
    }

    private void OnWorkerMoved(string workerId, string fromBuildingId, string toBuildingId)
    {
        // S3 can move a worker while the simulation is paused, between ticks.
        Render();
    }

    // Several ticks can run in one frame; the panel redraws at most once per frame.
    private void LateUpdate()
    {
        // Odpočet náhľadu beží v reálnom čase; po skončení sa riadok vráti do skutočného stavu.
        // Prvý snímok po spustení sa neráta: kontextové menu v editore zastaví hru a ďalší
        // snímok by dostal celý čas, kým bolo menu otvorené.
        if (previewDisplay == SpeedUpDisplay.Running)
        {
            if (Time.frameCount > previewStartFrame + 1)
                previewBoostSeconds -= Time.unscaledDeltaTime;

            if (previewBoostSeconds <= 0f)
                previewDisplay = null;

            dirty = true;
        }

        if (!dirty)
            return;

        dirty = false;
        Render();
    }

    private void Render()
    {
        NeedsPanelData data = runner != null ? runner.GetNeedsPanelData() : null;

        if (data == null)
            return;

        if (headerText != null)
            headerText.SetText(NeedsPanelPresenter.FormatHeader(data.WaveId, runner.AllGuestsArrived,
                headerFormat, allGuestsArrivedFormat));

        int speedUpCost = UtilConfig.getSpeedUpCost();

        for (int i = 0; i < slots.Length; i++)
        {
            NeedRow slot = slots[i];

            if (slot == null)
                continue;

            bool used = i < data.Rows.Count;

            // Rows sit at the top of a fixed-height container, so hiding a slot
            // never moves the header or the footer.
            if (slot.gameObject.activeSelf != used)
                slot.gameObject.SetActive(used);

            if (used)
            {
                var row = data.Rows[i];

                if (previewDisplay.HasValue && row.Need == previewNeed)
                    row = NeedsPanelPresenter.ApplySpeedUpPreview(row, previewDisplay.Value, previewBoostSeconds);

                slot.Bind(row, FindVisual(row.Need), GetStaffing(row.Need), speedUpCost);
            }
        }
    }

    private bool? GetStaffing(NeedType need)
    {
        string buildingId = runner.GetBuildingIdForNeed(need);
        var assignments = runner.WorkerAssignments;
        if (buildingId == null || assignments == null || !assignments.TryGetValue(buildingId, out var workerId))
            return null;

        return workerId != null;
    }

    // Testovacia akcia: Energy na vyskúšanie boostu v Play mode (initial_energy je 0).
    [ContextMenu("Test: pridaj 3 Energy")]
    private void TestAddEnergy()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("Energy možno pridať len v Play mode.", this);
            return;
        }

        ResourceValues.addEnergy(3);
    }

    // Skutočne odpočíta všetku Energy (rovnaká cesta ako platba za boost), do konca Play mode.
    [ContextMenu("Test: vynuluj Energy")]
    private void TestClearEnergy()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("Energy možno vynulovať len v Play mode.", this);
            return;
        }

        ResourceValues.subtractsEnergy(ResourceValues.getEnergy());
    }

    // Náhľady nižšie sú len vizuálne: boost sa nespustí, Energy sa neodpočíta
    // a po náhľade sa dá boost na budove v tejto vlne stále použiť.
    [ContextMenu("Test: náhľad Speed Up (1. riadok)")]
    private void TestPreviewOffer() => StartPreview(SpeedUpDisplay.Offer);

    [ContextMenu("Test: náhľad odpočtu (1. riadok)")]
    private void TestPreviewRunning() => StartPreview(SpeedUpDisplay.Running);

    [ContextMenu("Test: bublina nad Speed Up (1. riadok)")]
    private void TestPreviewPopup()
    {
        if (!TryGetFirstRow(out NeedType need) || energyPopup == null || slots[0] == null)
            return;

        int cost = UtilConfig.getSpeedUpCost();
        int energy = ResourceValues.getEnergy();

        // Keď Energy stačí, bublina ukáže plnú cenu, aby sa dala pozrieť vždy.
        if (EnergyShortageNotice.GetMissingEnergy(cost, energy) == 0)
            energy = 0;

        energyPopup.Show(need, slots[0].SpeedUpAnchor, cost, energy);
    }

    [ContextMenu("Test: zruš náhľad")]
    private void TestClearPreview()
    {
        previewDisplay = null;

        if (energyPopup != null)
            energyPopup.Hide();

        if (Application.isPlaying)
            Render();
    }

    private void StartPreview(SpeedUpDisplay display)
    {
        if (!TryGetFirstRow(out NeedType need))
            return;

        previewNeed = need;
        previewDisplay = display;
        previewBoostSeconds = display == SpeedUpDisplay.Running ? UtilConfig.getBoostDuration() : 0f;
        previewStartFrame = Time.frameCount;
        Render();
    }

    // Ťuknutie na tlačidlo v náhľade: bez Energy ukáže bublinu, inak len odpočet náhľadu.
    private void OnPreviewSpeedUpTapped(NeedType need, RectTransform button)
    {
        int cost = UtilConfig.getSpeedUpCost();

        if (!ResourceValues.canSubtractsEnergy(cost))
        {
            if (energyPopup != null)
                energyPopup.Show(need, button, cost, ResourceValues.getEnergy());

            return;
        }

        if (energyPopup != null)
            energyPopup.Hide();

        StartPreview(SpeedUpDisplay.Running);
    }

    private bool TryGetFirstRow(out NeedType need)
    {
        need = default;
        NeedsPanelData data = Application.isPlaying && runner != null ? runner.GetNeedsPanelData() : null;

        if (data == null || data.Rows.Count == 0)
        {
            Debug.LogError("Náhľad funguje len v Play mode počas vlny.", this);
            return false;
        }

        need = data.Rows[0].Need;
        return true;
    }

    private NeedVisual FindVisual(NeedType need)
    {
        foreach (NeedVisual visual in visuals)
        {
            if (visual != null && visual.need == need)
                return visual;
        }

        return null;
    }
}
