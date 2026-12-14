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
    public Color activeRowBgColor = new Color(0.08f, 0.35f, 0.15f, 0.9f);   // 受信中の行（濃い緑）
    public Color normalRowBgColor = new Color(0.08f, 0.10f, 0.12f, 0.75f);  // 通常の行
    public Color activeTextColor = new Color(0.4f, 1.0f, 0.5f, 1.0f);
    public Color normalTextColor = new Color(0.85f, 0.85f, 0.85f, 1.0f);

    private readonly List<RowViewCache> _rowPool = new List<RowViewCache>();

    private class RowViewCache
    {
        public GameObject Root;
        public Image Background;
        public TextMeshProUGUI CodeText;
        public TextMeshProUGUI NameText;
    }

    /// <summary>
    /// ソート済みの表示データを受け取ってScroll Viewを描画更新する
    /// </summary>
    public void Render(List<AirlineDisplayRow> sortedRows)
    {
        if (contentContainer == null || rowPrefab == null || sortedRows == null) return;

        // 足りない分の行UIをプールに生成
        while (_rowPool.Count < sortedRows.Count)
        {
            GameObject obj = Instantiate(rowPrefab, contentContainer);
            TextMeshProUGUI[] texts = obj.GetComponentsInChildren<TextMeshProUGUI>(true);

            var cache = new RowViewCache
            {
                Root = obj,
                Background = obj.GetComponent<Image>(),
                CodeText = texts.Length > 0 ? texts[0] : null,
                NameText = texts.Length > 1 ? texts[1] : null
            };
            _rowPool.Add(cache);
        }

        // データを各行UIへ反映
        for (int i = 0; i < _rowPool.Count; i++)
        {
            RowViewCache rowUI = _rowPool[i];
            if (i < sortedRows.Count)
            {
                AirlineDisplayRow data = sortedRows[i];
                rowUI.Root.SetActive(true);

                if (rowUI.CodeText != null)
                {
                    rowUI.CodeText.text = data.Icao3;
                    rowUI.CodeText.color = data.IsActiveInRadar ? activeTextColor : normalTextColor;
                }
                if (rowUI.NameText != null)
                {
                    rowUI.NameText.text = data.AirlineName;
                    rowUI.NameText.color = data.IsActiveInRadar ? activeTextColor : normalTextColor;
                }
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
}
