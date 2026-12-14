using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class AirlineMasterRecord
{
    public string icao3;      // 3レターコード (例: JAL)
    public string iata2;      // 2レターコード (例: JL)
    public string nameJa;     // 航空会社名（日本語）
    public string nameEn;     // 航空会社名（英語）
    public string country;    // 国籍
}

public class AirlineDisplayRow
{
    public string Iata2;      // 追加：2レターコード
    public string Icao3;      // 3レターコード
    public string AirlineName;
    public string NameEn;      // 英語名
    public string Country;    // 追加：国籍
    public bool IsActiveInRadar; // 現在受信中の航空機に該当するか
}

public class AirlineRepository
{
    private readonly List<AirlineMasterRecord> _masterList = new List<AirlineMasterRecord>();
    private readonly Dictionary<string, AirlineMasterRecord> _masterMap = new Dictionary<string, AirlineMasterRecord>(StringComparer.OrdinalIgnoreCase);

    public void LoadFromResources(string resourcePath = "airline_codes")
    {
        _masterList.Clear();
        _masterMap.Clear();

        TextAsset csvAsset = Resources.Load<TextAsset>(resourcePath);
        if (csvAsset == null)
        {
            Debug.LogWarning($"[AirlineRepository] CSVが見つかりません: Resources/{resourcePath}.csv");
            return;
        }

        string[] lines = csvAsset.text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrEmpty(line)) continue;

            string[] cols = line.Split(',');
            if (cols.Length < 3) continue;

            string code3 = cols[0].Trim().ToUpperInvariant();
            // ヘッダー行のスキップ判定
            if (i == 0 && (code3 == "ICAO" || code3 == "3レターコード" || code3.Length != 3))
            {
                continue;
            }

            if (_masterMap.ContainsKey(code3)) continue;

            var record = new AirlineMasterRecord
            {
                icao3 = code3,
                iata2 = cols.Length > 1 ? cols[1].Trim() : "",
                nameJa = cols.Length > 2 ? cols[2].Trim() : "",
                nameEn = cols.Length > 3 ? cols[3].Trim() : "",
                country = cols.Length > 4 ? cols[4].Trim() : ""
            };

            _masterList.Add(record);
            _masterMap[code3] = record;
        }
    }

    /// <summary>
    /// 受信中の3レターコード一覧を先頭にソートした表示用リストを生成する
    /// </summary>
    public List<AirlineDisplayRow> BuildSortedRows(HashSet<string> activeIcaoCodes)
    {
        var activeRows = new List<AirlineDisplayRow>();
        var inactiveRows = new List<AirlineDisplayRow>();
        var matchedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. マスターデータ内の全航空会社を「受信中」と「それ以外」に振り分け
        for (int i = 0; i < _masterList.Count; i++)
        {
            AirlineMasterRecord rec = _masterList[i];
            bool isActive = activeIcaoCodes != null && activeIcaoCodes.Contains(rec.icao3);

            string displayName = !string.IsNullOrEmpty(rec.nameJa) ? rec.nameJa : rec.nameEn;

            var row = new AirlineDisplayRow
            {
                Iata2 = rec.iata2,
                Icao3 = rec.icao3,
                AirlineName = displayName,
                NameEn = rec.nameEn,
                Country = rec.country,
                IsActiveInRadar = isActive
            };

            if (isActive)
            {
                activeRows.Add(row);
                matchedCodes.Add(rec.icao3);
            }
            else
            {
                inactiveRows.Add(row);
            }
        }

        // 2. CSVマスターに未登録の3レターコードが受信された場合も最上部に表示（不明扱い）
        if (activeIcaoCodes != null)
        {
            foreach (string code in activeIcaoCodes)
            {
                if (string.IsNullOrEmpty(code) || matchedCodes.Contains(code)) continue;
                activeRows.Add(new AirlineDisplayRow
                {
                    Iata2 = "--",
                    Icao3 = code.ToUpperInvariant(),
                    AirlineName = "(未登録の航空会社)",
                    NameEn = "Unknown Airline",
                    Country = "",
                    IsActiveInRadar = true
                });
            }
        }

        // 受信中グループを先頭に結合して返す
        activeRows.AddRange(inactiveRows);
        return activeRows;
    }
}
