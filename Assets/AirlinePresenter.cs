using System.Collections.Generic;
using UnityEngine;

public class AirlinePresenter : MonoBehaviour
{
    [Header("ビュー参照")]
    public AirlineTableView tableView;

    [Header("CSVリソース名 (Assets/Resources/内)")]
    public string csvResourceName = "airline_codes";

    private AirlineRepository _repository;
    private HashSet<string> _lastActiveCodes = new HashSet<string>();

    void Awake()
    {
        _repository = new AirlineRepository();
        _repository.LoadFromResources(csvResourceName);
    }

    void Start()
    {
        // 初期表示（0件状態での全リスト描画）
        RefreshTable(_lastActiveCodes);
    }

    /// <summary>
    /// ADS-B受信側からのイベント経由で「現在受信中の3レターコード集合」を受け取る窓口
    /// </summary>
    public void OnActiveAirlinesUpdated(HashSet<string> activeIcao3Set)
    {
        if (activeIcao3Set == null) return;

        // 前回と顔ぶれが変わっていなければ再描画・再ソートをスキップ（軽量化）
        if (_lastActiveCodes.SetEquals(activeIcao3Set)) return;

        _lastActiveCodes = new HashSet<string>(activeIcao3Set);
        RefreshTable(_lastActiveCodes);
    }

    private void RefreshTable(HashSet<string> codes)
    {
        if (_repository == null || tableView == null) return;
        List<AirlineDisplayRow> sorted = _repository.BuildSortedRows(codes);
        tableView.Render(sorted);
    }

        // （既存のコードの最後に以下を追加）

    [ContextMenu("テスト：JAL・ANA・ITYを受信した状態にする")]
    public void DebugSimulateActiveAirlines()
    {
        var mockCodes = new HashSet<string> { "JAL", "ANA", "BCS" };
        OnActiveAirlinesUpdated(mockCodes);
        Debug.Log("[Test] JAL, ANA, ITY を受信中として表をソートしました。");
    }

    [ContextMenu("テスト：受信機体ゼロ（すべて通常表示）に戻す")]
    public void DebugClearActiveAirlines()
    {
        var emptyCodes = new HashSet<string>();
        OnActiveAirlinesUpdated(emptyCodes);
        Debug.Log("[Test] 受信機体をクリアしました。");
    }

}
