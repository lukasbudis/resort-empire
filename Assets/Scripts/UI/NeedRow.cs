using System;
using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One need row in S2 (FR-36). Only displays NeedRowData, all decisions are in NeedsPanelPresenter.
// The row has a fixed height; nothing here is switched with SetActive, so the layout never moves.
public class NeedRow : MonoBehaviour
{
    [Header("Obsah")]
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text staffingText;

    // Image Type = Filled, Fill Method = Horizontal.
    [SerializeField] private Image progressFill;

    [Header("Varovanie pri bottlenecku (FR-37)")]
    [SerializeField] private CanvasGroup warningGroup;
    [SerializeField] private TMP_Text warningText;

    [Header("Rám a prémiový need (Ocean View)")]
    [SerializeField] private Image frame;
    [SerializeField] private CanvasGroup premiumDecor;
    [SerializeField] private Color frameColor = new(0.36f, 0.20f, 0.11f);
    [SerializeField] private Color bottleneckFrameColor = new(0.94f, 0.27f, 0.27f);
    [SerializeField] private Color premiumFrameColor = new(0.88f, 0.65f, 0.15f);

    [Header("Farby stavov")]
    [SerializeField] private Color inProgressColor = new(0.96f, 0.62f, 0.04f);
    [SerializeField] private Color bottleneckColor = new(0.94f, 0.27f, 0.27f);
    [SerializeField] private Color recoveringColor = new(0.08f, 0.72f, 0.65f);
    [SerializeField] private Color doneColor = new(0.06f, 0.73f, 0.51f);

    [Header("Texty stavov (NFR-06: anglicky)")]
    [SerializeField] private string bottleneckLabel = "BOTTLENECK";
    [SerializeField] private string recoveringLabel = "RECOVERING";

    [Header("Ťuknutie otvorí S3 (FR-37)")]
    [SerializeField] private Button tapButton;

    // Druhý riadok vpravo. Tlačidlo je dieťa riadku, takže ťuknutie naň S3 neotvorí.
    [Header("Speed Up (FR-39)")]
    [SerializeField] private CanvasGroup speedUpGroup;
    [SerializeField] private Button speedUpButton;
    [SerializeField] private TMP_Text speedUpCostText;
    [SerializeField] private CanvasGroup boostTimerGroup;
    [SerializeField] private TMP_Text boostTimerText;
    [SerializeField] private string boostTimerFormat = "{0}s";

    private NeedType need;
    private bool bound;

    public event Action<NeedType> Tapped;

    // (need, tlačidlo): bublina pri nedostatku Energy vychádza z tlačidla.
    public event Action<NeedType, RectTransform> SpeedUpTapped;

    // Miesto tlačidla Speed Up, aj keď je skryté (bublina sa ukladá nad neho).
    public RectTransform SpeedUpAnchor => speedUpButton != null ? (RectTransform)speedUpButton.transform : null;

    private void Awake()
    {
        if (tapButton != null)
            tapButton.onClick.AddListener(OnTapped);

        if (speedUpButton != null)
            speedUpButton.onClick.AddListener(OnSpeedUpTapped);
    }

    private void OnDestroy()
    {
        if (tapButton != null)
            tapButton.onClick.RemoveListener(OnTapped);

        if (speedUpButton != null)
            speedUpButton.onClick.RemoveListener(OnSpeedUpTapped);
    }

    private void OnTapped()
    {
        if (bound)
            Tapped?.Invoke(need);
    }

    private void OnSpeedUpTapped()
    {
        if (bound)
            SpeedUpTapped?.Invoke(need, (RectTransform)speedUpButton.transform);
    }

    public void Bind(NeedRowData data, NeedVisual visual, bool? hasWorker = null, int speedUpCost = 0)
    {
        need = data.Need;
        bound = true;

        Color color = GetColor(data.Status);

        if (icon != null)
        {
            icon.sprite = visual?.icon;
            icon.color = color;
        }

        if (titleText != null)
            titleText.SetText(visual != null ? visual.title : data.Need.ToString());

        if (staffingText != null)
            staffingText.SetText(hasWorker switch { true => "STAFFED", false => "EMPTY", null => string.Empty });

        if (countText != null)
        {
            countText.SetText($"{data.Served}/{data.Total}");
            countText.color = color;
        }

        if (statusText != null)
        {
            statusText.SetText(GetLabel(data.Status));
            statusText.color = color;
        }

        if (progressFill != null)
        {
            progressFill.fillAmount = data.Progress;
            progressFill.color = color;
        }

        bool showWarning = data.Status == NeedRowStatus.Bottleneck;

        if (warningGroup != null)
            warningGroup.alpha = showWarning ? 1f : 0f;

        if (warningText != null)
            warningText.SetText(showWarning && visual != null ? visual.bottleneckWarning : string.Empty);

        if (premiumDecor != null)
            premiumDecor.alpha = data.IsPremium ? 1f : 0f;

        if (frame != null)
            frame.color = GetFrameColor(data);

        BindSpeedUp(data, speedUpCost);
    }

    // Tlačidlo vyzerá rovnako, aj keď Energy nestačí (FR-41 rieši bublina po ťuknutí).
    private void BindSpeedUp(NeedRowData data, int speedUpCost)
    {
        SetVisible(speedUpGroup, data.SpeedUp == SpeedUpDisplay.Offer);
        SetVisible(boostTimerGroup, data.SpeedUp == SpeedUpDisplay.Running);

        if (speedUpCostText != null)
            speedUpCostText.SetText(speedUpCost.ToString());

        if (boostTimerText != null)
        {
            boostTimerText.SetText(data.SpeedUp == SpeedUpDisplay.Running
                ? string.Format(boostTimerFormat, data.BoostSecondsLeft)
                : string.Empty);
        }
    }

    // Skrytie cez CanvasGroup, nie SetActive, aby sa riadok nehýbal.
    private static void SetVisible(CanvasGroup group, bool visible)
    {
        if (group == null)
            return;

        group.alpha = visible ? 1f : 0f;
        group.interactable = visible;
        group.blocksRaycasts = visible;
    }

    private Color GetColor(NeedRowStatus status)
    {
        switch (status)
        {
            case NeedRowStatus.Bottleneck: return bottleneckColor;
            case NeedRowStatus.Recovering: return recoveringColor;
            case NeedRowStatus.Done: return doneColor;
            default: return inProgressColor;
        }
    }

    private string GetLabel(NeedRowStatus status)
    {
        switch (status)
        {
            case NeedRowStatus.Bottleneck: return bottleneckLabel;
            case NeedRowStatus.Recovering: return recoveringLabel;
            default: return string.Empty;
        }
    }

    // Bottleneck highlight wins over the premium look (FR-37).
    private Color GetFrameColor(NeedRowData data)
    {
        if (data.Status == NeedRowStatus.Bottleneck)
            return bottleneckFrameColor;

        return data.IsPremium ? premiumFrameColor : frameColor;
    }
}
