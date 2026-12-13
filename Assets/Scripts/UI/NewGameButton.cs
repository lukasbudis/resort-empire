using ResortEmpire;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Tlačidlo New Game v HUD (SCRUM-193). Od SCRUM-181 sa postup ukladá a New Game bola len na
// koncovej obrazovke po 8. vlne; na telefóne sa tak hra nedala začať odznova. Tlačidlo je
// dostupné kedykoľvek, ale postup nezmaže jedno ťuknutie: prvé len požiada o potvrdenie,
// druhé do troch sekúnd spustí novú hru rovnakou cestou ako New Game na konci hry.
// Vzniká za behu ako kópia tlačidla fast mode a sadne si nad neho, takže scéna ani prefaby
// sa nemenia a obe tlačidlá sa škálujú a skrývajú spolu.
public sealed class NewGameButton : MonoBehaviour
{
    public const string ObjectName = "NewGameButton";
    public const string DefaultLabel = "NEW GAME";
    public const string ConfirmLabel = "TAP AGAIN";

    private static readonly Vector2 Size = new Vector2(180f, 60f);
    private static readonly Vector2 OffsetFromFastMode = new Vector2(30f, 88f);
    private static readonly Color NormalColor = new Color(0.07f, 0.09f, 0.16f, 0.88f);
    private static readonly Color PressedColor = new Color(0.2f, 0.24f, 0.36f, 0.95f);
    private static readonly Color ConfirmColor = new Color(0.55f, 0.12f, 0.1f, 0.95f);

    private readonly TwoTapConfirm confirm = new TwoTapConfirm();
    private Button button;
    private TMP_Text label;
    private bool showsConfirm;

    public bool IsWaitingForConfirmation => confirm.IsArmed(Time.unscaledTime);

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

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (HudController hud in root.GetComponentsInChildren<HudController>(true))
                CreateNextTo(hud.fastModeButton);
        }
    }

    private static void CreateNextTo(GameObject fastModeButton)
    {
        if (fastModeButton == null || fastModeButton.transform.parent == null ||
            fastModeButton.transform.parent.Find(ObjectName) != null)
        {
            return;
        }

        GameObject copy = Instantiate(fastModeButton, fastModeButton.transform.parent);
        copy.name = ObjectName;
        copy.AddComponent<NewGameButton>().Setup(fastModeButton.GetComponent<RectTransform>());
    }

    private void Setup(RectTransform fastMode)
    {
        var rect = GetComponent<RectTransform>();
        if (rect != null && fastMode != null)
        {
            rect.anchorMin = fastMode.anchorMin;
            rect.anchorMax = fastMode.anchorMax;
            rect.pivot = fastMode.pivot;
            rect.sizeDelta = Size;
            rect.anchoredPosition = fastMode.anchoredPosition + OffsetFromFastMode;
        }

        // Kópia nesie aj uložené volanie FastModeButtonOnClick; nová udalosť ho zahodí.
        button = GetComponent<Button>();
        if (button != null)
        {
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(OnClick);
        }

        label = GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 26f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
        }

        Show(false);
    }

    private void Update()
    {
        // Potvrdenie platí len chvíľu; potom sa tlačidlo vráti do pôvodného stavu.
        if (showsConfirm && !confirm.IsArmed(Time.unscaledTime))
            Show(false);
    }

    private void OnClick()
    {
        if (confirm.Tap(Time.unscaledTime))
        {
            PrototypeEndScreenView.RestartFromZero();
            return;
        }

        Show(true);
    }

    private void Show(bool waitingForConfirmation)
    {
        showsConfirm = waitingForConfirmation;

        if (label != null)
            label.SetText(waitingForConfirmation ? ConfirmLabel : DefaultLabel);

        if (button == null)
            return;

        ColorBlock colors = button.colors;
        Color normal = waitingForConfirmation ? ConfirmColor : NormalColor;
        colors.normalColor = normal;
        colors.highlightedColor = normal;
        colors.selectedColor = normal;
        colors.pressedColor = PressedColor;
        colors.colorMultiplier = 1f;
        button.colors = colors;
    }
}
