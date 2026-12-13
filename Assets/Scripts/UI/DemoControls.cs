#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ResortEmpire;
using UnityEngine;
using UnityEngine.InputSystem;

// Keyboard shortcuts for the 5-minute demo (SCRUM-190). Only in the Editor and in development
// builds; the release build does not contain them. The object creates itself when the game
// starts, so the scene does not change and nothing has to be wired in the Inspector.
//   P   pause or resume the running wave (the same pause as when the app goes to background)
//   K   play the running wave to its end at once
//   J   jump to the end of wave 3: S4 opens and the game goes on with S5 and the Pool offer
//   F1  show or hide this list in the corner of the screen
public sealed class DemoControls : MonoBehaviour
{
    // Pool is offered after this wave (unlock_wave of Pool in config.json).
    public const int JumpWaveId = 3;

    private static readonly string Help =
        "P  pause / resume\n" +
        "K  finish the wave\n" +
        $"J  jump to the end of wave {JumpWaveId}\n" +
        "F1 hide";

    private SimulationRunner runner;
    private bool helpVisible;
    private GUIStyle pausedStyle;
    private GUIStyle helpStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var owner = new GameObject(nameof(DemoControls));
        DontDestroyOnLoad(owner);
        owner.AddComponent<DemoControls>();
    }

    // New Game reloads the scene and with it the SimulationRunner.
    private SimulationRunner Runner
    {
        get
        {
            if (runner == null)
                runner = FindFirstObjectByType<SimulationRunner>();
            return runner;
        }
    }

    public bool IsPaused => Runner != null && Runner.CurrentState == GameState.WavePaused;

    public void TogglePause()
    {
        if (Runner == null)
            return;

        if (Runner.CurrentState == GameState.WavePaused)
            Runner.ResumeFromBackground();
        else
            Runner.PauseForBackground();
    }

    public bool FinishWave() => Runner != null && Runner.FinishWaveForDemo();

    public bool JumpToPoolOffer() => Runner != null && Runner.SkipToEndOfWaveForDemo(JumpWaveId);

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.pKey.wasPressedThisFrame)
            TogglePause();
        else if (keyboard.kKey.wasPressedThisFrame)
            FinishWave();
        else if (keyboard.jKey.wasPressedThisFrame)
            JumpToPoolOffer();
        else if (keyboard.f1Key.wasPressedThisFrame)
            helpVisible = !helpVisible;
    }

    private void OnGUI()
    {
        if (IsPaused)
        {
            pausedStyle ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold
            };
            pausedStyle.fontSize = Mathf.Max(14, Screen.height / 18);

            float width = Screen.width * 0.4f;
            float height = pausedStyle.fontSize * 2.2f;
            GUI.Box(new Rect((Screen.width - width) / 2f, Screen.height * 0.08f, width, height),
                "WAVE PAUSED", pausedStyle);
        }

        if (helpVisible)
        {
            helpStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft };
            helpStyle.fontSize = Mathf.Max(11, Screen.height / 36);

            float width = helpStyle.fontSize * 16f;
            float height = helpStyle.fontSize * 5.6f;
            GUI.Box(new Rect(8f, Screen.height - height - 8f, width, height), Help, helpStyle);
        }
    }
}
#endif
