using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AirlineTableView : MonoBehaviour
{
    [Header("Scroll View の Content と 行プレハブ")]
    public RectTransform contentContainer;
    public GameObject rowPrefab;

    [Header("行のハイライト色設定")]
    public Color activeRowBgColor = new Color(0.08f, 0.35f, 0.15f, 0.9f);
    public Color normalRowBgColor = new Color(0.08f, 0.10f, 0.12f, 0.75f);
    public Color activeTextColor = new Color(0.4f, 1.0f, 0.5f, 1.0f);
    public Color normalTextColor = new Color(0.85f, 0.85f, 0.85f, 1.0f);

    private readonly List<RowViewCache> _rowPool = new List<RowViewCache>();

    private class RowViewCache
    {
        public GameObject Root;
        public Image Background;
        public TextMeshProUGUI TwoLetterText;   // 1番目：2レターコード
        public TextMeshProUGUI CodeText;        // 2番目：3レターコード
        public TextMeshProUGUI NameText;        // 3番目：航空会社名（日本語）
        public TextMeshProUGUI EnglishNameText; // 4番目：航空会社名（英語）
        public TextMeshProUGUI CountryText;     // 5番目：国籍
    }

    public void Render(List<AirlineDisplayRow> sortedRows)
    {
        if (contentContainer == null || rowPrefab == null || sortedRows == null) return;

        while (_rowPool.Count < sortedRows.Count)
        {
            GameObject obj = Instantiate(rowPrefab, contentContainer);
            TextMeshProUGUI[] texts = obj.GetComponentsInChildren<TextMeshProUGUI>(true);

            var cache = new RowViewCache
            {
                Root = obj,
                Background = obj.GetComponent<Image>(),
                TwoLetterText   = texts.Length > 0 ? texts[0] : null,
                CodeText        = texts.Length > 1 ? texts[1] : null,
                NameText        = texts.Length > 2 ? texts[2] : null,
                EnglishNameText = texts.Length > 3 ? texts[3] : null,
                CountryText     = texts.Length > 4 ? texts[4] : null
            };
            _rowPool.Add(cache);
        }

        for (int i = 0; i < _rowPool.Count; i++)
        {
            RowViewCache rowUI = _rowPool[i];
            if (i < sortedRows.Count)
            {
                AirlineDisplayRow data = sortedRows[i];
                rowUI.Root.SetActive(true);

                Color textColor = data.IsActiveInRadar ? activeTextColor : normalTextColor;

                ApplyCell(rowUI.TwoLetterText, data.Iata2, textColor);
                ApplyCell(rowUI.CodeText, data.Icao3, textColor);
                ApplyCell(rowUI.NameText, data.AirlineName, textColor);
                ApplyCell(rowUI.EnglishNameText, data.NameEn, textColor);
                ApplyCell(rowUI.CountryText, data.Country, textColor);

                if (rowUI.Background != null)
                {
                    rowUI.Background.color = data.IsActiveInRadar ? activeRowBgColor : normalRowBgColor;
                }
            }
            else
            {
                rowUI.Root.SetActive(false);
            }
        }
    }

    private void ApplyCell(TextMeshProUGUI label, string text, Color color)
    {
        if (label == null) return;
        label.text = text;
        label.color = color;
    }
}
