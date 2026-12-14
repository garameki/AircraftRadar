using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class RadarCameraController : MonoBehaviour
{
    [Header("操作モード設定")]
    public bool useCompass = true;

    [Tooltip("スワイプ操作後、何秒で自動コンパス連動に戻るか（0なら戻らない）")]
    public float autoResumeCompassDelay = 3.0f;

    [Header("回転スピード・滑らかさ設定")]
    public float dragSensitivity = 0.25f;
    public float smoothSpeed = 8.0f;

    [Header("センサーノイズ除去（テーブル置き時のブルブル防止）")]
    [Tooltip("アベレージングの強さ（小さいほど滑らか・ノイズに強い。推奨: 0.1〜0.25）")]
    [Range(0.02f, 1.0f)]
    public float sensorAveragingFactor = 0.15f;

    [Tooltip("不感帯（デッドバンド）：この角度(度)未満の微振動は無視してピタッと止める")]
    [Range(0f, 5.0f)]
    public float deadbandDegrees = 1.8f;

    [Header("方位補正・デバッグ")]
    public float headingOffset = 0f;
    public bool showDebugInfo = true;

    private float _targetYaw = 0f;
    private float _currentYaw = 0f;
    private bool _isDragging = false;
    private Vector2 _pressStartPos;
    private Vector2 _lastPointerPos;

    private float _manualOverrideTimer = 0f;
    private float _smoothedHeading = 0f; // アベレージング後の角度
    private bool _hasFirstHeading = false;
    private string _sensorSource = "None";

    void Start()
    {
        _currentYaw = transform.eulerAngles.y;
        _targetYaw = _currentYaw;

        EnableAllCompassSensors();
    }

    private void EnableAllCompassSensors()
    {
#if ENABLE_INPUT_SYSTEM
        if (MagneticFieldSensor.current != null) InputSystem.EnableDevice(MagneticFieldSensor.current);
        if (GravitySensor.current != null) InputSystem.EnableDevice(GravitySensor.current);
        if (AttitudeSensor.current != null) InputSystem.EnableDevice(AttitudeSensor.current);
#endif
        Input.compass.enabled = true;
    }

    void Update()
    {
        HandleManualInput();

        if (!_isDragging && _manualOverrideTimer > 0f)
        {
            _manualOverrideTimer -= Time.deltaTime;
        }

        if (TryGetDeviceHeading(out float rawHeading))
        {
            // 1. 指数移動平均（アベレージング）で高周波ノイズを除去（360度境界対応）
            if (!_hasFirstHeading)
            {
                _smoothedHeading = rawHeading;
                _hasFirstHeading = true;
            }
            else
            {
                _smoothedHeading = Mathf.LerpAngle(_smoothedHeading, rawHeading, sensorAveragingFactor);
            }

            // 2. コンパス自動追従中なら、不感帯（deadband）を超えたときだけ目標角度を更新
            if (!_isDragging && _manualOverrideTimer <= 0f && useCompass)
            {
                float candidateYaw = (_smoothedHeading + headingOffset) % 360f;
                if (candidateYaw < 0f) candidateYaw += 360f;

                float diff = Mathf.Abs(Mathf.DeltaAngle(_targetYaw, candidateYaw));

                if (diff >= deadbandDegrees)
                {
                    _targetYaw = candidateYaw;
                }
            }
        }

        _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, Time.deltaTime * smoothSpeed);
        transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }
      private bool TryGetDeviceHeading(out float headingDeg)
    {
        headingDeg = 0f;

#if ENABLE_INPUT_SYSTEM
        if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
        {
            Quaternion att = AttitudeSensor.current.attitude.ReadValue();
            // センサー初期化直後のゼロクォータニオンを除外
            if (att.x != 0f || att.y != 0f || att.z != 0f || att.w != 0f)
            {
                // Androidの右手系(Z上・Y北・X東)からUnityの左手系(Y上・Z北・X東)へ変換
                Quaternion unityRot = new Quaternion(att.x, att.z, att.y, -att.w);

                // 横画面(LandscapeLeft: USB端子が右)における「カメラが向いている奥方向」
                // 画面の奥(Vector3.forward)と画面の上(Vector3.up)をブレンドすることで
                // 水平置きでも垂直立てでも同じ方角を指す
                Vector3 deviceForward = unityRot * new Vector3(0f, 0.3f, 1f).normalized;

                // 水平面(X-Z平面)上の北(Z+)基準の角度(0〜360度)を算出
                float angle = Mathf.Atan2(deviceForward.x, deviceForward.z) * Mathf.Rad2Deg;
                if (angle < 0f) angle += 360f;

                headingDeg = angle;
                _sensorSource = "Attitude(OS Fusion)";
                return true;
            }
        }
#endif
        return false;
    }


    private void HandleManualInput()
    {
#if ENABLE_INPUT_SYSTEM
        if (Pointer.current != null)
        {
            if (Pointer.current.press.wasPressedThisFrame)
            {
                _isDragging = true;
                _pressStartPos = Pointer.current.position.ReadValue();
                _lastPointerPos = _pressStartPos;
            }
            else if (Pointer.current.press.isPressed && _isDragging)
            {
                Vector2 currentPos = Pointer.current.position.ReadValue();
                float deltaX = currentPos.x - _lastPointerPos.x;
                _lastPointerPos = currentPos;

                if (Mathf.Abs(currentPos.x - _pressStartPos.x) > 15f)
                {
                    _targetYaw += deltaX * dragSensitivity;
                    if (autoResumeCompassDelay > 0f)
                    {
                        _manualOverrideTimer = autoResumeCompassDelay;
                    }
                }
            }
            else if (Pointer.current.press.wasReleasedThisFrame)
            {
                _isDragging = false;
            }
        }
#endif
    }

        /// <summary>
    /// 画面の自動回転（縦・横・逆さま）に合わせて方位角を自動補正する
    /// </summary>
    private float GetScreenOrientationOffset()
    {
        switch (Screen.orientation)
        {
            case ScreenOrientation.Portrait:
                return 0f;
            case ScreenOrientation.LandscapeLeft:
                // 端末を反時計回り(左)に90度倒した状態 -> 物理的な上辺は左(-90度)を向くため+90度補正
                return 90f;
            case ScreenOrientation.LandscapeRight:
                // 端末を時計回り(右)に90度倒した状態 -> 物理的な上辺は右(+90度)を向くため-90度補正
                return -90f;
            case ScreenOrientation.PortraitUpsideDown:
                return 180f;
            default:
                return 0f;
        }
    }


    void OnGUI()
    {
        if (!showDebugInfo) return;

        GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = 32 };
        style.normal.textColor = Color.green;

        string status = $"Source: {_sensorSource} / Smoothed: {_smoothedHeading:F1}°\n" +
                        $"Yaw: {_currentYaw:F1}° / Timer: {_manualOverrideTimer:F1}s";
        GUI.Label(new Rect(30, 30, 900, 150), status, style);
    }
}
