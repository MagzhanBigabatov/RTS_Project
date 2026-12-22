using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.InputSystem;

// Tools → RTS → Setup Solar Pulse. Собирает скилл Necron Lord: материалы, префаб эффекта, состояние в Animator, SkillData.
// Существующие ассеты не перезаписывает. Чтобы собрать эффект заново, удалите SolarPulse.prefab и запустите ещё раз.
public static class SolarPulseSetup
{
    private const string Dir = "Assets/Main/VFX/SolarPulse/";
    private const string PrefabPath = Dir + "SolarPulse.prefab";
    private const string SkillPath = "Assets/Main/Units/Scripts/ScriptableObj/necrons/SolarPulse.asset";
    private const string LordPath = "Assets/Main/Units/Scripts/ScriptableObj/necrons/NecronLord.asset";
    private const string LordModel = "Assets/Main/Units/Models/Necrons/UnitModel/NecronLord/";
    private const string IconPath = "Assets/Main/UI/Icons/Skill_SolarPulse.png";

    private const float AnimationSpeed = 1.5f; // клип 5 с играем быстрее
    private const float StaffUp = 2.25f;       // секунда клипа, когда посох поднят

    private static readonly Color Green = new Color(0.2f, 1f, 0.4f, 1f);
    private static readonly Color Pale = new Color(0.75f, 1f, 0.8f, 1f);

    [MenuItem("Tools/RTS/Setup Solar Pulse")]
    public static void Setup()
    {
        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(LordModel + "Animation/NecronLord.fbx")
            .OfType<AnimationClip>().First(c => !c.name.StartsWith("__") && c.name.EndsWith("special_ability_2"));
        AddAnimatorState(clip);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) prefab = CreatePrefab();

        SkillData skill = AssetDatabase.LoadAssetAtPath<SkillData>(SkillPath);
        if (skill == null)
        {
            skill = ScriptableObject.CreateInstance<SkillData>();
            skill.skillName = "Solar Pulse";
            skill.description = "Враги в круге бросают приказы и не могут стрелять, только ближний бой.";
            skill.type = SkillType.SolarPulse;
            skill.icon = IconSprite();
            skill.hotkey = Key.T;
            skill.cooldown = 90f;
            skill.energyCost = 0;
            skill.rangeBySight = 1f;
            skill.effectDuration = 30f;
            skill.effectBone = "marker_gun_muzzle_ctr_out";
            skill.castTime = StaffUp / AnimationSpeed;
            skill.castLength = clip.length / AnimationSpeed;
            AssetDatabase.CreateAsset(skill, SkillPath);
        }
        if (skill.effectPrefab == null)
        {
            skill.effectPrefab = prefab;
            EditorUtility.SetDirty(skill);
        }

        UnitData lord = AssetDatabase.LoadAssetAtPath<UnitData>(LordPath);
        if (!lord.skills.Contains(skill))
        {
            lord.skills.Add(skill);
            EditorUtility.SetDirty(lord);
        }

        AssetDatabase.SaveAssets();
        Debug.Log("Solar Pulse готов: скилл добавлен Necron Lord.");
    }

    private static void AddAnimatorState(AnimationClip clip)
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(LordModel + "NecronLordAnimator.controller");
        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        if (sm.states.Any(s => s.state.name == "SolarPulse")) return;

        // Включает состояние код (RTSUnit.BeginCast), обратно в Idle оно уходит само.
        AnimatorState state = sm.AddState("SolarPulse", new Vector3(300, -140));
        state.motion = clip;
        state.speed = AnimationSpeed;
        AnimatorStateTransition back = state.AddTransition(sm.states.First(s => s.state.name == "Idle").state);
        back.hasExitTime = true;
        back.exitTime = 0.95f;
        back.duration = 0.05f;
        EditorUtility.SetDirty(ac);
    }

    private static Sprite IconSprite()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
    }

    // ---------- префаб ----------

    private static Material Glow(string name, string texture, float intensity)
    {
        string path = Dir + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;

        string texturePath = Dir + texture;
        var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
        importer.alphaIsTransparency = true;
        importer.wrapModeU = TextureWrapMode.Repeat;
        importer.wrapModeV = TextureWrapMode.Clamp;
        importer.SaveAndReimport();

        m = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Dir + "GlowAdditive.shader"));
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
        m.SetColor("_Color", new Color(intensity, intensity, intensity, 1f));
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static GameObject CreatePrefab()
    {
        Material waveMat = Glow("SolarPulseWave", "wave.png", 1.6f);
        Material lineMat = Glow("SolarPulseLine", "line.png", 2f);
        Material glowMat = Glow("SolarPulseGlow", "glow.png", 2f);

        var root = new GameObject("SolarPulse");
        var zone = root.AddComponent<SolarPulseZone>();

        LineRenderer wave = Ring(root, "Wave", waveMat, Green, 6f);
        LineRenderer edge = Ring(root, "WaveEdge", lineMat, Pale, 1f);
        LineRenderer border = Ring(root, "Border", lineMat, Green, 1f);
        LineRenderer ripple = Ring(root, "Ripple", waveMat, Green, 6f);

        var bolts = new List<LineRenderer>();
        for (int i = 0; i < 9; i++)
        {
            LineRenderer b = Line(root, "Bolt" + i, lineMat, Pale);
            b.positionCount = 14;
            b.widthMultiplier = 0.55f;
            bolts.Add(b);
        }

        // Вспышка у посоха: ядро, разлетающиеся искры и свет.
        var flash = new GameObject("Flash");
        flash.transform.SetParent(root.transform, false);
        ParticleSystem core = Particles(flash, "Core", glowMat, Pale, 0.7f, 5f, 0f, 4);
        Burst(core, 1);
        Shrink(core);
        ParticleSystem halo = Particles(flash, "Halo", glowMat, new Color(0.2f, 1f, 0.4f, 0.4f), 1.1f, 15f, 0f, 2);
        Burst(halo, 1);
        ParticleSystem sparks = Particles(flash, "Sparks", glowMat, Green, 1.1f, 0.55f, 14f, 80);
        Burst(sparks, 60);
        Shape(sparks, ParticleSystemShapeType.Sphere, 0.4f);
        ParticleSystem.MainModule sm = sparks.main;
        sm.startSpeed = new ParticleSystem.MinMaxCurve(5f, 16f);
        sm.gravityModifier = 0.8f;
        Shrink(sparks);

        var light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(flash.transform, false);
        light.type = LightType.Point;
        light.color = Green;
        light.range = 30f;
        light.intensity = 0f;

        // Искры, медленно поднимающиеся над землёй внутри круга.
        ParticleSystem motes = Particles(root, "Motes", glowMat, Green, 2.5f, 0.5f, 0f, 250);
        ParticleSystem.EmissionModule em = motes.emission;
        em.rateOverTime = 70f;
        Shape(motes, ParticleSystemShapeType.Circle, 32f);
        motes.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Rise(motes, 1.2f);
        Shrink(motes);

        // Искры над врагами: частицы добавляет SolarPulseZone.
        ParticleSystem enemy = Particles(root, "EnemySparks", glowMat, Green, 0.55f, 0.7f, 0f, 600);
        ParticleSystem.MainModule emain = enemy.main;
        emain.loop = true;
        emain.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        Rise(enemy, 1.5f);
        Shrink(enemy);

        var so = new SerializedObject(zone);
        so.FindProperty("wave").objectReferenceValue = wave;
        so.FindProperty("waveEdge").objectReferenceValue = edge;
        so.FindProperty("border").objectReferenceValue = border;
        so.FindProperty("ripple").objectReferenceValue = ripple;
        so.FindProperty("flashRoot").objectReferenceValue = flash.transform;
        so.FindProperty("flashLight").objectReferenceValue = light;
        so.FindProperty("motes").objectReferenceValue = motes;
        so.FindProperty("enemySparks").objectReferenceValue = enemy;
        SerializedProperty list = so.FindProperty("bolts");
        list.arraySize = bolts.Count;
        for (int i = 0; i < bolts.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = bolts[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static LineRenderer Line(GameObject parent, string name, Material material, Color color)
    {
        LineRenderer line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(parent.transform, false);
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.startColor = color;
        line.endColor = color;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    // Кольцо лежит на земле: лента повёрнута лицом вверх.
    private static LineRenderer Ring(GameObject parent, string name, Material material, Color color, float tiles)
    {
        LineRenderer line = Line(parent, name, material, color);
        line.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        line.alignment = LineAlignment.TransformZ;
        line.loop = true;
        line.textureScale = new Vector2(tiles, 1f);
        return line;
    }

    private static ParticleSystem Particles(GameObject parent, string name, Material material, Color color,
                                            float life, float size, float speed, int max)
    {
        var ps = new GameObject(name).AddComponent<ParticleSystem>();
        ps.transform.SetParent(parent.transform, false);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.startLifetime = life;
        main.startSize = size;
        main.startSpeed = speed;
        main.startColor = color;
        main.maxParticles = max;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        // Плавно проявляются и гаснут.
        ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 3f;
        return ps;
    }

    private static void Burst(ParticleSystem ps, int count)
    {
        ParticleSystem.EmissionModule e = ps.emission;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
    }

    private static void Shape(ParticleSystem ps, ParticleSystemShapeType type, float radius)
    {
        ParticleSystem.ShapeModule s = ps.shape;
        s.enabled = true;
        s.shapeType = type;
        s.radius = radius;
    }

    private static void Rise(ParticleSystem ps, float speed)
    {
        ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = 0f;
        v.y = speed;
        v.z = 0f;
    }

    private static void Shrink(ParticleSystem ps)
    {
        ParticleSystem.SizeOverLifetimeModule s = ps.sizeOverLifetime;
        s.enabled = true;
        s.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));
    }
}
