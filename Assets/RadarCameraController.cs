using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

public class RadarCameraController : MonoBehaviour
{
    [Header("連携コンポーネント")]
    [Tooltip("移動時のGPS進行方向(ベアリング)を取得するために割り当て")]
    public GpsLocationUpdater gpsUpdater;

    [Header("操作モード設定")]
    public bool useCompass = true;

    [Tooltip("スワイプ操作後、何秒で自動コンパス連動に戻るか（0なら戻らない）")]
    public float autoResumeCompassDelay = 3.0f;

    [Header("GPS移動方位の優先設定（カーナビ方式）")]
    [Tooltip("移動中は磁気センサーよりGPSの進行方向を優先する")]
    public bool preferGpsBearingWhenMoving = true;

    [Tooltip("GPS方位へ切り替える最低移動速度 (m/s) 例: 1.5m/s ≒ 時速5.4km")]
    public float minSpeedForGpsBearing = 1.5f;

    [Header("回転スピード・滑らかさ設定")]
    public float dragSensitivity = 0.25f;
    public float smoothSpeed = 8.0f;

    [Header("カメラ距離（ピンチズーム）設定")]
    public Transform targetCamera;
    public float minZoomDistance = 30f;
    public float maxZoomDistance = 260f;
    public float pinchSensitivity = 0.2f;
    public float scrollSensitivity = 15f;
    public float zoomSmoothSpeed = 10f;

    [Header("センサーフュージョン・ノイズ除去設定")]
    [Range(0.02f, 1.0f)]
    public float sensorAveragingFactor = 0.15f;

    [Range(0f, 5.0f)]
    public float deadbandDegrees = 1.8f;

    [Header("方位補正・デバッグ")]
    public float headingOffset = 0f;
    public bool showDebugInfo = false;

    [Tooltip("キャリブレーションが必要なときだけ画面左上に黄色い警告を出す")]
    public bool showCalibrationAlert = true;
    private float _abnormalMagTimer = 0f; // 誤検知によるチラつき防止タイマー

    private float _targetYaw = 0f;
    private float _currentYaw = 0f;
    private bool _isDragging = false;
    private bool _isPinching = false;
    private Vector2 _pressStartPos;
    private Vector2 _lastPointerPos;
    private float _prevPinchDistance = 0f;

    private Vector3 _cameraLocalDir;
    private float _targetZoomDistance;
    private float _currentZoomDistance;

    private float _manualOverrideTimer = 0f;
    private float _smoothedHeading = 0f;
    private bool _hasFirstHeading = false;
    private string _activeHeadingMode = "Init";
    private bool _needsCalibrationWarning = false;
    private float _magneticStrengthUt = 0f;

    void Start()
    {
        _currentYaw = transform.eulerAngles.y;
        _targetYaw = _currentYaw;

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

        EnableAllFusionSensors();
    }

    private void EnableAllFusionSensors()
    {
#if ENABLE_INPUT_SYSTEM
        // センサーフュージョン（回転ベクトル＋ジャイロ＋重力＋地磁気）をすべて有効化
        if (AttitudeSensor.current != null) InputSystem.EnableDevice(AttitudeSensor.current);
        if (UnityEngine.InputSystem.Gyroscope.current != null) InputSystem.EnableDevice(UnityEngine.InputSystem.Gyroscope.current);
        if (GravitySensor.current != null) InputSystem.EnableDevice(GravitySensor.current);
        if (MagneticFieldSensor.current != null) InputSystem.EnableDevice(MagneticFieldSensor.current);
#endif
        Input.compass.enabled = true;
    }

    void Update()
    {
        HandleZoomInput();
        HandleManualInput();
        CheckMagneticEnvironment();

        if (!_isDragging && !_isPinching && _manualOverrideTimer > 0f)
        {
            _manualOverrideTimer -= Time.deltaTime;
        }

        // 1. 移動中かどうかを判定し、一定速度以上ならGPSベアリングを優先
        bool usingGps = false;
        float selectedRawHeading = 0f;

        if (preferGpsBearingWhenMoving && gpsUpdater != null &&
            gpsUpdater.hasValidGpsBearing && gpsUpdater.currentSpeedMps >= minSpeedForGpsBearing)
        {
            selectedRawHeading = gpsUpdater.currentGpsBearing;
            usingGps = true;
            _activeHeadingMode = $"GPS Bearing ({gpsUpdater.currentSpeedMps * 3.6f:F1}km/h)";
        }
        else if (TryGetFusionSensorHeading(out float fusionHeading))
        {
            selectedRawHeading = fusionHeading;
            _activeHeadingMode = "Sensor Fusion (Attitude)";
        }

        if (usingGps || _activeHeadingMode.StartsWith("Sensor"))
        {
            // GPS移動時は追従性を高め、静止時のセンサーフュージョン時はアベレージングを効かせる
            float alpha = usingGps ? Mathf.Max(sensorAveragingFactor, 0.35f) : sensorAveragingFactor;

            if (!_hasFirstHeading)
            {
                _smoothedHeading = selectedRawHeading;
                _hasFirstHeading = true;
            }
            else
            {
                _smoothedHeading = Mathf.LerpAngle(_smoothedHeading, selectedRawHeading, alpha);
            }

            if (!_isDragging && !_isPinching && _manualOverrideTimer <= 0f && useCompass)
            {
                // GPS進行方向を使う場合は端末の持ち方オフセットを加えない（進行方向＝常に奥）
                float offset = usingGps ? 0f : headingOffset;
                float candidateYaw = (_smoothedHeading + offset) % 360f;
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

        if (targetCamera != null)
        {
            _currentZoomDistance = Mathf.Lerp(_currentZoomDistance, _targetZoomDistance, Time.deltaTime * zoomSmoothSpeed);
            targetCamera.localPosition = _cameraLocalDir * _currentZoomDistance;
        }
    }

    /// <summary>
    /// 磁場強度(μT)を監視し、強い磁気干渉やキャリブレーション不足を検知する
    /// 地球の自然な地磁気はおよそ 25〜65 μT
    /// </summary>
       /// <summary>
    /// 磁場強度(μT)を監視し、強い磁気干渉やキャリブレーション不足が1.5秒以上続いたら警告フラグを立てる
    /// </summary>
    private void CheckMagneticEnvironment()
    {
#if ENABLE_INPUT_SYSTEM
        if (MagneticFieldSensor.current != null && MagneticFieldSensor.current.enabled)
        {
            Vector3 mag = MagneticFieldSensor.current.magneticField.ReadValue();
            _magneticStrengthUt = mag.magnitude;
            if (_magneticStrengthUt > 1f)
            {
                bool isAbnormal = (_magneticStrengthUt < 20f || _magneticStrengthUt > 80f);
                if (isAbnormal)
                {
                    _abnormalMagTimer += Time.deltaTime;
                    if (_abnormalMagTimer >= 1.5f)
                    {
                        _needsCalibrationWarning = true;
                    }
                }
                else
                {
                    _abnormalMagTimer = 0f;
                    _needsCalibrationWarning = false;
                }
            }
        }
#endif
    }


    private bool TryGetFusionSensorHeading(out float headingDeg)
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
                return true;
            }
        }
#endif
        return false;
    }

    private void HandleZoomInput()
    {
        if (targetCamera == null) return;

#if ENABLE_INPUT_SYSTEM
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
                    _isDragging = false;
                    _prevPinchDistance = currentPinchDist;
                }
                else
                {
                    float delta = currentPinchDist - _prevPinchDistance;
                    _prevPinchDistance = currentPinchDist;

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

        if (Mouse.current != null)
        {
            float scrollY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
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

    private void HandleManualInput()
    {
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
        // 1. 通常時：キャリブレーションが必要なときだけ画面左上に黄色で要請を出す
        if (showCalibrationAlert && _needsCalibrationWarning)
        {
            GUIStyle alertStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold
            };
            alertStyle.normal.textColor = Color.yellow;

            string alertMsg = $"⚠ コンパスの精度低下 ({_magneticStrengthUt:F0}μT)\n端末を「8の字」に回して補正してください";
            GUI.Label(new Rect(30, 30, 1200, 120), alertMsg, alertStyle);
            return;
        }

        // 2. デバッグモード（Show Debug Info がオンのときだけ詳細表示）
        if (!showDebugInfo) return;

        GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = 28 };
        style.normal.textColor = Color.green;

        string status = $"Mode: {_activeHeadingMode} [磁場正常:{_magneticStrengthUt:F0}uT]\n" +
                        $"Heading: {_smoothedHeading:F1}° / Yaw: {_currentYaw:F1}°";
        GUI.Label(new Rect(30, 30, 1200, 140), status, style);
    }

}