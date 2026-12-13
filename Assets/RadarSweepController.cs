using UnityEngine;

public class RadarSweepController : MonoBehaviour
{
    [Header("レーダー地面のRenderer")]
    public Renderer radarGroundRenderer;

    [Header("回転設定")]
    [Tooltip("1秒間に回転する角度（例: 60なら6秒で1周）")]
    public float rotationSpeed = 60f;
    public bool clockwise = true; // 時計回りかどうか

    // 他のスクリプト（飛行機など）から現在の角度を参照するためのプロパティ（0〜360度）
    public float CurrentAngle { get; private set; }

    private Material _radarMaterial;
    private static readonly int SweepAngleID = Shader.PropertyToID("_SweepAngle");

    void Start()
    {
        if (radarGroundRenderer != null)
        {
            _radarMaterial = radarGroundRenderer.material;
        }
    }

    void Update()
    {
        // 角度を進める（時計回りか反時計回りかで符号を変える）
        float direction = clockwise ? 1f : -1f;
        CurrentAngle = (CurrentAngle + rotationSpeed * direction * Time.deltaTime) % 360f;
        if (CurrentAngle < 0f) CurrentAngle += 360f;

        // シェーダーに現在の角度を送る
        if (_radarMaterial != null)
        {
            _radarMaterial.SetFloat(SweepAngleID, CurrentAngle);
        }
    }
}
