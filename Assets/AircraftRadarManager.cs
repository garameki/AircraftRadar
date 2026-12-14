using System.Collections.Generic;
using UnityEngine;

public class AircraftRadarManager : MonoBehaviour
{
    [Header("レーダー基準座標（中心 0,0,0）")]
    public double centerLat = 36.3441287;
    public double centerLon = 139.0353159;

    [Header("高度表示の強調倍率")]
    [Range(0.5f, 10.0f)]
    public float altitudeScale = 2.0f;

    [Header("連携コンポーネント")]
    public Transform aircraftPool;
    public RadarSweepController sweepController;

    [Header("スウィープ検知設定")]
    public float pingAngleThreshold = 4.0f;

    [Header("機体タイムアウト設定")]
    [Tooltip("この秒数を超えて位置更新がない機体はレーダーから消去する")]
    public float expireSeconds = 60.0f;

    [Header("テスト用：起動時にダミー20機を配置する")]
    public bool spawnDummyOnStart = false;

    private const double KmPerDegLat = 111.32;
    private double _kmPerDegLon;
    private const float FtToKm = 0.0003048f;

    private AircraftData[] _aircraftPoolArray;
    private float _lastAltitudeScale = -1f;

    void Awake()
    {
        UpdateLonScale();

        if (aircraftPool != null)
        {
            _aircraftPoolArray = aircraftPool.GetComponentsInChildren<AircraftData>(true);
            // 起動時はすべて非表示にして待機
            for (int i = 0; i < _aircraftPoolArray.Length; i++)
            {
                _aircraftPoolArray[i].gameObject.SetActive(false);
            }
        }
    }

    void Start()
    {
        if (spawnDummyOnStart && _aircraftPoolArray != null)
        {
            PlaceDummyAircrafts();
        }
    }

    void Update()
    {
        if (!Mathf.Approximately(_lastAltitudeScale, altitudeScale))
        {
            _lastAltitudeScale = altitudeScale;
            RefreshAllAltitudes();
        }

        if (sweepController == null || _aircraftPoolArray == null) return;

        float currentAngle = (360f - sweepController.CurrentAngle) % 360f;

        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            if (!ac.gameObject.activeInHierarchy) continue;

            // タイムアウト（60秒経過）した機体は自動で非表示にする
            if (ac.elapsedSeconds >= expireSeconds)
            {
                ac.isActiveData = false;
                ac.gameObject.SetActive(false);
                continue;
            }

            float diff = Mathf.Abs(Mathf.DeltaAngle(currentAngle, ac.targetAngle));
            if (diff <= pingAngleThreshold)
            {
                ac.TriggerRadarPing();
            }
        }
    }

    private void UpdateLonScale()
    {
        _kmPerDegLon = KmPerDegLat * System.Math.Cos(centerLat * System.Math.PI / 180.0);
    }

    public void SetRadarCenter(double newLat, double newLon)
    {
        centerLat = newLat;
        centerLon = newLon;
        UpdateLonScale();

        if (_aircraftPoolArray == null) return;
        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            if (!ac.gameObject.activeInHierarchy || !ac.isActiveData) continue;

            Vector3 newPos = LatLonAltToUnityPosition(ac.lat, ac.lon, ac.altitude);
            ac.SyncPosition(newPos, true);
        }
    }

    public void RefreshAllAltitudes()
    {
        if (_aircraftPoolArray == null) return;
        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            if (!ac.gameObject.activeInHierarchy || !ac.isActiveData) continue;

            float newY = ac.altitude * FtToKm * altitudeScale;
            Vector3 pos = ac.transform.position;
            ac.SyncPosition(new Vector3(pos.x, newY, pos.z), true);
        }
    }

    public Vector3 LatLonAltToUnityPosition(double lat, double lon, int altitudeFt)
    {
        float x = (float)((lon - centerLon) * _kmPerDegLon);
        float z = (float)((lat - centerLat) * KmPerDegLat);
        float y = altitudeFt * FtToKm * altitudeScale;

        return new Vector3(x, y, z);
    }

    /// <summary>
    /// APIから受信した航空機配列を、hexコード単位で20機プールへ割り当て・更新する
    /// </summary>
    public void SyncAircraftListFromApi(AircraftItem[] items)
    {
        if (_aircraftPoolArray == null || items == null) return;

        // 1. まず受信した各機体(hex)を既存スロットまたは空きスロットに反映
        for (int i = 0; i < items.Length; i++)
        {
            AircraftItem item = items[i];
            if (string.IsNullOrEmpty(item.hex)) continue;

            // 緯度経度が未取得(0, 0)のデータはスキップ
            if (Mathf.Approximately(item.lat, 0f) && Mathf.Approximately(item.lon, 0f)) continue;

            // 経過秒数は seen_pos を優先（なければ seen を使用）
            float seenSec = item.seen_pos > 0f ? item.seen_pos : item.seen;
            if (seenSec >= expireSeconds) continue;

            AircraftData targetSlot = FindOrAllocateSlot(item.hex);
            if (targetSlot == null) break; // 20機プールが満杯なら終了

            bool wasInactive = !targetSlot.gameObject.activeInHierarchy;
            targetSlot.gameObject.SetActive(true);
            targetSlot.UpdateData(item.hex, item.flight, item.lat, item.lon, item.altitude, item.speed, item.track, seenSec);

            Vector3 pos = LatLonAltToUnityPosition(item.lat, item.lon, item.altitude);
            targetSlot.SyncPosition(pos, wasInactive);
            targetSlot.transform.rotation = Quaternion.Euler(0f, item.track, 0f);
        }
    }

    private AircraftData FindOrAllocateSlot(string hex)
    {
        AircraftData emptySlot = null;

        for (int i = 0; i < _aircraftPoolArray.Length; i++)
        {
            AircraftData ac = _aircraftPoolArray[i];
            // すでに同じhexを表示中ならそのスロットを再利用
            if (ac.gameObject.activeInHierarchy && ac.hex == hex)
            {
                return ac;
            }
            // 空きスロット（非表示）を1つ覚えておく
            if (emptySlot == null && !ac.gameObject.activeInHierarchy)
            {
                emptySlot = ac;
            }
        }
        return emptySlot;
    }

    public void UpdateAircraft(int index, string hex, string flight, float lat, float lon, int altFt, float speedKt, float trackDeg, float seenSeconds = 0f)
    {
        if (_aircraftPoolArray == null || index < 0 || index >= _aircraftPoolArray.Length) return;

        AircraftData ac = _aircraftPoolArray[index];
        bool wasInactive = !ac.gameObject.activeInHierarchy;
        ac.gameObject.SetActive(true);
        ac.UpdateData(hex, flight, lat, lon, altFt, speedKt, trackDeg, seenSeconds);

        Vector3 pos = LatLonAltToUnityPosition(lat, lon, altFt);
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
            float dummyTi = Random.Range(0f, 45f);

            UpdateAircraft(i, $"TEST{i:00}", $"FLT{100 + i}", dummyLat, dummyLon, dummyAlt, 450f, dummyTrack, dummyTi);
        }
    }
}

