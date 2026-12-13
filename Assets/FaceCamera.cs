using UnityEngine;

public class FaceCamera : MonoBehaviour
{
    private Camera _mainCam;

    void Start()
    {
        _mainCam = Camera.main;
    }

    void LateUpdate()
    {
        if (_mainCam == null)
        {
            _mainCam = Camera.main;
            if (_mainCam == null) return;
        }

        // カメラと同じ向きに揃える（TextMeshProの正面がカメラを向く）
        transform.rotation = _mainCam.transform.rotation;
    }
}
