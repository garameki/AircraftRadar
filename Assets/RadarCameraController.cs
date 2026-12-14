using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class RadarCameraController : MonoBehaviour
{
    [Header("操作モード設定")]
    [Tooltip("オンにするとスマホのコンパス(方位センサー)に連動して自動回転する")]
    public bool useCompass = true;

    [Tooltip("手動でドラッグ/スワイプしたとき、自動でコンパス連動をオフにする")]
    public bool disableCompassOnManualDrag = true;

    [Header("回転スピード・滑らかさ設定")]
    [Tooltip("マウスドラッグ / 指スワイプの回転感度")]
    public float dragSensitivity = 0.25f;

    [Tooltip("カメラが目標角度へ追従する滑らかさ（大きいほど機敏）")]
    public float smoothSpeed = 8.0f;

    [Header("方位補正（必要に応じて調整）")]
    [Tooltip("端末の向きと方角にズレがある場合の補正角度（度）")]
    public float headingOffset = 0f;

    private float _targetYaw = 0f;
    private float _currentYaw = 0f;
    private bool _isDragging = false;
    private Vector2 _lastPointerPos;

    void Start()
    {
        _currentYaw = transform.eulerAngles.y;
        _targetYaw = _currentYaw;

        // スマホ実機でコンパスと位置情報サービスを有効化（コンパス取得に必要）
        if (useCompass)
        {
            EnableCompass();
        }
    }

    public void EnableCompass()
    {
        useCompass = true;
        if (!Input.location.isEnabledByUser)
        {
            // Androidでは位置情報サービスを開始しないとコンパス値が更新されない機種がある
            Input.location.Start(10f, 10f);
        }
        Input.compass.enabled = true;
    }

    void Update()
    {
        HandleManualInput();

        // ドラッグ中でなく、かつコンパス連動がオンの場合（スマホ実機など）
        if (!_isDragging && useCompass && Input.compass.enabled)
        {
            // trueHeading(真北基準)が0のときはmagneticHeading(磁北基準)を使用
            float heading = Input.compass.trueHeading != 0f
                ? Input.compass.trueHeading
                : Input.compass.magneticHeading;

            // 実機でコンパスが有効な値(0以外)を返している場合のみ反映
            if (heading != 0f || Input.compass.timestamp > 0)
            {
                _targetYaw = heading + headingOffset;
            }
        }

        // 角度の360度境界(359度 -> 1度など)を最短経路で滑らかに補間
        _currentYaw = Mathf.LerpAngle(_currentYaw, _targetYaw, Time.deltaTime * smoothSpeed);
        transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }

    private void HandleManualInput()
    {
#if ENABLE_INPUT_SYSTEM
        // 新 Input System (マウス & タッチ対応)
        if (Pointer.current != null)
        {
            if (Pointer.current.press.wasPressedThisFrame)
            {
                _isDragging = true;
                _lastPointerPos = Pointer.current.position.ReadValue();
            }
            else if (Pointer.current.press.isPressed && _isDragging)
            {
                Vector2 currentPos = Pointer.current.position.ReadValue();
                float deltaX = currentPos.x - _lastPointerPos.x;
                _lastPointerPos = currentPos;

                if (Mathf.Abs(deltaX) > 0.01f)
                {
                    if (disableCompassOnManualDrag) useCompass = false;
                    _targetYaw += deltaX * dragSensitivity;
                }
            }
            else if (Pointer.current.press.wasReleasedThisFrame)
            {
                _isDragging = false;
            }
        }
#else
        // 旧 Input Manager フォールバック
        if (Input.GetMouseButtonDown(0))
        {
            _isDragging = true;
            _lastPointerPos = Input.mousePosition;
        }
        else if (Input.GetMouseButton(0) && _isDragging)
        {
            Vector2 currentPos = Input.mousePosition;
            float deltaX = currentPos.x - _lastPointerPos.x;
            _lastPointerPos = currentPos;

            if (Mathf.Abs(deltaX) > 0.01f)
            {
                if (disableCompassOnManualDrag) useCompass = false;
                _targetYaw += deltaX * dragSensitivity;
            }
        }
        else if (Input.GetMouseButtonUp(0))
        {
            _isDragging = false;
        }
#endif
    }
}
