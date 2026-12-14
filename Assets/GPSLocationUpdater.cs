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
    [Tooltip("GPS位置を取得してレーダー中心を更新する間隔（秒）")]
    [Min(1f)]
    public float updateIntervalSeconds = 15.0f;

    [Tooltip("測位精度の目安（メートル）")]
    public float desiredAccuracyMeters = 10f;

    [Tooltip("位置更新を検知する最小移動距離（メートル）")]
    public float updateDistanceMeters = 5f;

    [Header("現在のステータス（確認用・読み取り専用）")]
    public string gpsStatusText = "未開始";
    public double currentLat;
    public double currentLon;

    private Coroutine _gpsCoroutine;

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
        // Androidの位置情報パーミッション確認・リクエスト
        if (!Permission.HasUserAuthorizedPermission(Permission.FineLocation))
        {
            gpsStatusText = "位置情報権限をリクエスト中...";
            Permission.RequestUserPermission(Permission.FineLocation);
            yield return new WaitForSeconds(1.0f);

            // ユーザーがダイアログに答えるまで最大15秒待機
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

        // 端末のGPS（位置情報サービス）がオンになっているか確認
        if (!Input.location.isEnabledByUser)
        {
            gpsStatusText = "端末のGPS設定がオフです";
            yield break;
        }

        // GPSサービス開始
        gpsStatusText = "GPS初期化中...";
        Input.location.Start(desiredAccuracyMeters, updateDistanceMeters);

        // 初期化完了まで最大20秒待機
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

        // 指定秒数（デフォルト15秒）ごとに最新の緯度・経度を取得してレーダー中心を更新
        while (true)
        {
            if (Input.location.status == LocationServiceStatus.Running)
            {
                LocationInfo data = Input.location.lastData;
                currentLat = data.latitude;
                currentLon = data.longitude;

                if (radarManager != null)
                {
                    radarManager.SetRadarCenter(currentLat, currentLon);
                }
            }

            yield return new WaitForSeconds(updateIntervalSeconds);
        }
    }

    void OnDestroy()
    {
        if (Input.location.status == LocationServiceStatus.Running)
        {
            Input.location.Stop();
        }
    }
}
