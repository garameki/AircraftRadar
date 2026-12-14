using UnityEngine;
using UnityEngine.EventSystems;

public class BottomSheetController : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [Header("ボトムシート本体（このスクリプトを付けるパネル）")]
    public RectTransform sheetRect;

    [Header("開閉高さ設定（ピクセル）")]
    [Tooltip("閉じたときに画面下端から見せておく高さ（ハンドル部分の高さ）")]
    public float collapsedVisibleHeight = 72f;

    [Tooltip("開いたときのシート全体の高さ")]
    public float expandedHeight = 520f;

    [Header("アニメーション・操作感度")]
    public float snapSmoothSpeed = 14f;
    [Tooltip("この速度(px/秒)以上で上下にフリックしたら即座に開閉する")]
    public float flickVelocityThreshold = 600f;

    public bool IsExpanded { get; private set; } = false;

    private float _targetAnchoredY;
    private float _closedAnchoredY;
    private float _openAnchoredY;
    private bool _isDragging = false;
    private float _lastDragDeltaY = 0f;

    void Awake()
    {
        if (sheetRect == null) sheetRect = GetComponent<RectTransform>();

        // アンカーが画面下端(MinY=0, MaxY=0, PivotY=0)である前提の高さ計算
        sheetRect.sizeDelta = new Vector2(sheetRect.sizeDelta.x, expandedHeight);
        _closedAnchoredY = -(expandedHeight - collapsedVisibleHeight);
        _openAnchoredY = 0f;

        // 初期状態は閉じた位置
        _targetAnchoredY = _closedAnchoredY;
        sheetRect.anchoredPosition = new Vector2(sheetRect.anchoredPosition.x, _targetAnchoredY);
    }

    void Update()
    {
        if (!_isDragging && sheetRect != null)
        {
            float currentY = sheetRect.anchoredPosition.y;
            float nextY = Mathf.Lerp(currentY, _targetAnchoredY, Time.deltaTime * snapSmoothSpeed);
            sheetRect.anchoredPosition = new Vector2(sheetRect.anchoredPosition.x, nextY);
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _isDragging = true;
        _lastDragDeltaY = 0f;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (sheetRect == null) return;

        // Canvasのスケールを考慮して指の移動量を反映
        Canvas canvas = GetComponentInParent<Canvas>();
        float scaleFactor = (canvas != null && canvas.scaleFactor > 0f) ? canvas.scaleFactor : 1f;
        float deltaY = eventData.delta.y / scaleFactor;
        _lastDragDeltaY = deltaY / Mathf.Max(Time.unscaledDeltaTime, 0.001f);

        float newY = Mathf.Clamp(sheetRect.anchoredPosition.y + deltaY, _closedAnchoredY, _openAnchoredY);
        sheetRect.anchoredPosition = new Vector2(sheetRect.anchoredPosition.x, newY);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        _isDragging = false;
        float currentY = sheetRect.anchoredPosition.y;

        // 素早いフリック操作の判定
        if (_lastDragDeltaY > flickVelocityThreshold)
        {
            SetExpanded(true);
            return;
        }
        if (_lastDragDeltaY < -flickVelocityThreshold)
        {
            SetExpanded(false);
            return;
        }

        // 中間地点より上なら開く、下なら閉じる
        float midY = (_closedAnchoredY + _openAnchoredY) * 0.5f;
        SetExpanded(currentY >= midY);
    }

    public void SetExpanded(bool expand)
    {
        IsExpanded = expand;
        _targetAnchoredY = expand ? _openAnchoredY : _closedAnchoredY;
    }

    public void Toggle()
    {
        SetExpanded(!IsExpanded);
    }
}
