using System;
using UnityEngine;
using UnityEngine.Rendering;

public class PitchBlackSphereLighting : MonoBehaviour
{
    [Header("GPS連携（任意：割り当てると現在地の太陽位置を自動計算）")]
    public GpsLocationUpdater gpsUpdater;

    [Header("観測地点（GPS未取得時のデフォルト座標）と時刻")]
    public double latitude = 36.3441287;
    public double longitude = 139.0353159;
    public bool useCurrentTime = true;
    [Range(0, 23)] public int manualHour = 17;
    [Range(0, 59)] public int manualMinute = 30;

    [Header("メイン太陽光（このオブジェクトのDirectional Light）")]
    public Light sunLight;
    public float maxSunIntensity = 1.6f;
    public Gradient sunColor;

    [Header("夜間輪郭用リムライト（斜め後ろ上空から照らすサブLight）")]
    public Light rimLight;
    public float maxNightRimIntensity = 0.7f;
    public Color nightRimColor = new Color(0.25f, 0.45f, 0.85f); // 夜空の青い輪郭光

    [Header("3色環境光（漆黒背景に溶け込まないための陰影）")]
    public Gradient ambientSkyColor;
    public Gradient ambientEquatorColor;
    public Gradient ambientGroundColor;

    [Header("現在の太陽位置（読み取り確認用）")]
    public float currentSunAltitude;
    public float currentSunAzimuth;

    void Awake()
    {
        if (sunLight == null) sunLight = GetComponent<Light>();
        InitializeDefaultGradientsIfEmpty();
    }

    void Start()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
    }

    void Update()
    {
        // GPSが有効な座標を取得済みであれば、観測地点を自動更新
        if (gpsUpdater != null && (gpsUpdater.currentLat != 0.0 || gpsUpdater.currentLon != 0.0))
        {
            latitude = gpsUpdater.currentLat;
            longitude = gpsUpdater.currentLon;
        }

        // 現地時間（端末のタイムゾーン）からUTCを正確に算出
        DateTime targetUtc = useCurrentTime
            ? DateTime.UtcNow
            : new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, manualHour, manualMinute, 0, DateTimeKind.Local).ToUniversalTime();

        CalculateSunPosition(targetUtc, latitude, longitude, out double azimuth, out double altitude);

        currentSunAltitude = (float)altitude;
        currentSunAzimuth = (float)azimuth;

        // Unity座標系（Z+が北、X+が東）に合わせて太陽の向きを反映
        transform.rotation = Quaternion.Euler(currentSunAltitude, currentSunAzimuth + 180f, 0f);

        UpdateLighting(currentSunAltitude);
    }

    private void UpdateLighting(float altitude)
    {
        // 1. 太陽の直射光（高度 -3度 ～ +10度 でフェードアウト）
        if (sunLight != null)
        {
            float sunFactor = Mathf.InverseLerp(-3f, 10f, altitude);
            sunLight.intensity = maxSunIntensity * sunFactor;
            if (sunColor != null)
            {
                sunLight.color = sunColor.Evaluate(Mathf.InverseLerp(-2f, 15f, altitude));
            }
        }

        // 2. 夜間リムライト（太陽が沈むにつれて強くなる逆転フェード）
        if (rimLight != null)
        {
            float nightFactor = 1f - Mathf.InverseLerp(-8f, 2f, altitude);
            rimLight.intensity = maxNightRimIntensity * nightFactor;
            rimLight.color = nightRimColor;
        }

        // 3. 3方向環境光（-12度:夜 ～ +15度:昼）
        float ambientFactor = Mathf.InverseLerp(-12f, 15f, altitude);
        if (ambientSkyColor != null) RenderSettings.ambientSkyColor = ambientSkyColor.Evaluate(ambientFactor);
        if (ambientEquatorColor != null) RenderSettings.ambientEquatorColor = ambientEquatorColor.Evaluate(ambientFactor);
        if (ambientGroundColor != null) RenderSettings.ambientGroundColor = ambientGroundColor.Evaluate(ambientFactor);
    }

    /// <summary>
    /// Inspectorでグラデーションが未設定(真っ白)のままでも昼〜夕方〜夜が綺麗に出るように初期値をセット
    /// </summary>
    private void InitializeDefaultGradientsIfEmpty()
    {
        if (sunColor == null || (sunColor.colorKeys.Length == 2 && sunColor.colorKeys[0].color == Color.white && sunColor.colorKeys[1].color == Color.white))
        {
            sunColor = new Gradient();
            sunColor.SetKeys(
                new[] {
                    new GradientColorKey(new Color(1.0f, 0.35f, 0.1f), 0.0f),  // 日没直前：深い赤橙
                    new GradientColorKey(new Color(1.0f, 0.65f, 0.35f), 0.35f), // 夕方：暖色オレンジ
                    new GradientColorKey(new Color(1.0f, 0.98f, 0.95f), 1.0f)   // 昼間：太陽光ホワイト
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
        }

        if (ambientSkyColor == null || (ambientSkyColor.colorKeys.Length == 2 && ambientSkyColor.colorKeys[0].color == Color.white))
        {
            ambientSkyColor = new Gradient();
            ambientSkyColor.SetKeys(
                new[] {
                    new GradientColorKey(new Color(0.06f, 0.10f, 0.22f), 0.0f), // 夜：深い紺色
                    new GradientColorKey(new Color(0.25f, 0.35f, 0.55f), 0.5f), // 薄明
                    new GradientColorKey(new Color(0.45f, 0.55f, 0.70f), 1.0f)  // 昼：空の環境光
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
        }

        if (ambientEquatorColor == null || (ambientEquatorColor.colorKeys.Length == 2 && ambientEquatorColor.colorKeys[0].color == Color.white))
        {
            ambientEquatorColor = new Gradient();
            ambientEquatorColor.SetKeys(
                new[] {
                    new GradientColorKey(new Color(0.04f, 0.06f, 0.12f), 0.0f), // 夜
                    new GradientColorKey(new Color(0.45f, 0.25f, 0.18f), 0.45f),// 夕焼けの水平線
                    new GradientColorKey(new Color(0.35f, 0.40f, 0.45f), 1.0f)  // 昼
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
        }

        if (ambientGroundColor == null || (ambientGroundColor.colorKeys.Length == 2 && ambientGroundColor.colorKeys[0].color == Color.white))
        {
            ambientGroundColor = new Gradient();
            ambientGroundColor.SetKeys(
                new[] {
                    new GradientColorKey(new Color(0.02f, 0.05f, 0.04f), 0.0f), // 夜：レーダーからの微かな照り返し
                    new GradientColorKey(new Color(0.10f, 0.15f, 0.12f), 1.0f)  // 昼
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
        }
    }

    private void CalculateSunPosition(DateTime utcTime, double lat, double lon, out double azimuth, out double altitude)
    {
        double jd = utcTime.ToOADate() + 2415018.5;
        double d = jd - 2451545.0;
        double g = Deg2Rad((357.529 + 0.98560028 * d) % 360.0);
        double q = (280.459 + 0.98564736 * d) % 360.0;
        double l = Deg2Rad((q + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g)) % 360.0);
        double e = Deg2Rad(23.439 - 0.00000036 * d);
        double ra = Math.Atan2(Math.Cos(e) * Math.Sin(l), Math.Cos(l));
        double dec = Math.Asin(Math.Sin(e) * Math.Sin(l));
        double gmst = (18.697374558 + 24.06570982441908 * d) % 24.0;
        double lmst = (gmst + lon / 15.0) % 24.0;
        double hourAngle = Deg2Rad(lmst * 15.0) - ra;
        double latRad = Deg2Rad(lat);
        double sinAlt = Math.Sin(latRad) * Math.Sin(dec) + Math.Cos(latRad) * Math.Cos(dec) * Math.Cos(hourAngle);
        double altRad = Math.Asin(sinAlt);
        double cosAz = Math.Clamp((Math.Sin(dec) - Math.Sin(altRad) * Math.Sin(latRad)) / (Math.Cos(altRad) * Math.Cos(latRad)), -1.0, 1.0);
        double azRad = Math.Acos(cosAz);
        if (Math.Sin(hourAngle) > 0) azRad = 2 * Math.PI - azRad;

        altitude = Rad2Deg(altRad);
        azimuth = Rad2Deg(azRad);
    }

    private double Deg2Rad(double deg) => deg * Math.PI / 180.0;
    private double Rad2Deg(double rad) => rad * 180.0 / Math.PI;
}
