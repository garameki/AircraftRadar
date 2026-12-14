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
                float candidateYaw = _smoothedHeading + headingOffset;
                float diff = Mathf.Abs(Mathf.DeltaAngle(_targetYaw, candidateYaw));

                // deadbandDegrees(例: 1.8度)以上の変化があったときだけ動かす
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
        if (MagneticFieldSensor.current != null && MagneticFieldSensor.current.enabled)
        {
            Vector3 mag = MagneticFieldSensor.current.magneticField.ReadValue();
            if (mag.sqrMagnitude > 0.01f)
            {
                Vector3 grav = (GravitySensor.current != null && GravitySensor.current.enabled)
                    ? GravitySensor.current.gravity.ReadValue()
                    : new Vector3(0f, -9.81f, 0f);

                Vector3 down = -grav.normalized;
                Vector3 east = Vector3.Cross(down, mag).normalized;
                if (east.sqrMagnitude > 0.001f)
                {
                    Vector3 north = Vector3.Cross(east, down).normalized;

                    Vector3 forwardDevice = new Vector3(0f, 1f, -1f).normalized;
                    Vector3 forwardHorizontal = Vector3.ProjectOnPlane(forwardDevice, down).normalized;

                    float northComp = Vector3.Dot(forwardHorizontal, north);
                    float eastComp = Vector3.Dot(forwardHorizontal, east);

                    // 東西反転修正済み（-eastComp）
                    float angle = Mathf.Atan2(-eastComp, northComp) * Mathf.Rad2Deg;
                    if (angle < 0f) angle += 360f;

                    headingDeg = angle;
                    _sensorSource = "Mag+Grav";
                    return true;
                }
            }
        }
#endif

        if (Input.compass.enabled)
        {
            float legacyHeading = Input.compass.trueHeading > 0.01f
                ? Input.compass.trueHeading
                : Input.compass.magneticHeading;

            if (legacyHeading > 0.01f || Input.compass.timestamp > 0)
            {
                headingDeg = legacyHeading;
                _sensorSource = "LegacyCompass";
                return true;
            }
        }

        _sensorSource = "Waiting...";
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
