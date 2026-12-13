using UnityEngine;

public class AircraftData : MonoBehaviour
{
    [Header("dump1090 受信データ")]
    public string hex;
    public string flight;
    public float lat;
    public float lon;
    public int altitude;
    public float speed;
    public float track;

    [Header("レーダー表示・立体発光設定")]
    public bool isActiveData;
    public float targetAngle;

    [Tooltip("太陽に照らされる球体の基本色")]
    public Color baseBodyColor = new Color(0.2f, 0.7f, 0.3f, 1.0f);

    [Tooltip("針が通過したときの発光色（HDR）")]
    [ColorUsage(true, true)]
    public Color pingEmissionColor = new Color(0.3f, 2.5f, 0.6f, 1.0f);

    [Tooltip("光が消えるまでの時間（秒）")]
    public float fadeDuration = 2.5f;

    [Header("地上矢印の設定（真下に描画）")]
    public Material arrowMaterial;
    public Color arrowColor = new Color(0.2f, 1.0f, 0.4f, 1.0f);
    public float arrowLength = 10.0f;
    public float arrowWidth = 3.0f;
    public float groundYOffset = 0.5f;


    [Tooltip("針が通過したときの矢印の発光倍率（大きいほど強く光る）")]
    public float arrowPingIntensity = 4.0f;
    private Renderer _renderer;
    private MaterialPropertyBlock _propBlock;
    private float _currentBrightness = 0f;

    // 地上矢印用の変数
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
        UpdateVisualColor();

        CreateGroundArrow();
    }

    void Update()
    {
        if (_currentBrightness > 0f)
        {
            _currentBrightness -= Time.deltaTime / fadeDuration;
            if (_currentBrightness < 0f) _currentBrightness = 0f;
            UpdateVisualColor();
        }
    }

    void LateUpdate()
    {
        // 矢印を常に「飛行機の真下の地上(Y = groundYOffset)」に配置し、進行方向(track)を向ける
        if (_arrowTransform != null)
        {
            Vector3 pos = transform.position;
            _arrowTransform.position = new Vector3(pos.x, groundYOffset, pos.z);
            _arrowTransform.rotation = Quaternion.Euler(0f, track, 0f);
        }
    }

    /// <summary>
    /// 後からC#スクリプトで矢印の色を自由に変更するためのメソッド
    /// </summary>
        // 2. SetArrowColor() も現在の明るさを即座に反映するように更新
    public void SetArrowColor(Color newColor)
    {
        arrowColor = newColor;
        UpdateVisualColor();
    }

//    public void SetArrowColor(Color newColor)
//    {
//        arrowColor = newColor;
//        if (_arrowRenderer == null) return;
//
//        if (_arrowPropBlock == null) _arrowPropBlock = new MaterialPropertyBlock();
//        _arrowRenderer.GetPropertyBlock(_arrowPropBlock);
//        _arrowPropBlock.SetColor(BaseColorID, arrowColor);
//        _arrowRenderer.SetPropertyBlock(_arrowPropBlock);
//    }

    private void CreateGroundArrow()
    {
        GameObject arrowObj = new GameObject("GroundArrow");
        // 飛行機が非表示になったら矢印も一緒に隠れるように子オブジェクトにする
        arrowObj.transform.SetParent(transform, false);

        MeshFilter mf = arrowObj.AddComponent<MeshFilter>();
        _arrowRenderer = arrowObj.AddComponent<MeshRenderer>();

        if (_sharedArrowMesh == null)
        {
            _sharedArrowMesh = BuildArrowMesh();
        }
        mf.sharedMesh = _sharedArrowMesh;
        _arrowRenderer.sharedMaterial = arrowMaterial;

        // 影の計算をオフにして軽量化
        _arrowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _arrowRenderer.receiveShadows = false;

        // 2. CreateGroundArrow() の一番下（113行目付近）：親のScale(1.5)の影響を受けないようにする
        _arrowTransform = arrowObj.transform;
        Vector3 parentScale = transform.lossyScale;
            _arrowTransform.localScale = new Vector3(
            arrowWidth / parentScale.x,
            1f / parentScale.y,
            arrowLength / parentScale.z
        );

        SetArrowColor(arrowColor);


    //    _arrowTransform = arrowObj.transform;
    //    _arrowTransform.localScale = new Vector3(arrowWidth, 1f, arrowLength);

    //    SetArrowColor(arrowColor);
    }

    // 北(+Z)を向いた基準サイズ(幅1, 長さ1)の矢印メッシュを生成
    private static Mesh BuildArrowMesh()
    {
        Mesh mesh = new Mesh { name = "RadarGroundArrowMesh" };

        // 7頂点の矢印形状（先端 + 傘部分 + 軸部分）
        Vector3[] vertices = new Vector3[]
        {
            new Vector3( 0.00f, 0f,  0.50f), // 0: 先端
            new Vector3( 0.50f, 0f,  0.00f), // 1: 右翼
            new Vector3( 0.18f, 0f,  0.00f), // 2: 右付け根
            new Vector3( 0.18f, 0f, -0.50f), // 3: 右後端
            new Vector3(-0.18f, 0f, -0.50f), // 4: 左後端
            new Vector3(-0.18f, 0f,  0.00f), // 5: 左付け根
            new Vector3(-0.50f, 0f,  0.00f)  // 6: 左翼
        };

        // 上向き(+Y)法線になる時計回りの三角形インデックス
        int[] triangles = new int[]
        {
            0, 1, 6, // 矢じり（三角形）
            2, 3, 4, // 軸（右側）
            2, 4, 5  // 軸（左側）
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

       // 1. UpdateVisualColor() を以下に置き換え（球体と矢印の両方を減衰発光させる）
    private void UpdateVisualColor()
    {
        float t = _currentBrightness * _currentBrightness;

        // 上空の球体の発光更新
        if (_renderer != null)
        {
            Color currentEmission = Color.Lerp(Color.black, pingEmissionColor, t);
            _renderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorID, baseBodyColor);
            _propBlock.SetColor(EmissionColorID, currentEmission);
            _renderer.SetPropertyBlock(_propBlock);
        }

               // 地上の矢印の発光更新（待機中は暗め、針通過時は arrowPingIntensity 倍で強く発光）
        if (_arrowRenderer != null)
        {
            if (_arrowPropBlock == null) _arrowPropBlock = new MaterialPropertyBlock();

            Color idleArrowColor = arrowColor * 0.15f; // 待機中の明るさ（15%）
            idleArrowColor.a = arrowColor.a;

            Color brightArrowColor = arrowColor * arrowPingIntensity; // 通過時の強発光
            brightArrowColor.a = arrowColor.a;

            Color currentArrowColor = Color.Lerp(idleArrowColor, brightArrowColor, t);

            _arrowRenderer.GetPropertyBlock(_arrowPropBlock);
            _arrowPropBlock.SetColor(BaseColorID, currentArrowColor);
            _arrowRenderer.SetPropertyBlock(_arrowPropBlock);
        }

    }

    public void UpdateData(string hexCode, string callsign, float latitude, float longitude, int alt, float spd, float trk)
    {
        hex = hexCode;
        flight = string.IsNullOrEmpty(callsign) ? hexCode : callsign.Trim();
        lat = latitude;
        lon = longitude;
        altitude = alt;
        speed = spd;
        track = trk;
        isActiveData = true;
    }
}
