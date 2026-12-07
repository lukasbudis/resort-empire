using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WaveRatingStarsView : MonoBehaviour
{
    [SerializeField] private Image[] stars;
    [SerializeField] private Color inactiveColor = Color.gray;
    [SerializeField] private Color activeColor = new Color(1f, 0.75f, 0.1f);
    // Dosiahnutá hviezda je plná, nedosiahnutá len obrys. Prázdne pole sprite nemení.
    [SerializeField] private Sprite activeSprite;
    [SerializeField] private Sprite inactiveSprite;
    [SerializeField] private TMP_Text perfectText;

    public void DisplayRating(int rating)
    {
        if (stars == null || stars.Length == 0)
        {
            Debug.LogError("WaveRatingStarsView nemá priradené hviezdy.", this);
            return;
        }

        // UI má päť hviezd. Rating 6 znamená Perfect, nie šiestu hviezdu.
        int visibleStars = Mathf.Clamp(rating, 0, stars.Length);

        for (int i = 0; i < stars.Length; i++)
        {
            if (stars[i] == null)
            {
                Debug.LogError($"Hviezda na indexe {i} nie je priradená.", this);
                continue;
            }

            bool achieved = i < visibleStars;
            Sprite sprite = achieved ? activeSprite : inactiveSprite;

            if (sprite != null)
                stars[i].sprite = sprite;

            stars[i].color = achieved
                ? activeColor
                : inactiveColor;
        }

        if (perfectText != null)
            perfectText.gameObject.SetActive(rating == 6);
    }
}