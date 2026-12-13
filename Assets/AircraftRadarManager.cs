using UnityEngine;

public class AircraftRadarManager : MonoBehaviour
{
    [Header("レーダー基準座標（中心 0,0,0）")]
    public double centerLat = 36.3441287;
    public double centerLon = 139.0353159;

    [Header("高度表示の強調倍率")]
    [Tooltip("1.0 = 実寸(1ユニット=1km)、2.0〜3.0 = 高度差を分かりやすく強調")]
    [Range(0.5f, 10.0f)]
    public float altitudeScale = 2.0f;

    [Header("連携コンポーネント")]
    public Transform aircraftPool;
    public RadarSweepController sweepController; // 針の回転スクリプト

    [Header("スウィープ検知設定")]
    [Tooltip("針が通過したとみなす角度の幅（度）")]
    public float pingAngleThreshold = 4.0f;

    [Header("テスト用：起動時にダミー20機を配置する")]
    public bool spawnDummyOnStart = true;

    private const double KmPerDegLat = 111.32;
    private double _kmPerDegLon;
    private const float FtToKm = 0.0003048f;

    private AircraftData[] _aircraftPoolArray;
    private float _prevSweepAngle;

        void Awake()
    {
        UpdateLonScale();

        if (aircraftPool != null)
        {
            _aircraftPoolArray = aircraftPool.GetComponentsInChildren<AircraftData>(true);
        }
    }

    private void UpdateLonScale()
    {
        _kmPerDegLon = KmPerDegLat * System.Math.Cos(centerLat * System.Math.PI / 180.0);
    }

    /// <summary>
    /// API等から新しい中心位置(緯度・経度)を受け取ったときに呼び出す
    /// </summary>
    public void SetRadarCenter(double newLat, double newLon)
    {
        centerLat = newLat;
        centerLon = newLon;
        UpdateLonScale();

        // すでに表示中の全20機のUnity座標(X, Y, Z)を新しい中心基準で即座に再計算
        if (_aircraftPoolArray == null) return;
        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            if (!ac.gameObject.activeInHierarchy || !ac.isActiveData) continue;

            Vector3 newPos = LatLonAltToUnityPosition(ac.lat, ac.lon, ac.altitude);
            ac.SyncPosition(newPos, true);
        }
    }


    void Start()
    {
        if (sweepController != null)
        {
            _prevSweepAngle = sweepController.CurrentAngle;
        }

        if (spawnDummyOnStart && _aircraftPoolArray != null)
        {
            PlaceDummyAircrafts();
        }
    }
    private float _lastAltitudeScale = -1f;

    void Update()
    {
        if (sweepController == null || _aircraftPoolArray == null) return;

 // Inspectorで高度倍率が変更されたら、全機体の高さを即座に再計算
        if (!Mathf.Approximately(_lastAltitudeScale, altitudeScale))
        {
            _lastAltitudeScale = altitudeScale;
            RefreshAllAltitudes();
        }


        // シェーダー側の回転方向と合わせるために角度の向きを反転
        float currentAngle = (360f - sweepController.CurrentAngle) % 360f;

        // 20機すべてに対して、今フレームで針が機体の角度を通過したかチェック
        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            if (!ac.gameObject.activeInHierarchy) continue;

            // 現在の針の角度と機体の方位角の差がしきい値以内なら発光させる
            float diff = Mathf.Abs(Mathf.DeltaAngle(currentAngle, ac.targetAngle));
            if (diff <= pingAngleThreshold)
            {
                ac.TriggerRadarPing();
            }
        }

        _prevSweepAngle = currentAngle;
    }

    public Vector3 LatLonAltToUnityPosition(double lat, double lon, int altitudeFt)
    {
        float x = (float)((lon - centerLon) * _kmPerDegLon);
        float z = (float)((lat - centerLat) * KmPerDegLat);
        float y = altitudeFt * FtToKm * altitudeScale;

        return new Vector3(x, y, z);
    }

   public void UpdateAircraft(int index, string hex, string flight, float lat, float lon, int altFt, float speedKt, float trackDeg, float seenSeconds = 0f)
    {
        if (_aircraftPoolArray == null || index < 0 || index >= _aircraftPoolArray.Length) return;

        AircraftData ac = _aircraftPoolArray[index];
        bool wasInactive = !ac.gameObject.activeInHierarchy;
        ac.gameObject.SetActive(true);
        ac.UpdateData(hex, flight, lat, lon, altFt, speedKt, trackDeg, seenSeconds);

        Vector3 pos = LatLonAltToUnityPosition(lat, lon, altFt);
        // 初回表示時は即座に配置、更新時は推測航法と滑らかに同期
        ac.SyncPosition(pos, wasInactive);
        ac.transform.rotation = Quaternion.Euler(0f, trackDeg, 0f);
    }

    private void PlaceDummyAircrafts()
    {
        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            float dummyLat = (float)(centerLat + Random.Range(-0.8f, 0.8f));
            float dummyLon = (float)(centerLon + Random.Range(-0.9f, 0.9f));
            int dummyAlt = Random.Range(3000, 38000);
            float dummyTrack = Random.Range(0f, 360f);
            float dummyTi = Random.Range(0f, 45f); // 動作確認用に0〜45秒の初期経過時間を設定

            UpdateAircraft(i, $"TEST{i:00}", $"FLT{100 + i}", dummyLat, dummyLon, dummyAlt, 450f, dummyTrack, dummyTi);
        }
    }

        /// <summary>
    /// 高度倍率（altitudeScale）が変わったときに全機体のY座標を即座に更新する
    /// </summary>
    public void RefreshAllAltitudes()
    {
        if (_aircraftPoolArray == null) return;
        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            if (!ac.gameObject.activeInHierarchy || !ac.isActiveData) continue;

            float newY = ac.altitude * FtToKm * altitudeScale;
            Vector3 pos = ac.transform.position;
            ac.transform.position = new Vector3(pos.x, newY, pos.z);
            ac.SyncPosition(new Vector3(pos.x, newY, pos.z), true);
        }
    }

}
