using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

public class AdsbRadarCore : MonoBehaviour
{
    [Header("API Settings")]
    [SerializeField] private string baseUrl = "http://10.255.255.1:8000";
    [SerializeField] private string appToken = "your-secret-app-token";
    [SerializeField] private float fetchInterval = 1.5f;

    [Header("Radar Dome Settings")]
    [Tooltip("Unity空間上のドーム半径（例: 1.0m = 直径2m）")]
    [SerializeField] private float domeRadiusUnity = 1.0f;
    [Tooltip("ドームの縁に対応する実際の水平距離（km）")]
    [SerializeField] private float maxRangeKm = 100.0f;
    [Tooltip("ドームの天井に対応する実際の高度（feet）")]
    [SerializeField] private float maxAltitudeFeet = 40000.0f;

    [Header("Freshness Color Settings (seen_pos)")]
    [SerializeField] private float yellowThresholdSec = 30.0f;
    [SerializeField] private float redThresholdSec = 60.0f;

    [Header("References")]
    [SerializeField] private Transform domeRoot;
    [SerializeField] private GameObject aircraftPrefab; // 未設定なら自動でSphereを生成

    // 基準となる現在地（/get-location から取得）
    private double _homeLat;
    private double _homeLon;
    private bool _hasHomeLocation = false;

    // hexをキーにした生成済み機体の管理辞書
    private readonly Dictionary<string, GameObject> _spawnedAircraft = new Dictionary<string, GameObject>();

    private void Start()
    {
        if (domeRoot == null) domeRoot = this.transform;
        StartCoroutine(InitializeAndPollRoutine());
    }

    private IEnumerator InitializeAndPollRoutine()
    {
        // 1. まず現在地を取得
        yield return StartCoroutine(FetchLocationCoroutine());

        if (!_hasHomeLocation)
        {
            Debug.LogError("[Radar] 現在地の取得に失敗したため、レーダーを開始できません。");
            yield break;
        }

        // 2. 航空機データを定期取得
        var wait = new WaitForSeconds(fetchInterval);
        while (true)
        {
            yield return StartCoroutine(FetchAircraftCoroutine());
            yield return wait;
        }
    }

    private IEnumerator FetchLocationCoroutine()
    {
        string url = $"{baseUrl}/get-location";
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.SetRequestHeader("X-App-Token", appToken);
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                LocationResponse res = JsonUtility.FromJson<LocationResponse>(req.downloadHandler.text);
                if (res != null && res.status == "success" && res.gps != null)
                {
                    _homeLat = res.gps.latitude;
                    _homeLon = res.gps.longitude;
                    _hasHomeLocation = true;
                    Debug.Log($"[Radar] 基準座標をセット: Lat={_homeLat}, Lon={_homeLon}");
                }
            }
            else
            {
                Debug.LogError($"[Radar] Location API Error: {req.error}");
            }
        }
    }

    private IEnumerator FetchAircraftCoroutine()
    {
        string url = $"{baseUrl}/get-aircraft";
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.SetRequestHeader("X-App-Token", appToken);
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

    private void UpdateAircraftVisuals(AircraftData[] aircraftList)
    {
        foreach (var data in aircraftList)
        {
            if (string.IsNullOrEmpty(data.hex)) continue;
            // 緯度経度がまだ取れていない（0のままの）機体はスキップ
            if (Math.Abs(data.lat) < 0.001 && Math.Abs(data.lon) < 0.001) continue;

            // 機体オブジェクトの取得または新規生成
            if (!_spawnedAircraft.TryGetValue(data.hex, out GameObject obj))
            {
                obj = CreateAircraftObject(data.hex);
                _spawnedAircraft[data.hex] = obj;
            }

            // 1. 3D半球ドーム内のローカル座標へ変換
            Vector3 localPos = ConvertGeoToDomePosition(data.lat, data.lon, data.altitude);
            obj.transform.localPosition = localPos;

            // 2. 進行方向（track）の反映（北=0度、時計回り）
            obj.transform.localRotation = Quaternion.Euler(0f, data.track, 0f);

            // 3. 鮮度（seen_pos）による色変化（緑 → 黄 → 赤）
            Color freshnessColor = EvaluateFreshnessColor(data.seen_pos);
            ApplyColor(obj, freshnessColor);
        }
    }

    /// <summary>
    /// 緯度・経度・高度を半球ドーム内のローカル座標(x, y, z)に変換する
    /// </summary>
       /// <summary>
    /// 地球の丸み（曲率）を考慮して、緯度・経度・高度を半球ドーム内のローカル座標に変換する
    /// </summary>
    private Vector3 ConvertGeoToDomePosition(double lat, double lon, float altitudeFeet)
    {
        const double EarthRadiusKm = 6371.0;

        // 1. 基準点と航空機の緯度・経度をラジアンに変換
        double lat0 = _homeLat * Math.PI / 180.0;
        double lon0 = _homeLon * Math.PI / 180.0;
        double lat1 = lat * Math.PI / 180.0;
        double lon1 = lon * Math.PI / 180.0;

        // 2. 航空機の高度をkmに変換し、地球中心からの距離(R)を求める
        double altKm = altitudeFeet * 0.0003048;
        double r0 = EarthRadiusKm;         // 自分の位置（地上）
        double r1 = EarthRadiusKm + altKm; // 航空機の位置

        // 3. 地球中心を原点とした直交座標(ECEF)を計算
        double x0 = r0 * Math.Cos(lat0) * Math.Cos(lon0);
        double y0 = r0 * Math.Cos(lat0) * Math.Sin(lon0);
        double z0 = r0 * Math.Sin(lat0);

        double x1 = r1 * Math.Cos(lat1) * Math.Cos(lon1);
        double y1 = r1 * Math.Cos(lat1) * Math.Sin(lon1);
        double z1 = r1 * Math.Sin(lat1);

        // 4. 自分から見た相対ベクトル（ECEF差分）
        double dx = x1 - x0;
        double dy = y1 - y0;
        double dz = z1 - z0;

        // 5. 自分の頭上(Up)・東(East)・北(North)のローカル軸(ENU座標系)へ変換
        double eastKm  = -Math.Sin(lon0) * dx + Math.Cos(lon0) * dy;
        double northKm = -Math.Sin(lat0) * Math.Cos(lon0) * dx - Math.Sin(lat0) * Math.Sin(lon0) * dy + Math.Cos(lat0) * dz;
        double upKm    =  Math.Cos(lat0) * Math.Cos(lon0) * dx + Math.Cos(lat0) * Math.Sin(lon0) * dy + Math.Sin(lat0) * dz;

        // 6. ドームのスケール（水平maxRangeKm、垂直maxAltitudeFeet）に正規化
        float normX = (float)(eastKm / maxRangeKm);
        float normZ = (float)(northKm / maxRangeKm);
        
        // 沈み込みでマイナスになった高度もそのまま反映（地面より下はクランプするかはお好みで調整）
        double maxAltKm = maxAltitudeFeet * 0.0003048;
        float normY = (float)(upKm / maxAltKm);

        Vector3 normalizedPos = new Vector3(normX, Mathf.Max(0f, normY), normZ);

        if (normalizedPos.magnitude > 1.0f)
        {
            normalizedPos = normalizedPos.normalized;
        }

        return normalizedPos * domeRadiusUnity;
    }


    /// <summary>
    /// seen_pos に応じて 緑 -> 黄 -> 赤 のグラデーション色を返す
    /// </summary>
    private Color EvaluateFreshnessColor(float seenPos)
    {
        if (seenPos <= yellowThresholdSec)
        {
            float t = Mathf.Clamp01(seenPos / yellowThresholdSec);
            return Color.Lerp(Color.green, Color.yellow, t);
        }
        else
        {
            float t = Mathf.Clamp01((seenPos - yellowThresholdSec) / (redThresholdSec - yellowThresholdSec));
            return Color.Lerp(Color.yellow, Color.red, t);
        }
    }

    private GameObject CreateAircraftObject(string hex)
    {
        GameObject obj;
        if (aircraftPrefab != null)
        {
            obj = Instantiate(aircraftPrefab, domeRoot);
        }
        else
        {
            // プレハブ未指定時の仮表示（小さなSphere）
            obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            obj.transform.SetParent(domeRoot, false);
            obj.transform.localScale = Vector3.one * 0.03f;
        }
        obj.name = $"Aircraft_{hex}";
        return obj;
    }

    private void ApplyColor(GameObject obj, Color color)
    {
        if (obj.TryGetComponent<Renderer>(out var rend))
        {
            // URPのLit/Unlitマテリアル両対応で色を反映
            rend.material.color = color;
            if (rend.material.HasProperty("_BaseColor"))
            {
                rend.material.SetColor("_BaseColor", color);
            }
        }
    }

    // --- JSONパース用データクラス ---
    [Serializable]
    private class LocationResponse
    {
        public string status;
        public GpsData gps;
    }

    [Serializable]
    private class GpsData
    {
        public double latitude;
        public double longitude;
    }

    [Serializable]
    private class AircraftResponse
    {
        public string status;
        public int count;
        public AircraftData[] aircraft;
    }

    [Serializable]
    private class AircraftData
    {
        public string hex;
        public string flight;
        public double lat;
        public double lon;
        public float altitude;
        public float speed;
        public float track;
        public float vert_rate;
        public float seen;
        public float seen_pos;
    }



    [Header("Landmarks")]
    [SerializeField] private float landmarkHeightMultiplier = 2.0f; // 視認性用の高さ強調倍率

    private void SpawnLandmarks()
    {
        // 東京スカイツリー (緯度: 35.710063, 経度: 139.8107, 高さ: 634m ≒ 2080ft)
        CreateLandmark("Tokyo_Skytree", 35.710063, 139.8107, 2080f, Color.cyan);
    }

    private void CreateLandmark(string landmarkName, double lat, double lon, float heightFeet, Color color)
    {
        // 1. 地面（高度0ft）の位置と、頂上（heightFeet * 倍率）の位置を同じ変換式で計算
        Vector3 basePos = ConvertGeoToDomePosition(lat, lon, 0f);
        Vector3 topPos = ConvertGeoToDomePosition(lat, lon, heightFeet * landmarkHeightMultiplier);

        // 2. 細長いCubeを生成
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = landmarkName;
        cube.transform.SetParent(domeRoot, false);

        // 3. 地面と頂上の中間に配置し、高さ(Y)を2点間の距離に合わせる
        float towerHeight = Mathf.Max(0.01f, topPos.y - basePos.y);
        cube.transform.localPosition = new Vector3(basePos.x, basePos.y + (towerHeight * 0.5f), basePos.z);
        cube.transform.localScale = new Vector3(0.015f, towerHeight, 0.015f); // 太さ1.5cmの細い柱

        // 4. 色を適用（半透明や発光マテリアルにするとレーダーらしくなります）
        ApplyColor(cube, color);
    }
}