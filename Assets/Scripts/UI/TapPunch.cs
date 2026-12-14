using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

// Odozva na ťuknutie na mape (SCRUM-192): objekt sa krátko zväčší a vráti späť, aby hráč
// videl, na čo ťukol. Spolu s budovou sa pohne aj to, čo pri nej stojí (Worker alebo značka
// chýbajúceho Worker-a). Beží v reálnom čase, takže funguje aj pri pozastavenej hre.
// Potrebuje Collider2D na tomto objekte a Physics 2D Raycaster na kamere, rovnako ako
// BuildingTapTarget.
[DisallowMultipleComponent]
public sealed class TapPunch : MonoBehaviour, IPointerDownHandler
{
    public const float DefaultAmplitude = 0.08f;
    public const float DefaultDuration = 0.2f;

    // Dlhý snímok (napríklad pri otváraní menu) by pohyb preskočil celý; takto ho je vidieť vždy.
    private const float MaxFrameStep = 0.05f;

    [SerializeField] private float amplitude = DefaultAmplitude;
    [SerializeField] private float duration = DefaultDuration;
    [SerializeField] private Transform companion;

    private Coroutine running;
    private Vector3 ownScale;
    private Vector3 companionScale;
    private Transform punchedCompanion;

    public bool IsPlaying => running != null;

    public void SetCompanion(Transform target) => companion = target;

    public void OnPointerDown(PointerEventData eventData) => Play();

    public void Play()
    {
        if (!isActiveAndEnabled)
            return;

        // Druhé ťuknutie počas pohybu začne od pôvodnej veľkosti, nie od zväčšenej.
        Stop();

        ownScale = transform.localScale;
        punchedCompanion = companion != null && companion != transform ? companion : null;
        if (punchedCompanion != null)
            companionScale = punchedCompanion.localScale;

        running = StartCoroutine(Run());
    }

    private void OnDisable() => Stop();

    private IEnumerator Run()
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            Apply(1f + amplitude * Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / duration)));
            yield return null;
            elapsed += Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);
        }

        Apply(1f);
        running = null;
    }

    private void Stop()
    {
        if (running == null)
            return;

        StopCoroutine(running);
        running = null;
        Apply(1f);
    }

    private void Apply(float factor)
    {
        transform.localScale = ownScale * factor;

        if (punchedCompanion != null)
            punchedCompanion.localScale = companionScale * factor;
    }
}
