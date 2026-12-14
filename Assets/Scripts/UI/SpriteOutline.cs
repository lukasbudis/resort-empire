using UnityEngine;

// Čierny obrys okolo spritu na mape (SCRUM-192), aby budovy, staveniská a Worker-i
// nesplývali s pozadím ostrova. Obrys tvorí osem čiernych kópií spritu posunutých do strán
// a vykreslených tesne pod originálom; netreba naň vlastný shader ani zmenu spritov.
// Kópie sa každý snímok zrovnajú s originálom, takže obrys sleduje aj výmenu spritu
// (zamknuté stavenisko, sprístupnené, postavená budova) a skrytie objektu.
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class SpriteOutline : MonoBehaviour
{
    // Šírka obrysu vo svetových jednotkách. Výška obrazu je asi 15,8 jednotky, takže 0,06
    // je približne 4 px pri výške 1080 px.
    public const float DefaultWorldWidth = 0.06f;
    public const string CopyName = "Outline";

    private static readonly Vector2[] Directions =
    {
        new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f),
        new Vector2(0.7071f, 0.7071f), new Vector2(-0.7071f, 0.7071f),
        new Vector2(0.7071f, -0.7071f), new Vector2(-0.7071f, -0.7071f)
    };

    [SerializeField] private float worldWidth = DefaultWorldWidth;
    [SerializeField] private Color color = Color.black;

    private SpriteRenderer source;
    private SpriteRenderer[] copies;

    public int CopyCount => copies?.Length ?? 0;

    private void Awake()
    {
        source = GetComponent<SpriteRenderer>();
        copies = new SpriteRenderer[Directions.Length];

        for (int i = 0; i < copies.Length; i++)
        {
            var copy = new GameObject(CopyName);
            copy.layer = gameObject.layer;
            copy.transform.SetParent(transform, false);
            copies[i] = copy.AddComponent<SpriteRenderer>();
        }

        Sync();
    }

    private void OnEnable() => SetCopiesActive(true);

    private void OnDisable() => SetCopiesActive(false);

    private void LateUpdate() => Sync();

    private void SetCopiesActive(bool active)
    {
        if (copies == null)
            return;

        foreach (SpriteRenderer copy in copies)
        {
            if (copy != null)
                copy.gameObject.SetActive(active);
        }
    }

    private void Sync()
    {
        if (source == null || copies == null)
            return;

        // Posun je vo svetových jednotkách, objekty na mape však majú rôznu mierku.
        Vector3 scale = transform.lossyScale;
        float offsetX = Mathf.Approximately(scale.x, 0f) ? 0f : worldWidth / Mathf.Abs(scale.x);
        float offsetY = Mathf.Approximately(scale.y, 0f) ? 0f : worldWidth / Mathf.Abs(scale.y);
        var tint = new Color(color.r, color.g, color.b, color.a * source.color.a);

        for (int i = 0; i < copies.Length; i++)
        {
            SpriteRenderer copy = copies[i];
            if (copy == null)
                continue;

            copy.sprite = source.sprite;
            copy.flipX = source.flipX;
            copy.flipY = source.flipY;
            copy.sharedMaterial = source.sharedMaterial;
            copy.sortingLayerID = source.sortingLayerID;
            copy.sortingOrder = source.sortingOrder - 1;
            copy.color = tint;
            copy.enabled = source.enabled;
            copy.transform.localPosition = new Vector3(Directions[i].x * offsetX, Directions[i].y * offsetY, 0f);
        }
    }
}
