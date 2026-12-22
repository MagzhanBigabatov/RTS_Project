using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Tools → RTS → Render Missing Icons.
// Для юнитов и зданий без иконки (поле icon) делает «фото» префаба и ставит его иконкой.
public static class IconRenderer
{
    private const string Folder = "Assets/Main/UI/Icons";

    [MenuItem("Tools/RTS/Render Missing Icons")]
    public static void RenderMissing()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previousScene = EditorSceneManager.GetActiveScene().path;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Directory.CreateDirectory(Folder);

        foreach (UnitData u in FindAll<UnitData>().Where(u => u.icon == null && u.memberPrefab != null))
        {
            u.icon = Render(u.name, u.memberPrefab, true);
            EditorUtility.SetDirty(u);
        }

        foreach (BuildingData b in FindAll<BuildingData>().Where(b => b.icon == null && b.prefab != null))
        {
            b.icon = Render(b.name, b.prefab, false);
            EditorUtility.SetDirty(b);
        }

        AssetDatabase.SaveAssets();
        if (!string.IsNullOrEmpty(previousScene)) EditorSceneManager.OpenScene(previousScene);
        Debug.Log("Render Missing Icons: готово.");
    }

    private static List<T> FindAll<T>() where T : Object => AssetDatabase.FindAssets("t:" + typeof(T).Name)
        .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g))).ToList();

    private static Sprite Render(string name, GameObject prefab, bool unit)
    {
        GameObject go = Object.Instantiate(prefab);
        Animator animator = go.GetComponentInChildren<Animator>();
        var controller = animator != null ? animator.runtimeAnimatorController as UnityEditor.Animations.AnimatorController : null;
        if (controller != null && controller.layers[0].stateMachine.defaultState.motion is AnimationClip idle) idle.SampleAnimation(go, 0f);

        Texture2D shot = Shoot(go, 160, unit ? 0.62f : 1f);
        Object.DestroyImmediate(go);

        string path = $"{Folder}/{name}.png";
        File.WriteAllBytes(path, shot.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // topPart < 1 — крупно верхняя часть модели (портрет юнита).
    public static Texture2D Shoot(GameObject go, int size, float topPart)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "SelectionCircle" || t.name == "Cylinder") t.gameObject.SetActive(false);
        }

        Bounds bounds = default;
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            Bounds rb = r.bounds;
            if (r is SkinnedMeshRenderer smr)
            {
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                if (baked.vertexCount == 0) continue;
                rb = GeometryUtility.CalculateBounds(baked.vertices, smr.transform.localToWorldMatrix);
                smr.updateWhenOffscreen = true;
            }
            if (any) bounds.Encapsulate(rb); else { bounds = rb; any = true; }
        }

        float height = bounds.size.y * topPart;
        Vector3 center = new Vector3(bounds.center.x, bounds.max.y - height * 0.5f, bounds.center.z);
        float radius = topPart < 1f ? height * 0.62f : bounds.extents.magnitude * 0.85f;

        var camera = new GameObject("IconCamera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = radius;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.10f, 0.12f, 0.11f, 1f);
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 500f;
        camera.transform.rotation = Quaternion.Euler(topPart < 1f ? 12f : 28f, 205f, 0f);
        camera.transform.position = center - camera.transform.forward * 200f;

        var light = new GameObject("IconLight").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 2f;
        light.transform.rotation = Quaternion.Euler(40f, 235f, 0f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);

        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        camera.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camera.gameObject);
        Object.DestroyImmediate(light.gameObject);
        return tex;
    }
}
