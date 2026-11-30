#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Утилита редактора: позволяет в один клик создать стандартный редактируемый Unity Terrain
// из извлечённой карты высот DoW DE (Fata Morgana).
public static class FataMorganaTerrainImporter
{
    private const string RawPath = "Assets/Main/Maps/FataMorgana/FataMorgana_Heightmap_257.raw";
    private const string DataAssetPath = "Assets/Main/Maps/FataMorgana/FataMorgana_TerrainData.asset";
    private const string AlbedoPath = "Assets/Main/Maps/FataMorgana/FataMorgana_Albedo.png";
    private const string NormalPath = "Assets/Main/Maps/FataMorgana/FataMorgana_Normal.png";
    private const string LayerPath = "Assets/Main/Maps/FataMorgana/FataMorgana_Layer.terrainlayer";

    [MenuItem("Tools/RTS/Create Unity Terrain from Fata Morgana")]
    public static void CreateUnityTerrain()
    {
        if (!File.Exists(RawPath))
        {
            EditorUtility.DisplayDialog("Fata Morgana", $"Не найден файл {RawPath}", "OK");
            return;
        }

        byte[] raw = File.ReadAllBytes(RawPath);
        const int res = 257;
        float[,] heights = new float[res, res];

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                int idx = (z * res + x) * 2;
                ushort sample = (ushort)(raw[idx] | (raw[idx + 1] << 8));
                heights[z, x] = sample / 65535f;
            }
        }

        TerrainData tData = AssetDatabase.LoadAssetAtPath<TerrainData>(DataAssetPath);
        if (tData == null)
        {
            tData = new TerrainData();
            AssetDatabase.CreateAsset(tData, DataAssetPath);
        }

        tData.heightmapResolution = res;
        tData.size = new Vector3(512f, 23.69f, 512f);
        tData.SetHeights(0, 0, heights);

        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerPath);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, LayerPath);
        }

        layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoPath);
        layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
        layer.tileSize = new Vector2(512f, 512f);
        layer.smoothness = 0.1f;
        EditorUtility.SetDirty(layer);

        tData.terrainLayers = new[] { layer };
        EditorUtility.SetDirty(tData);
        AssetDatabase.SaveAssets();

        GameObject go = Terrain.CreateTerrainGameObject(tData);
        go.name = "FataMorgana_UnityTerrain";
        go.transform.position = new Vector3(-256f, 0f, -256f);
        Selection.activeGameObject = go;

        Debug.Log("Создан Unity Terrain для карты Fata Morgana (256×256 м, позиция -128..+128).");
    }
}
#endif
