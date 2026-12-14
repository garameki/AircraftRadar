using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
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

    [Header("カメラ距離（ピンチズーム）設定")]
    [Tooltip("CameraPivotの子にあるMain Camera（未指定時は自動取得）")]
    public Transform targetCamera;

    [Tooltip("最小距離（km）＝一番近づいた状態")]
    public float minZoomDistance = 30f;

    [Tooltip("最大距離（km）＝一番引いた状態")]
    public float maxZoomDistance = 260f;

    [Tooltip("スマホのピンチ感度")]
    public float pinchSensitivity = 0.2f;

    [Tooltip("PCテスト用：マウスホイールのズーム感度")]
    public float scrollSensitivity = 15f;

    [Tooltip("ズーム変化の滑らかさ")]
    public float zoomSmoothSpeed = 10f;

    [Header("センサーノイズ除去（テーブル置き時のブルブル防止）")]
    [Range(0.02f, 1.0f)]
    public float sensorAveragingFactor = 0.15f;

    [Range(0f, 5.0f)]
    public float deadbandDegrees = 1.8f;

    [Header("方位補正・デバッグ")]
    public float headingOffset = 0f;
    public bool showDebugInfo = false;

    private float _targetYaw = 0f;
    private float _currentYaw = 0f;
    private bool _isDragging = false;
    private bool _isPinching = false;
    private Vector2 _pressStartPos;
    private Vector2 _lastPointerPos;
    private float _prevPinchDistance = 0f;

    // ズーム距離管理用
    private Vector3 _cameraLocalDir;
    private float _targetZoomDistance;
    private float _currentZoomDistance;

    private float _manualOverrideTimer = 0f;
    private float _smoothedHeading = 0f;
    private bool _hasFirstHeading = false;
    private string _sensorSource = "None";

    void Start()
    {
        _currentYaw = transform.eulerAngles.y;
        _targetYaw = _currentYaw;

        // 子オブジェクトのカメラを自動取得し、現在の斜め方向と初期距離を記憶
        if (targetCamera == null && transform.childCount > 0)
        {
            targetCamera = transform.GetChild(0);
        }
        if (targetCamera != null)
        {
            Vector3 localPos = targetCamera.localPosition;
            _currentZoomDistance = localPos.magnitude;
            if (_currentZoomDistance < 0.01f)
            {
                localPos = new Vector3(0f, 60f, -140f);
                _currentZoomDistance = localPos.magnitude;
            }
            _cameraLocalDir = localPos.normalized;
            _targetZoomDistance = Mathf.Clamp(_currentZoomDistance, minZoomDistance, maxZoomDistance);
        }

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
        HandleZoomInput();
        HandleManualInput();

        if (!_isDragging && !_isPinching && _manualOverrideTimer > 0f)
        {
            _manualOverrideTimer -= Time.deltaTime;
        }

        if (TryGetDeviceHeading(out float rawHeading))
        {
            if (!_hasFirstHeading)
            {
                _smoothedHeading = rawHeading;
                _hasFirstHeading = true;
            }
            else
            {
                _smoothedHeading = Mathf.LerpAngle(_smoothedHeading, rawHeading, sensorAveragingFactor);
            }

            if (!_isDragging && !_isPinching && _manualOverrideTimer <= 0f && useCompass)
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

        // 1. 回転（Yaw）の適用
        _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, Time.deltaTime * smoothSpeed);
        transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);

        // 2. カメラ距離（ズーム）の滑らかな適用
        if (targetCamera != null)
        {
            _currentZoomDistance = Mathf.Lerp(_currentZoomDistance, _targetZoomDistance, Time.deltaTime * zoomSmoothSpeed);
            targetCamera.localPosition = _cameraLocalDir * _currentZoomDistance;
        }
    }

    /// <summary>
    /// 2本指のピンチイン・ピンチアウト（およびPCマウスホイール）でカメラ距離を調整
    /// </summary>
    private void HandleZoomInput()
    {
        if (targetCamera == null) return;

#if ENABLE_INPUT_SYSTEM
        // 1. スマホの2本指タッチ（ピンチ操作）
        if (Touchscreen.current != null)
        {
            var touches = Touchscreen.current.touches;
            int activeCount = 0;
            Vector2 p0 = Vector2.zero;
            Vector2 p1 = Vector2.zero;

            for (int i = 0; i < touches.Count; i++)
            {
                TouchControl t = touches[i];
                if (t.press.isPressed)
                {
                    if (activeCount == 0) p0 = t.position.ReadValue();
                    else if (activeCount == 1) p1 = t.position.ReadValue();
                    activeCount++;
                    if (activeCount >= 2) break;
                }
            }

            if (activeCount >= 2)
            {
                float currentPinchDist = Vector2.Distance(p0, p1);
                if (!_isPinching)
                {
                    _isPinching = true;
                    _isDragging = false; // ピンチ中は1本指スワイプ回転を抑制
                    _prevPinchDistance = currentPinchDist;
                }
                else
                {
                    float delta = currentPinchDist - _prevPinchDistance;
                    _prevPinchDistance = currentPinchDist;

                    // 指を広げる(delta > 0)と近づき、狭める(delta < 0)と遠ざかる
                    _targetZoomDistance = Mathf.Clamp(
                        _targetZoomDistance - delta * pinchSensitivity,
                        minZoomDistance,
                        maxZoomDistance
                    );
                }
                return;
            }
            else
            {
                _isPinching = false;
            }
        }

        // 2. PCエディタ用：マウスホイールでのズーム
        if (Mouse.current != null)
        {
            float scrollY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                // Input Systemのscroll値は1ノッチあたり±120前後になるため正規化
                float normalizedScroll = Mathf.Clamp(scrollY / 120f, -2f, 2f);
                _targetZoomDistance = Mathf.Clamp(
                    _targetZoomDistance - normalizedScroll * scrollSensitivity,
                    minZoomDistance,
                    maxZoomDistance
                );
            }
        }
#endif
    }

    private bool TryGetDeviceHeading(out float headingDeg)
    {
        headingDeg = 0f;

#if ENABLE_INPUT_SYSTEM
        if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
        {
            Quaternion att = AttitudeSensor.current.attitude.ReadValue();
            if (att.x != 0f || att.y != 0f || att.z != 0f || att.w != 0f)
            {
                Quaternion unityRot = new Quaternion(att.x, att.z, att.y, -att.w);
                Vector3 deviceForward = unityRot * new Vector3(0f, 0.3f, 1f).normalized;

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
        // 2本指ピンチ中は1本指スワイプ回転を行わない
        if (_isPinching) return;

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
                        $"Yaw: {_currentYaw:F1}° / ZoomDist: {_currentZoomDistance:F1}km";
        GUI.Label(new Rect(30, 30, 900, 150), status, style);
    }
}
