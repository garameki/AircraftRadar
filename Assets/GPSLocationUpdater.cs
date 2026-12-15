using System.Collections;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

public class GpsLocationUpdater : MonoBehaviour
{
    [Header("連携コンポーネント")]
    public AircraftRadarManager radarManager;

    [Header("GPS更新設定")]
    [Tooltip("GPS位置を取得してレーダー中心と移動方位を更新する間隔（秒）")]
    [Min(1f)]
    public float updateIntervalSeconds = 5.0f;

    [Tooltip("測位精度の目安（メートル）")]
    public float desiredAccuracyMeters = 5f;

    [Tooltip("位置更新を検知する最小移動距離（メートル）")]
    public float updateDistanceMeters = 2f;

    [Header("現在のステータス・移動ベアリング（確認用）")]
    public string gpsStatusText = "未開始";
    public double currentLat;
    public double currentLon;
    public float currentSpeedMps;      // 現在の移動速度 (m/s)
    public float currentGpsBearing;    // GPS軌跡から算出した進行方向 (0〜360度)
    public bool hasValidGpsBearing;    // 有効な移動方位が得られているか

    private Coroutine _gpsCoroutine;
    private double _prevLat;
    private double _prevLon;
    private double _prevTimestamp;
    private bool _hasPrevLocation = false;

    void Start()
    {
        StartGpsTracking();
    }

    public void StartGpsTracking()
    {
        if (_gpsCoroutine != null)
        {
            StopCoroutine(_gpsCoroutine);
        }
        _gpsCoroutine = StartCoroutine(GpsLoopCoroutine());
    }

    private IEnumerator GpsLoopCoroutine()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!Permission.HasUserAuthorizedPermission(Permission.FineLocation))
        {
            gpsStatusText = "位置情報権限をリクエスト中...";
            Permission.RequestUserPermission(Permission.FineLocation);
            yield return new WaitForSeconds(1.0f);

            float waitPerm = 0f;
            while (!Permission.HasUserAuthorizedPermission(Permission.FineLocation) && waitPerm < 15f)
            {
                yield return new WaitForSeconds(0.5f);
                waitPerm += 0.5f;
            }

            if (!Permission.HasUserAuthorizedPermission(Permission.FineLocation))
            {
                gpsStatusText = "位置情報権限が拒否されました";
                yield break;
            }
        }
#endif

        if (!Input.location.isEnabledByUser)
        {
            gpsStatusText = "端末のGPS設定がオフです";
            yield break;
        }

        gpsStatusText = "GPS初期化中...";
        Input.location.Start(desiredAccuracyMeters, updateDistanceMeters);

        int maxWait = 20;
        while (Input.location.status == LocationServiceStatus.Initializing && maxWait > 0)
        {
            yield return new WaitForSeconds(1f);
            maxWait--;
        }

        if (maxWait <= 0 || Input.location.status == LocationServiceStatus.Failed)
        {
            gpsStatusText = "GPS測位に失敗しました";
            yield break;
        }

        gpsStatusText = "GPS測位中（正常）";

        while (true)
        {
            if (Input.location.status == LocationServiceStatus.Running)
            {
                LocationInfo data = Input.location.lastData;
                currentLat = data.latitude;
                currentLon = data.longitude;

                UpdateMovementBearing(currentLat, currentLon, data.timestamp);

                if (radarManager != null)
                {
                    radarManager.SetRadarCenter(currentLat, currentLon);
                }
            }

            yield return new WaitForSeconds(updateIntervalSeconds);
        }
    }

    /// <summary>
    /// 前回のGPS座標との差分から移動速度(m/s)と進行方位(ベアリング 0〜360度)を算出する
    /// </summary>
    private void UpdateMovementBearing(double lat, double lon, double timestamp)
    {
        if (!_hasPrevLocation)
        {
            _prevLat = lat;
            _prevLon = lon;
            _prevTimestamp = timestamp;
            _hasPrevLocation = true;
            hasValidGpsBearing = false;
            return;
        }

        double dt = timestamp - _prevTimestamp;
        if (dt <= 0.1) return; // 新しいGPSサンプルがまだ来ていない場合はスキップ

        // 2点間の距離(m)と方位角(deg)を計算
        double distMeters = CalculateDistanceMeters(_prevLat, _prevLon, lat, lon);
        currentSpeedMps = (float)(distMeters / dt);

        // GPS誤差による停止中の誤検知を防ぐため、最低3m以上移動したときのみベアリングを更新
        if (distMeters >= 3.0)
        {
            currentGpsBearing = CalculateBearingDegrees(_prevLat, _prevLon, lat, lon);
            hasValidGpsBearing = true;
        }
        else if (currentSpeedMps < 0.5f)
        {
            hasValidGpsBearing = false;
        }

        _prevLat = lat;
        _prevLon = lon;
        _prevTimestamp = timestamp;
    }

    private static double CalculateDistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000.0; // 地球半径 (m)
        double dLat = (lat2 - lat1) * System.Math.PI / 180.0;
        double dLon = (lon2 - lon1) * System.Math.PI / 180.0;
        double rLat1 = lat1 * System.Math.PI / 180.0;
        double rLat2 = lat2 * System.Math.PI / 180.0;

        double a = System.Math.Sin(dLat / 2) * System.Math.Sin(dLat / 2) +
                   System.Math.Cos(rLat1) * System.Math.Cos(rLat2) *
                   System.Math.Sin(dLon / 2) * System.Math.Sin(dLon / 2);
        double c = 2 * System.Math.Atan2(System.Math.Sqrt(a), System.Math.Sqrt(1 - a));
        return R * c;
    }

    private static float CalculateBearingDegrees(double lat1, double lon1, double lat2, double lon2)
    {
        double rLat1 = lat1 * System.Math.PI / 180.0;
        double rLat2 = lat2 * System.Math.PI / 180.0;
        double dLon = (lon2 - lon1) * System.Math.PI / 180.0;

        double y = System.Math.Sin(dLon) * System.Math.Cos(rLat2);
        double x = System.Math.Cos(rLat1) * System.Math.Sin(rLat2) -
                   System.Math.Sin(rLat1) * System.Math.Cos(rLat2) * System.Math.Cos(dLon);

        float brng = (float)(System.Math.Atan2(y, x) * 180.0 / System.Math.PI);
        if (brng < 0f) brng += 360f;
        return brng;
    }

    void OnDestroy()
    {
        if (Input.location.status == LocationServiceStatus.Running)
        {
            Input.location.Stop();
        }
    }
}
