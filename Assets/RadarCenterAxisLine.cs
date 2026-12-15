using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class RadarCenterAxisLine : MonoBehaviour
{
    [Header("連携コンポーネント（高度倍率の同期用）")]
    public AircraftRadarManager radarManager;

    [Header("ラインの設定")]
    public Material lineMaterial;
    public Color lineColor = new Color(1f, 1f, 1f, 0.7f); // 半透明の白
    public float maxAltitudeFeet = 40000f;
    public float lineWidth = 0.25f; // 線の太さ (km)

    private const float FtToKm = 0.0003048f;
    private LineRenderer _lineRenderer;
    private float _lastScale = -1f;

    void Awake()
    {
        _lineRenderer = GetComponent<LineRenderer>();
        SetupLineRenderer();
    }

    void Start()
    {
        UpdateLineHeight();
    }

    void Update()
    {
        float currentScale = (radarManager != null) ? radarManager.altitudeScale : 1.0f;
        if (!Mathf.Approximately(_lastScale, currentScale))
        {
            UpdateLineHeight();
        }
    }

    private void SetupLineRenderer()
    {
        _lineRenderer.positionCount = 2;
        _lineRenderer.useWorldSpace = false; // 親(0,0,0)基準のローカル座標
        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;
        _lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _lineRenderer.receiveShadows = false;

        if (lineMaterial != null)
        {
            _lineRenderer.sharedMaterial = lineMaterial;
        }
    }

    public void UpdateLineHeight()
    {
        float scale = (radarManager != null) ? radarManager.altitudeScale : 1.0f;
        _lastScale = scale;

        float topY = maxAltitudeFeet * FtToKm * scale;
        _lineRenderer.SetPosition(0, Vector3.zero);
        _lineRenderer.SetPosition(1, new Vector3(0f, topY, 0f));
    }
}
