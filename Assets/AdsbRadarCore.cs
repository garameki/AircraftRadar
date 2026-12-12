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
    private readonly Dictionary<string, AircraftVisualState> _aircraftStates = new Dictionary<string, AircraftVisualState>();

    private void Update()
    {
        float dt = Time.deltaTime;
        foreach (var state in _aircraftStates.Values)
        {
            if (state.obj == null) continue;

            // 1. 速度(speed)と針路(track)に基づいて毎フレーム前進させる（デッドレコニング）
            state.obj.transform.localPosition += state.velocityUnityPerSec * dt;

            // 2. API更新時に生じた位置のズレを、約0.5秒かけて滑らかに吸収する（ワープ防止）
            if (state.targetOffset.sqrMagnitude > 0.0000001f)
            {
                Vector3 step = Vector3.Lerp(Vector3.zero, state.targetOffset, dt * 5f);
                state.obj.transform.localPosition += step;
                state.targetOffset -= step;
            }

            // 3. 機首の向き（track）も滑らかに回転させる
            state.currentTrack = Mathf.LerpAngle(state.currentTrack, state.targetTrack, dt * 5f);
            state.obj.transform.localRotation = Quaternion.Euler(0f, state.currentTrack, 0f);

            // 4. 真下の地面（地球の曲率を考慮した高さ）に三角形の影を追従させる
            if (state.shadowObj != null)
            {
                Vector3 p = state.obj.transform.localPosition;
                float groundY = GetCurvedGroundLocalY(p.x, p.z);
                // 地面メッシュと重なってチラつかないよう +0.002f だけ浮かせる
                state.shadowObj.transform.localPosition = new Vector3(p.x, groundY + 0.002f, p.z);
                state.shadowObj.transform.localRotation = Quaternion.Euler(0f, state.currentTrack, 0f);
            }
        }
    }

    private void Start()
    {
        if (domeRoot == null) domeRoot = this.transform;
        CreateCurvedGroundMesh(); // ★追加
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

        SpawnLandmarks();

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
            if (Math.Abs(data.lat) < 0.001 && Math.Abs(data.lon) < 0.001) continue;

            Vector3 apiPos = ConvertGeoToDomePosition(data.lat, data.lon, data.altitude);

            // 新規の機体なら生成して登録
            if (!_aircraftStates.TryGetValue(data.hex, out AircraftVisualState state))
            {
                GameObject obj = CreateAircraftObject(data.hex);
                obj.transform.localPosition = apiPos;
                obj.transform.localRotation = Quaternion.Euler(0f, data.track, 0f);

                //地面の三角形の影を生成
                GameObject shadow = CreateTriangleShadowObject(data.hex);
                float groundY = GetCurvedGroundLocalY(apiPos.x, apiPos.z);
                shadow.transform.localPosition = new Vector3(apiPos.x, groundY + 0.002f, apiPos.z);
                shadow.transform.localRotation = Quaternion.Euler(0f, data.track, 0f);


                state = new AircraftVisualState
                {
                    obj = obj,
                    shadowObj = shadow, 
                    currentTrack = data.track,
                    targetTrack = data.track
                };
                _aircraftStates[data.hex] = state;
            }
            else
            {
                // 既存の機体なら「現在の推測位置」と「新しいAPI位置」の差分を補正オフセットにセット
                state.targetOffset = apiPos - state.obj.transform.localPosition;
                state.targetTrack = data.track;
            }

            // 速度(knots)と方位(track)と上昇率(vert_rate)からUnity空間での1秒あたりの移動ベクトルを計算
            // 1 knot = 0.000514444 km/s
            double speedKmPerSec = data.speed * 0.000514444;
            double trackRad = data.track * Math.PI / 180.0;

            // 北(Z+)を0度、東(X+)を90度とする時計回り方位
            float vx = (float)(speedKmPerSec * Math.Sin(trackRad) / maxRangeKm) * domeRadiusUnity;
            float vz = (float)(speedKmPerSec * Math.Cos(trackRad) / maxRangeKm) * domeRadiusUnity;

            // 上昇/降下率 (feet/min -> feet/sec)
            float vy = ((data.vert_rate / 60f) / maxAltitudeFeet) * domeRadiusUnity;

            state.velocityUnityPerSec = new Vector3(vx, vy, vz);

            // 鮮度（seen_pos）による色変化（緑 → 黄 → 赤）
            Color freshnessColor = EvaluateFreshnessColor(data.seen_pos);
            ApplyColor(state.obj, freshnessColor);
            if (state.shadowObj != null) ApplyColor(state.shadowObj, freshnessColor * 0.65f);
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

        Vector3 normalizedPos = new Vector3(normX, normY, normZ);
        Vector2 horiz = new Vector2(normalizedPos.x, normalizedPos.z);
        if (horiz.magnitude > 1.0f)
        {
            horiz.Normalize();
            normalizedPos.x = horiz.x;
            normalizedPos.z = horiz.y;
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
    // 機体1機ごとの滑らか移動・補間用ステート
    private class AircraftVisualState
    {
        public GameObject obj;
        public GameObject shadowObj; // ★追加：地面の三角形の影
        public Vector3 velocityUnityPerSec; // 1秒あたりのUnity空間での移動ベクトル
        public Vector3 targetOffset;        // API更新時のズレ補正用オフセット
        public float currentTrack;          // 現在の向き
        public float targetTrack;           // 目標の向き
    }



    [Header("Landmarks")]
    [SerializeField] private float landmarkHeightMultiplier = 2.0f; // 視認性用の高さ強調倍率

    private void SpawnLandmarks()
    {
        // 東京スカイツリー (緯度: 35.710063, 経度: 139.8107, 高さ: 634m ≒ 2080ft)
        CreateLandmark("Tokyo_Skytree", 35.710063, 139.8107, 2080f, Color.cyan);
        CreateLandmark("Mt.Akagi",36.541693, 139.1772, 5492f, Color.brown);
        CreateLandmark("Mt.Haruna",36.475605, 138.894854, 4629f, Color.brown);
        CreateLandmark("Mt.Fuji",35.361324, 138.727449, 12388f, Color.brown);
        CreateLandmark("Mt.Tsukuba",36.22627, 140.107234, 2877f, Color.brown);
        CreateLandmark("HND",35.548730, 139.777929, 1f, Color.blue);
        CreateLandmark("NRT",35.770987, 140.384476, 1f, Color.blue);
        CreateLandmark("OKO",35.7433061, 139.339746, 463f, Color.blue);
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

    //------------------地面---------------------------
    [Header("Landmarks")]
    [SerializeField] private Color groundColor = new Color(0.03f, 0.12f, 0.05f, 1.0f); // ★追加
    private void CreateCurvedGroundMesh()
    {
        GameObject groundObj = new GameObject("RadarGround");
        groundObj.transform.SetParent(domeRoot, false);

        MeshFilter mf = groundObj.AddComponent<MeshFilter>();
        MeshRenderer mr = groundObj.AddComponent<MeshRenderer>();

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.color = groundColor;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", groundColor);
        mr.material = mat;

        int angularSegments = 36;
        int radialSegments = 10;
        List<Vector3> vertices = new List<Vector3> { Vector3.zero };
        List<int> triangles = new List<int>();

        const double EarthRadiusKm = 6371.0;
        double maxAltKm = maxAltitudeFeet * 0.0003048;

        for (int r = 1; r <= radialSegments; r++)
        {
            float t = (float)r / radialSegments;
            float distKm = t * maxRangeKm;
            float unityRadius = t * domeRadiusUnity;
            double dropKm = (distKm * distKm) / (2.0 * EarthRadiusKm);
            float unityY = -(float)(dropKm / maxAltKm) * domeRadiusUnity;

            for (int a = 0; a < angularSegments; a++)
            {
                float angleRad = (float)a / angularSegments * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angleRad) * unityRadius, unityY, Mathf.Sin(angleRad) * unityRadius));
            }
        }

        for (int a = 0; a < angularSegments; a++)
        {
            int nextA = (a + 1) % angularSegments;
            triangles.Add(0); triangles.Add(1 + nextA); triangles.Add(1 + a);
        }

        for (int r = 1; r < radialSegments; r++)
        {
            int ringStart = 1 + (r - 1) * angularSegments;
            int nextRingStart = 1 + r * angularSegments;
            for (int a = 0; a < angularSegments; a++)
            {
                int nextA = (a + 1) % angularSegments;
                int v0 = ringStart + a, v1 = ringStart + nextA;
                int v2 = nextRingStart + a, v3 = nextRingStart + nextA;
                triangles.Add(v0); triangles.Add(v1); triangles.Add(v2);
                triangles.Add(v1); triangles.Add(v3); triangles.Add(v2);
            }
        }

        Mesh mesh = new Mesh { name = "CurvedRadarGroundMesh", vertices = vertices.ToArray(), triangles = triangles.ToArray() };
        mesh.RecalculateNormals();
        mf.mesh = mesh;
    }

        /// <summary>
    /// 指定したローカル座標(x, z)における「地球の丸みを反映した地面のY座標」を返す
    /// </summary>
    private float GetCurvedGroundLocalY(float localX, float localZ)
    {
        const double EarthRadiusKm = 6371.0;
        double maxAltKm = maxAltitudeFeet * 0.0003048;

        float horizRatio = new Vector2(localX, localZ).magnitude / domeRadiusUnity;
        float distKm = horizRatio * maxRangeKm;
        double dropKm = (distKm * distKm) / (2.0 * EarthRadiusKm);

        return -(float)(dropKm / maxAltKm) * domeRadiusUnity;
    }

    /// <summary>
    /// 進行方向（Z+）を頂点とする平らな三角形の影オブジェクトを生成する
    /// </summary>
    private GameObject CreateTriangleShadowObject(string hex)
    {
        GameObject shadow = new GameObject($"Shadow_{hex}");
        shadow.transform.SetParent(domeRoot, false);

        MeshFilter mf = shadow.AddComponent<MeshFilter>();
        MeshRenderer mr = shadow.AddComponent<MeshRenderer>();

        // 鋭角な二等辺三角形（Z+が機首方向）
        Mesh mesh = new Mesh { name = "TriangleShadowMesh" };
        mesh.vertices = new Vector3[]
        {
            new Vector3( 0.000f, 0f,  0.028f), // 先端（機首）
            new Vector3( 0.015f, 0f, -0.018f), // 右翼端
            new Vector3(-0.015f, 0f, -0.018f)  // 左翼端
        };
        mesh.triangles = new int[] { 0, 1, 2 };
        mesh.RecalculateNormals();
        mf.mesh = mesh;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        mr.material = new Material(shader);

        return shadow;
    }


}