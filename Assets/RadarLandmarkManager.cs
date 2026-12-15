using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

[Serializable]
public class LandmarkPoint
{
    public string landmarkName;
    public double latitude;
    public double longitude;
    public float elevationMeters;
}

public class RadarLandmarkManager : MonoBehaviour
{
    [Header("連携コンポーネント")]
    public AircraftRadarManager radarManager;

    [Header("ランドマーク見た目設定")]
    public Material landmarkMaterial;
    public Color landmarkColor = new Color(0.2f, 0.85f, 1.0f, 0.85f); // シアン系（飛行機と区別しやすい色）
    public float baseWidthKm = 3.5f;         // 三角錐の底辺の幅 (km)
    public float minConeHeightKm = 2.0f;     // スカイツリーなど低い対象でも見える最小高さ (km)
    public float elevationMultiplier = 1.5f; // 標高の強調倍率
    public float groundYOffset = 0.05f;      // 地面との重なり防止

    [Header("ラベル設定")]
    public TMP_FontAsset japaneseFont;       // 日本語対応フォント（MPLUS1-Regular SDF など）
    public float labelFontSize = 24f;
    public Color labelColor = new Color(0.5f, 0.95f, 1.0f, 1.0f);

    [Header("登録ランドマーク一覧")]
    public List<LandmarkPoint> landmarks = new List<LandmarkPoint>
    {
        new LandmarkPoint { landmarkName = "赤城山",           latitude = 36.5608, longitude = 139.1931, elevationMeters = 1828f },
        new LandmarkPoint { landmarkName = "筑波山",           latitude = 36.2253, longitude = 140.1067, elevationMeters = 877f  },
        new LandmarkPoint { landmarkName = "スカイツリー",     latitude = 35.7101, longitude = 139.8107, elevationMeters = 634f  },
        new LandmarkPoint { landmarkName = "浅間山",           latitude = 36.4064, longitude = 138.5231, elevationMeters = 2568f },
        new LandmarkPoint { landmarkName = "富士山",           latitude = 35.3606, longitude = 138.7274, elevationMeters = 3776f }
    };

    private class SpawnedLandmark
    {
        public LandmarkPoint Data;
        public Transform Root;
    }

    private readonly List<SpawnedLandmark> _spawnedList = new List<SpawnedLandmark>();
    private static Mesh _triangularPyramidMesh;
    private double _lastCenterLat = double.NaN;
    private double _lastCenterLon = double.NaN;

    void Start()
    {
        BuildAllLandmarks();
        RefreshPositions();
    }

    void Update()
    {
        if (radarManager == null) return;

        // GPS等でレーダー中心(centerLat / centerLon)が変わったら自動で位置を再計算
        if (Math.Abs(_lastCenterLat - radarManager.centerLat) > 1e-6 ||
            Math.Abs(_lastCenterLon - radarManager.centerLon) > 1e-6)
        {
            RefreshPositions();
        }
    }

    private void BuildAllLandmarks()
    {
        if (_triangularPyramidMesh == null)
        {
            _triangularPyramidMesh = CreateTriangularPyramidMesh();
        }

        for (int i = 0; i < landmarks.Count; i++)
        {
            LandmarkPoint lp = landmarks[i];

            GameObject root = new GameObject($"Landmark_{lp.landmarkName}");
            root.transform.SetParent(transform, false);

            // 1. 三角錐メッシュの作成
            GameObject coneObj = new GameObject("PyramidMesh");
            coneObj.transform.SetParent(root.transform, false);

            MeshFilter mf = coneObj.AddComponent<MeshFilter>();
            MeshRenderer mr = coneObj.AddComponent<MeshRenderer>();
            mf.sharedMesh = _triangularPyramidMesh;

            if (landmarkMaterial != null)
            {
                mr.sharedMaterial = landmarkMaterial;
            }
            var propBlock = new MaterialPropertyBlock();
            mr.GetPropertyBlock(propBlock);
            propBlock.SetColor("_BaseColor", landmarkColor);
            mr.SetPropertyBlock(propBlock);

            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            float heightKm = Mathf.Max(minConeHeightKm, (lp.elevationMeters / 1000f) * elevationMultiplier);
            coneObj.transform.localScale = new Vector3(baseWidthKm, heightKm, baseWidthKm);

            // 2. 名称ラベル（常にカメラ正面を向くFaceCamera付き）の作成
            GameObject textObj = new GameObject("Label");
            textObj.transform.SetParent(root.transform, false);
            textObj.transform.localPosition = new Vector3(0f, heightKm + 1.5f, 0f);

            TextMeshPro tmp = textObj.AddComponent<TextMeshPro>();
            if (japaneseFont != null) tmp.font = japaneseFont;
            tmp.text = lp.landmarkName;
            tmp.fontSize = labelFontSize;
            tmp.color = labelColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;

            textObj.AddComponent<FaceCamera>();

            _spawnedList.Add(new SpawnedLandmark { Data = lp, Root = root.transform });
        }
    }

    public void RefreshPositions()
    {
        if (radarManager == null) return;

        _lastCenterLat = radarManager.centerLat;
        _lastCenterLon = radarManager.centerLon;

        for (int i = 0; i < _spawnedList.Count; i++)
        {
            SpawnedLandmark item = _spawnedList[i];
            Vector3 pos = radarManager.LatLonAltToUnityPosition(item.Data.latitude, item.Data.longitude, 0);
            item.Root.position = new Vector3(pos.x, groundYOffset, pos.z);
        }
    }

    /// <summary>
    /// 底面が正三角形、高さ1、底辺半径0.5の三角錐（四面体）メッシュを生成
    /// </summary>
    private static Mesh CreateTriangularPyramidMesh()
    {
        Mesh mesh = new Mesh { name = "TriangularPyramidMesh" };

        Vector3 top = new Vector3(0f, 1f, 0f);
        float r = 0.5f;
        Vector3 b0 = new Vector3(0f, 0f, r);
        Vector3 b1 = new Vector3(r * Mathf.Sin(120f * Mathf.Deg2Rad), 0f, r * Mathf.Cos(120f * Mathf.Deg2Rad));
        Vector3 b2 = new Vector3(r * Mathf.Sin(240f * Mathf.Deg2Rad), 0f, r * Mathf.Cos(240f * Mathf.Deg2Rad));

        // 各面がパキッと陰影が出るように頂点を分離（フラットシェーディング）
        Vector3[] vertices = new Vector3[]
        {
            // 側面1
            top, b0, b1,
            // 側面2
            top, b1, b2,
            // 側面3
            top, b2, b0,
            // 底面
            b0, b2, b1
        };

        int[] triangles = new int[]
        {
            0, 1, 2,
            3, 4, 5,
            6, 7, 8,
            9, 10, 11
        };

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        return mesh;
    }
}
