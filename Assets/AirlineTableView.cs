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
    public Color activeRowBgColor = new Color(0.08f, 0.35f, 0.15f, 0.55f);
    public Color normalRowBgColor = new Color(0.08f, 0.10f, 0.12f, 0.35f);
    public Color activeTextColor = new Color(0.4f, 1.0f, 0.5f, 1.0f);
    public Color normalTextColor = new Color(0.85f, 0.85f, 0.85f, 1.0f);

    [Header("文字サイズと行の高さ（受信中だけ大きく強調）")]
    public float activeFontSize = 38f;   // 受信中の文字サイズ
    public float normalFontSize = 26f;   // 通常の文字サイズ
    public float activeRowHeight = 76f;  // 受信中の行の高さ
    public float normalRowHeight = 56f;  // 通常の行の高さ

    private readonly List<RowViewCache> _rowPool = new List<RowViewCache>();

    private class RowViewCache
    {
        public GameObject Root;
        public Image Background;
        public LayoutElement LayoutElem;        // 行の高さを変える用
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
                LayoutElem = obj.GetComponent<LayoutElement>(),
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

                bool isActive = data.IsActiveInRadar;
                Color textColor = isActive ? activeTextColor : normalTextColor;
                float fontSize = isActive ? activeFontSize : normalFontSize;

                ApplyCell(rowUI.TwoLetterText, data.Iata2, textColor, fontSize, isActive);
                ApplyCell(rowUI.CodeText, data.Icao3, textColor, fontSize, isActive);
                ApplyCell(rowUI.NameText, data.AirlineName, textColor, fontSize, isActive);
                ApplyCell(rowUI.EnglishNameText, data.NameEn, textColor, fontSize * 0.9f, isActive); // 英語名だけ少し控えめ
                ApplyCell(rowUI.CountryText, data.Country, textColor, fontSize, isActive);

                // 行の高さも受信中だけ広げる
                if (rowUI.LayoutElem != null)
                {
                    float h = isActive ? activeRowHeight : normalRowHeight;
                    rowUI.LayoutElem.minHeight = h;
                    rowUI.LayoutElem.preferredHeight = h;
                }

                if (rowUI.Background != null)
                {
                    rowUI.Background.color = isActive ? activeRowBgColor : normalRowBgColor;
                }
            }
            else
            {
                rowUI.Root.SetActive(false);
            }
        }
    }

    private void ApplyCell(TextMeshProUGUI label, string text, Color color, float size, bool isBold)
    {
        if (label == null) return;
        label.text = text;
        label.color = color;
        label.fontSize = size;
        label.fontSizeMax = size; // Auto Size 有効時の最大サイズも連動させる
        label.fontStyle = isBold ? FontStyles.Bold : FontStyles.Normal;
    }
}
