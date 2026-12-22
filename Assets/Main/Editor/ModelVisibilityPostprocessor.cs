using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// FBX не переносит видимость частей модели (челнок штаба, опоры казарм, флаги точки).
// Рядом с такими моделями лежит <имя>.vis.json: какие меши видны в каком клипе и с какого кадра.
// При импорте FBX этот скрипт добавляет в клипы кривые Renderer.enabled.
public class ModelVisibilityPostprocessor : AssetPostprocessor
{
    [Serializable]
    public class VisFile { public VisClip[] clips; }

    [Serializable]
    public class VisClip { public string name; public float fps; public VisMesh[] meshes; }

    [Serializable]
    public class VisMesh { public string mesh; public int[] frames; public int[] on; }

    public override uint GetVersion() => 1;

    public static VisFile Load(string modelPath)
    {
        string json = Path.ChangeExtension(modelPath, ".vis.json");
        return File.Exists(json) ? JsonUtility.FromJson<VisFile>(File.ReadAllText(json)) : null;
    }

    public static VisClip Find(VisFile file, string clipName)
    {
        string shortName = clipName.Substring(clipName.LastIndexOf('|') + 1);
        return file?.clips == null ? null : Array.Find(file.clips, c => c.name == shortName);
    }

    private void OnPostprocessAnimation(GameObject root, AnimationClip clip)
    {
        VisClip vis = Find(Load(assetPath), clip.name);
        if (vis == null) return;

        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            VisMesh m = Array.Find(vis.meshes, x => x.mesh == r.name);
            if (m == null) continue;

            var curve = new AnimationCurve();
            for (int i = 0; i < m.frames.Length; i++) curve.AddKey(new Keyframe(m.frames[i] / vis.fps, m.on[i]));
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
            }

            string path = AnimationUtility.CalculateTransformPath(r.transform, root.transform);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, r.GetType(), "m_Enabled"), curve);
        }
    }
}
