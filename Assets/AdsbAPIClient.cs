using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class AircraftResponse
{
    public string status;
    public int count;
    public AircraftItem[] aircraft;
}

[Serializable]
public class AircraftItem
{
    public string hex;
    public int altitude;
    public int vert_rate;
    public float track;
    public float speed;
    public int messages;
    public float seen;
    public float rssi;
    public string squawk;
    public float lat;
    public float lon;
    public int nucp;
    public float seen_pos;
    public string flight;
    public string category;
}

public class AdsbAPIClient : MonoBehaviour
{
    [Header("API Settings")]
    [SerializeField] private string baseUrl = "http://10.255.255.1:8000";
    [SerializeField] private string appToken = "your-secret-app-token";
    [SerializeField] private float fetchInterval = 1.5f;

    [Header("連携コンポーネント")]
    public AircraftRadarManager radarManager;

    private Coroutine _pollingCoroutine;

    void Start()
    {
        StartPolling();
    }

    public void StartPolling()
    {
        if (_pollingCoroutine != null)
        {
            StopCoroutine(_pollingCoroutine);
        }
        _pollingCoroutine = StartCoroutine(PollingLoopCoroutine());
    }

    private IEnumerator PollingLoopCoroutine()
    {
        while (true)
        {
            yield return StartCoroutine(FetchAircraftCoroutine());
            yield return new WaitForSeconds(fetchInterval);
        }
    }

    private IEnumerator FetchAircraftCoroutine()
    {
        string url = $"{baseUrl}/get-aircraft";
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.SetRequestHeader("X-App-Token", appToken);
            req.timeout = 5; // 通信遅延時のハング防止
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                AircraftResponse res = JsonUtility.FromJson<AircraftResponse>(req.downloadHandler.text);
                if (res != null && res.status == "success" && res.aircraft != null)
                {
                    UpdateAircraftVisuals(res.aircraft);
                }
            }
            else
            {
                Debug.LogWarning($"[Radar] Aircraft API Error: {req.error}");
            }
        }
    }

    private void UpdateAircraftVisuals(AircraftItem[] aircraftList)
    {
        if (radarManager != null)
        {
            radarManager.SyncAircraftListFromApi(aircraftList);
        }
        NotifyActiveAirlines(aircraftList);
        
    }

    // （既存の using はそのまま）

    // AdsbAPIClient クラス内に以下を追加：
    public event Action<HashSet<string>> OnActiveAirlineCodesChanged;
    private static readonly Regex IcaoPrefixRegex = new Regex(@"^[A-Z]{3}", RegexOptions.Compiled);

    private void NotifyActiveAirlines(AircraftItem[] aircraftList)
    {
        var activeCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (aircraftList != null)
        {
            for (int i = 0; i < aircraftList.Length; i++)
            {
                string flight = aircraftList[i].flight;
                if (string.IsNullOrWhiteSpace(flight)) continue;

                string trimmed = flight.Trim().ToUpperInvariant();
                // 先頭3文字がアルファベット(例: JAL123 -> JAL)の場合のみ3レターコードとして抽出
                // ※ JA001K のようなレジ番(数字混じり)は除外される
                Match m = IcaoPrefixRegex.Match(trimmed);
                if (m.Success)
                {
                    activeCodes.Add(m.Value);
                }
            }
        }
        OnActiveAirlineCodesChanged?.Invoke(activeCodes);
    }

}
