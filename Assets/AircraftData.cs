using UnityEngine;
using TMPro;


public class AircraftData : MonoBehaviour
{
    [Header("dump1090 受信データ")]
    public string hex;
    public string flight;
    public float lat;
    public float lon;
    public int altitude;
    public float speed; // ノット (kt)
    public float track; // 進行方向 (0〜360度)

    [Header("経過時間 (Ti) と状態カラー設定")]
    [Tooltip("最終受信からの経過秒数 (dump1090のTi/seen + Unity内の経過時間)")]
    public float elapsedSeconds = 0f;

    public Color freshColor = new Color(0.2f, 1.0f, 0.4f, 1.0f);   // 0秒〜：緑
    public Color warningColor = new Color(1.0f, 0.85f, 0.1f, 1.0f); // 30秒：黄色
    public Color staleColor = new Color(1.0f, 0.15f, 0.1f, 1.0f);   // 60秒〜：赤

    [Header("リアルタイム補間（推測航法）設定")]
    public bool enableDeadReckoning = true;
    public float positionSmoothSpeed = 5.0f;

    [Header("レーダー表示・立体発光設定")]
    public bool isActiveData;
    public float targetAngle;

    [Tooltip("針が通過したときの球体の発光倍率")]
    public float spherePingIntensity = 3.0f;

    [Tooltip("光が消えるまでの時間（秒）")]
    public float fadeDuration = 2.5f;

    [Header("地上矢印の設定（真下に描画）")]
    public Material arrowMaterial;
    public float arrowLength = 10.0f;
    public float arrowWidth = 3.0f;
    public float groundYOffset = 0.5f;

    [Tooltip("針が通過したときの矢印の発光倍率")]
    public float arrowPingIntensity = 4.0f;

    [Header("便名ラベル表示")]
    public TextMeshPro callsignLabel; // Prefab内のCallsignTextを自動取得


    private const float KnotsToKmPerSec = 1.852f / 3600f;

    private Vector3 _predictedPosition;
    private bool _hasInitialPosition = false;

    private Renderer _renderer;
    private MaterialPropertyBlock _propBlock;
    private float _currentBrightness = 0f;

    private Transform _arrowTransform;
    private Renderer _arrowRenderer;
    private MaterialPropertyBlock _arrowPropBlock;
    private static Mesh _sharedArrowMesh;

    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorID = Shader.PropertyToID("_EmissionColor");

    void Awake()
    {
        _renderer = GetComponentInChildren<Renderer>();
        _propBlock = new MaterialPropertyBlock();

        // 子オブジェクトからTextMeshProを自動取得
        if (callsignLabel == null)
        {
            callsignLabel = GetComponentInChildren<TextMeshPro>();
        }

        CreateGroundArrow();
        UpdateVisualColor();
    }

    void Update()
    {
        if (!isActiveData) return;

        // 1. 経過時間 (Ti) を毎フレームカウントアップ
        elapsedSeconds += Time.deltaTime;

        // 2. スウィープ発光の減衰処理
        if (_currentBrightness > 0f)
        {
            _currentBrightness -= Time.deltaTime / fadeDuration;
            if (_currentBrightness < 0f) _currentBrightness = 0f;
        }

        // 3. 経過時間に応じたグラデーション色とスウィープ発光を毎フレーム反映
        UpdateVisualColor();

        // 4. 進行方向(track)と速度(speed)によるリアルタイム補間移動
        if (enableDeadReckoning && _hasInitialPosition && speed > 0f)
        {
            float speedKmPerSec = speed * KnotsToKmPerSec;
            float rad = track * Mathf.Deg2Rad;

            Vector3 velocity = new Vector3(-Mathf.Sin(rad), 0f, -Mathf.Cos(rad)) * speedKmPerSec;
            _predictedPosition += velocity * Time.deltaTime;

            transform.position = Vector3.Lerp(transform.position, _predictedPosition, Time.deltaTime * positionSmoothSpeed);
            UpdateTargetAngle();
        }
    }

    void LateUpdate()
    {
        if (_arrowTransform != null)
        {
            Vector3 pos = transform.position;
            _arrowTransform.position = new Vector3(pos.x, groundYOffset, pos.z);
            _arrowTransform.rotation = Quaternion.Euler(0f, track, 0f);
        }
    }

    /// <summary>
    /// 現在の経過秒数から「緑(0s) -> 黄(30s) -> 赤(60s)」のグラデーション色を計算する
    /// </summary>
    public Color GetCurrentStatusColor()
    {
        if (elapsedSeconds <= 30f)
        {
            // 0秒〜30秒：緑 -> 黄色へ滑らかに変化
            float t = Mathf.Clamp01(elapsedSeconds / 30f);
            return Color.Lerp(freshColor, warningColor, t);
        }
        else
        {
            // 30秒〜60秒：黄色 -> 赤へ滑らかに変化（60秒以降は赤を維持）
            float t = Mathf.Clamp01((elapsedSeconds - 30f) / 30f);
            return Color.Lerp(warningColor, staleColor, t);
        }
    }

    public void SyncPosition(Vector3 newWorldPos, bool snapImmediately = false)
    {
        _predictedPosition = newWorldPos;

        if (!_hasInitialPosition || snapImmediately || Vector3.Distance(transform.position, newWorldPos) > 5.0f)
        {
            transform.position = newWorldPos;
            _hasInitialPosition = true;
        }

        UpdateTargetAngle();
    }

    private void UpdateTargetAngle()
    {
        float angle = Mathf.Atan2(transform.position.x, transform.position.z) * Mathf.Rad2Deg;
        if (angle < 0f) angle += 360f;
        targetAngle = angle;
    }

    private void CreateGroundArrow()
    {
        GameObject arrowObj = new GameObject("GroundArrow");
        arrowObj.transform.SetParent(transform, false);

        MeshFilter mf = arrowObj.AddComponent<MeshFilter>();
        _arrowRenderer = arrowObj.AddComponent<MeshRenderer>();

        if (_sharedArrowMesh == null)
        {
            _sharedArrowMesh = BuildArrowMesh();
        }
        mf.sharedMesh = _sharedArrowMesh;
        _arrowRenderer.sharedMaterial = arrowMaterial;

        _arrowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _arrowRenderer.receiveShadows = false;

        _arrowTransform = arrowObj.transform;
        Vector3 parentScale = transform.lossyScale;
        _arrowTransform.localScale = new Vector3(
            arrowWidth / parentScale.x,
            1f / parentScale.y,
            arrowLength / parentScale.z
        );
    }

    private static Mesh BuildArrowMesh()
    {
        Mesh mesh = new Mesh { name = "RadarGroundArrowMesh" };

        Vector3[] vertices = new Vector3[]
        {
            new Vector3( 0.00f, 0f,  0.50f),
            new Vector3( 0.50f, 0f,  0.00f),
            new Vector3( 0.18f, 0f,  0.00f),
            new Vector3( 0.18f, 0f, -0.50f),
            new Vector3(-0.18f, 0f, -0.50f),
            new Vector3(-0.18f, 0f,  0.00f),
            new Vector3(-0.50f, 0f,  0.00f)
        };

        int[] triangles = new int[]
        {
            0, 1, 6,
            2, 3, 4,
            2, 4, 5
        };

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        return mesh;
    }

    public void TriggerRadarPing()
    {
        _currentBrightness = 1.0f;
        UpdateVisualColor();
    }

    private void UpdateVisualColor()
    {
        float pingT = _currentBrightness * _currentBrightness;
        Color statusColor = GetCurrentStatusColor(); // 現在の経過時間に応じた色（緑〜黄〜赤）

        // 1. 上空の球体：本体色を現在の状態色にし、針通過時はその色で強くEmission発光
        if (_renderer != null)
        {
            Color bodyBase = statusColor * 0.75f; // 太陽光で白飛びしすぎないよう少し落ち着いたトーン
            bodyBase.a = 1.0f;

            Color pingEmission = statusColor * spherePingIntensity;
            Color currentEmission = Color.Lerp(Color.black, pingEmission, pingT);

            _renderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorID, bodyBase);
            _propBlock.SetColor(EmissionColorID, currentEmission);
            _renderer.SetPropertyBlock(_propBlock);
        }

        // 2. 地上の矢印：待機中は現在の状態色の15%の明るさ、針通過時はその色で強く発光
        if (_arrowRenderer != null)
        {
            if (_arrowPropBlock == null) _arrowPropBlock = new MaterialPropertyBlock();

            Color idleArrowColor = statusColor * 0.15f;
            idleArrowColor.a = statusColor.a;

            Color brightArrowColor = statusColor * arrowPingIntensity;
            brightArrowColor.a = statusColor.a;

            Color currentArrowColor = Color.Lerp(idleArrowColor, brightArrowColor, pingT);

            _arrowRenderer.GetPropertyBlock(_arrowPropBlock);
            _arrowPropBlock.SetColor(BaseColorID, currentArrowColor);
            _arrowRenderer.SetPropertyBlock(_arrowPropBlock);
        }

        // 3. 便名テキストの色も状態色とスウィープ発光に連動
        if (callsignLabel != null)
        {
            Color textIdle = statusColor * 0.6f;
            textIdle.a = 0.85f;
            Color textBright = statusColor * 1.5f;
            textBright.a = 1.0f;
            callsignLabel.color = Color.Lerp(textIdle, textBright, pingT);
            callsignLabel.text = $"{flight}\n<size=70%>{altitude:N0}ft</size>";
        }
    }

    /// <summary>
    /// dump1090の受信データ（Ti / seenSeconds を含む）で機体情報を更新する
    /// </summary>
    public void UpdateData(string hexCode, string callsign, float latitude, float longitude, int alt, float spd, float trk, float seenSeconds = 0f)
    {
        hex = hexCode;
        flight = string.IsNullOrEmpty(callsign) ? hexCode : callsign.Trim();
        lat = latitude;
        lon = longitude;
        altitude = alt;
        speed = spd;
        track = trk;
        elapsedSeconds = seenSeconds; // dump1090のTi(経過秒数)をセット
        isActiveData = true;

        // 便名テキストを更新（空ならhexコードを表示）
        if (callsignLabel != null)
        {
            callsignLabel.text = flight;
        }

    }
}
