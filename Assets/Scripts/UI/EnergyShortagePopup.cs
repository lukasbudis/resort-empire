using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// FR-41: bublina nad tlačidlom Speed Up, keď nestačí Energy.
// Logika (suma, 2 s, skrytie) je v EnergyShortageNotice, tu je len zobrazenie.
// Sedí v NeedsPanel/Content ako posledné dieťa, aby bola nad všetkými riadkami.
// Pivot `bubble` je na špičke trojuholníka (stred dole), špička ukazuje rovno na tlačidlo.
// Ťuknutie kamkoľvek bublinu zavrie. Mimo bubliny prejde ďalej (napr. otvorí S3),
// na bubline nie: telo a chvost (Raycast Target) ho zachytia, takže sa len zavrie.
// EventSystem má poradie -1000, beží teda skôr: pri stlačení vyberie cieľ, kým bublina
// ešte blokuje ťuknutia, a až potom ju Update tohto skriptu skryje.
public class EnergyShortagePopup : MonoBehaviour
{
    [SerializeField] private CanvasGroup group;
    [SerializeField] private RectTransform bubble;
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private string messageFormat = "You need {0} more Energy";
    [SerializeField, Min(0.5f)] private float displaySeconds = EnergyShortageNotice.DefaultDisplaySeconds;

    // Medzera medzi špičkou trojuholníka a hornou hranou tlačidla.
    [SerializeField] private float gap = 4f;

    private EnergyShortageNotice notice;
    private int shownFrame;

    public bool IsVisible => notice != null && notice.IsVisible;

    private void Awake()
    {
        EnsureNotice();
    }

    private void OnEnable()
    {
        EnsureNotice();
        notice.Hide();
        Render();
    }

    private void OnDestroy()
    {
        if (notice != null)
            notice.Changed -= Render;
    }

    // Reálny čas: bublina trvá 2 s aj vo fast mode a aj pri pozastavenej vlne.
    private void Update()
    {
        if (!IsVisible)
            return;

        // Ťuknutie (stlačenie) kamkoľvek. Klik tlačidla prichádza až pri pustení, no pri rýchlom
        // ťuknutí na telefóne môže stlačenie aj pustenie prísť v jednom snímku; v snímku,
        // v ktorom sa bublina ukázala, sa stlačenie preto ignoruje, inak by hneď zmizla.
        if (Time.frameCount != shownFrame && Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
        {
            notice.Hide();
            return;
        }

        // Prvý snímok po zobrazení sa neráta (kontextové menu v editore zastaví hru,
        // ďalší snímok by inak dostal celý čas, kým bolo menu otvorené).
        if (Time.frameCount > shownFrame + 1)
            notice.Advance(Time.unscaledDeltaTime);
    }

    public void Show(NeedType need, RectTransform anchor, int cost, int energy)
    {
        EnsureNotice();

        if (!notice.Show(need, cost, energy))
            return;

        shownFrame = Time.frameCount;

        PlaceAbove(anchor);
    }

    public void OnEnergyChanged(int cost, int energy)
    {
        notice?.OnEnergyChanged(cost, energy);
    }

    public void Hide()
    {
        notice?.Hide();
    }

    private void EnsureNotice()
    {
        if (notice != null)
            return;

        notice = new EnergyShortageNotice(displaySeconds);
        notice.Changed += Render;
    }

    private void PlaceAbove(RectTransform anchor)
    {
        if (bubble == null || anchor == null)
            return;

        Rect rect = anchor.rect;
        Vector3 topCenter = anchor.TransformPoint(new Vector3(rect.center.x, rect.yMax + gap, 0f));
        bubble.position = topCenter;
    }

    private void Render()
    {
        bool visible = notice != null && notice.IsVisible;

        if (group != null)
        {
            group.alpha = visible ? 1f : 0f;
            group.interactable = false;
            group.blocksRaycasts = visible;
        }

        if (messageText != null)
            messageText.SetText(visible ? string.Format(messageFormat, notice.MissingEnergy) : string.Empty);
    }
}
