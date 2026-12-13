using UnityEngine;

public class AircraftData : MonoBehaviour
{
    [Header("dump1090 受信データ")]
    public string hex;          // 機体固有のICAOアドレス (例: "84c123")
    public string flight;       // 便名・コールサイン (例: "JAL123")
    public float lat;           // 緯度
    public float lon;           // 経度
    public int altitude;        // 高度 (ft)
    public float speed;         // 速度 (kt)
    public float track;         // 進行方向 (0〜360度)

    [Header("レーダー表示用")]
    public bool isActiveData;   // 現在受信中の機体かどうか
    public float targetAngle;   // 中心から見た機体の方位角（スウィープ連動用）

    // APIデータを受け取ってプロパティと座標を更新するメソッド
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
