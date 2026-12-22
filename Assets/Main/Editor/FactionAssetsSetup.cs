using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

// Tools → RTS → Setup Faction Assets.
// Собирает из FBX всё, что нужно новым юнитам, зданиям и стратегической точке:
// настройки импорта, материалы, Animator Controller, префаб, ScriptableObject.
// Уже существующие ScriptableObject и префабы НЕ перезаписываются (ваши правки цен и статов сохраняются).
// Заменить модель: положите новый FBX на место старого и поправьте имена клипов в таблицах ниже,
// удалите старый префаб и запустите команду ещё раз.
public static class FactionAssetsSetup
{
    private const string Models = "Assets/Main/Units/Models/";
    private const string Data = "Assets/Main/Units/Scripts/ScriptableObj/";
    private const string NecronData = Data + "necrons/";
    private const string SmData = Data + "space_marines/";
    private const string NecronWarriorPrefab = Models + "Necrons/UnitModel/NW/Prefab/NW_mesh.prefab";
    private const string TemplateMaterial = Models + "Necrons/UnitModel/NW/mat/nec_warrior.mat";

    private class UnitModel
    {
        public string folder, fbx, idle, move, fire, moveFire, melee, build, capture, muzzle, flyLaunch, fly, flyLand, spawn;
        public Color shot = new Color(1f, 0.72f, 0.25f, 1f);
        public float[] meleeHits = { 0.25f, 0.5f, 0.75f };
        public string Fbx => $"{Models}{folder}/{fbx}.fbx";
        public string Prefab => $"{Models}{folder}/{Path.GetFileName(folder)}.prefab";
        public string Controller => $"{Models}{folder}/{Path.GetFileName(folder)}Animator.controller";
    }

    private class BuildingModel
    {
        public string folder, fbx, idle;
        public string Fbx => $"{Models}{folder}/{fbx}.fbx";
        public string Prefab => $"{Models}{folder}/{Path.GetFileName(folder)}.prefab";
        public string Controller => $"{Models}{folder}/{Path.GetFileName(folder)}Animator.controller";
    }

    // moveFire = клип бега: у модели нет отдельной анимации стрельбы на ходу, поэтому из бега делается копия с выстрелом.
    private static readonly UnitModel[] Units =
    {
        new() { folder = "SM/Units/Servitor", fbx = "servitor", idle = "idle_1", move = "run_1", build = "build_1" },
        new() { folder = "SM/Units/Scout", fbx = "scout", idle = "idle_1", move = "run_1", fire = "fire", moveFire = "run_1", melee = "melee_1", capture = "capture_strategic_point", muzzle = "marker_marine_bolter_barrel" },
        new() { folder = "SM/Units/SpaceMarine", fbx = "space_marine", idle = "idle_1", move = "run_1", fire = "fire", moveFire = "run_1", melee = "melee_1", capture = "capture_strategic_point", muzzle = "marker_marine_bolter_barrel" },
        new() { folder = "SM/Units/AssaultMarine", fbx = "assault_marine", idle = "idle_1", move = "run_1", fire = "fire", moveFire = "moving_fire", melee = "melee_1", muzzle = "marker_marine_boltpistol_barrel", flyLaunch = "fly_launch", fly = "fly_idle", flyLand = "fly_land" },
        new() { folder = "SM/Units/ForceCommander", fbx = "force_commander", idle = "idle_1", move = "run_1", fire = "fire", moveFire = "moving_fire", melee = "melee_1", capture = "capture_strategic_point", muzzle = "marker_marine_boltpistol_barrel" },
        new() { folder = "Necrons/UnitModel/Immortal", fbx = "immortal", idle = "idle", move = "move", fire = "idle_firing", moveFire = "move_firing", melee = "melee_attack_1", shot = new Color(0.22f, 1f, 0.45f, 1f) },
        new() { folder = "Necrons/UnitModel/FlayedOne", fbx = "flayed_one", idle = "idle_1a", move = "move_run_1", melee = "melee_attack_1", spawn = "spawn_1" },
    };

    private static readonly BuildingModel[] Buildings =
    {
        new() { folder = "SM/Buildings/CommandHQ", fbx = "command_hq", idle = "idle_1" },
        new() { folder = "SM/Buildings/Barracks", fbx = "barracks", idle = "idle_1" },
        new() { folder = "SM/Buildings/PlasmaGenerator", fbx = "sm_plasma_generator", idle = "idle" },
        new() { folder = "SM/Buildings/ListeningPost", fbx = "sm_listening_post", idle = "idle_1" },
        new() { folder = "Necrons/Buildings/ListeningPost", fbx = "necron_listening_post", idle = "vis_level_1" },
    };

    [MenuItem("Tools/RTS/Setup Faction Assets")]
    public static void Setup()
    {
        foreach (UnitModel m in Units)
        {
            ImportModel(m.Fbx, UnitClips(m));
            CreateUnitPrefab(m);
        }

        foreach (BuildingModel m in Buildings)
        {
            ImportModel(m.Fbx, DefaultClips(m.Fbx, m.idle));
            CreateBuildingPrefab(m);
        }

        GameObject point = CreateStrategicPoint();
        CreateData(point);
        AssetDatabase.SaveAssets();

        // Состояния стройки Build_* для новых зданий.
        ConstructionAnimatorSetup.Setup();
        Debug.Log("Setup Faction Assets: готово.");
    }

    // ---------- импорт FBX ----------

    private static ModelImporterClipAnimation[] DefaultClips(string fbx, params string[] loops)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        foreach (ModelImporterClipAnimation c in clips)
        {
            c.name = c.takeName.Substring(c.takeName.LastIndexOf('|') + 1);
            c.loopTime = loops.Contains(c.name);
        }
        return clips;
    }

    private static ModelImporterClipAnimation[] UnitClips(UnitModel m)
    {
        List<ModelImporterClipAnimation> clips = DefaultClips(m.Fbx, m.idle, m.move, m.fire, m.moveFire, m.melee, m.build, m.capture, m.fly).ToList();

        if (m.moveFire != null && m.moveFire == m.move)
        {
            ModelImporterClipAnimation run = clips.Find(c => c.name == m.move);
            clips.Add(new ModelImporterClipAnimation
            {
                name = MoveFireName(m), takeName = run.takeName, firstFrame = run.firstFrame, lastFrame = run.lastFrame, loopTime = true,
            });
        }

        foreach (ModelImporterClipAnimation c in clips)
        {
            if (c.name == m.fire || (m.moveFire != null && c.name == MoveFireName(m))) c.events = Events("OnShoot", 0.15f);
            else if (c.name == m.melee) c.events = Events("OnMelee", m.meleeHits);
        }
        return clips.ToArray();
    }

    private static string MoveFireName(UnitModel m) => m.moveFire == m.move ? m.move + "_fire" : m.moveFire;

    private static AnimationEvent[] Events(string function, params float[] times) =>
        times.Select(t => new AnimationEvent { functionName = function, time = t }).ToArray();

    private static void ImportModel(string fbx, ModelImporterClipAnimation[] clips)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.preserveHierarchy = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.clipAnimations = clips;

        string folder = Path.GetDirectoryName(fbx).Replace('\\', '/');
        foreach (string name in MaterialNames(fbx))
        {
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), GetMaterial(folder, name));
        }

        importer.SaveAndReimport();
    }

    private static HashSet<string> MaterialNames(string fbx)
    {
        var names = new HashSet<string>();
        foreach (Renderer r in AssetDatabase.LoadAssetAtPath<GameObject>(fbx).GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material m in r.sharedMaterials) if (m != null) names.Add(m.name);
        }
        return names;
    }

    // Материал с текстурами <имя>.dds, _emi (свечение), _spc (блеск) — настройки как у Necron Warrior.
    private static Material GetMaterial(string folder, string name)
    {
        string dir = folder + "/Materials";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(folder, "Materials");

        string path = $"{dir}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;

        mat = new Material(AssetDatabase.LoadAssetAtPath<Material>(TemplateMaterial)) { name = name };
        Texture Tex(params string[] suffixes) => suffixes
            .Select(s => AssetDatabase.LoadAssetAtPath<Texture>($"{folder}/Textures/{name}{s}.dds")).FirstOrDefault(t => t != null);

        Texture color = Tex("");
        Texture emission = Tex("_default_emi", "_emi");
        Texture specular = Tex("_default_spc", "_spc");
        if (color == null) Debug.LogWarning($"{name}: нет текстуры в {folder}/Textures.");

        mat.SetTexture("_BaseMap", color);
        mat.SetTexture("_MainTex", color);
        mat.SetTexture("_EmissionMap", emission);
        mat.SetTextureOffset("_EmissionMap", Vector2.zero);
        mat.SetColor("_EmissionColor", emission != null ? Color.white : Color.black);
        mat.SetTexture("_SpecGlossMap", specular);
        if (specular == null) mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static AnimationClip Clip(string fbx, string name)
    {
        if (name == null) return null;
        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
        if (clip == null) Debug.LogError($"{fbx}: нет клипа «{name}».");
        return clip;
    }

    // ---------- юниты ----------

    private static AnimatorController CreateUnitController(UnitModel m)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(m.Controller);
        if (existing != null)
        {
            AddFlight(existing, m);
            AddSpawn(existing, m);
            return existing;
        }

        AnimatorController ac = AnimatorController.CreateAnimatorControllerAtPath(m.Controller);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        AnimatorStateMachine sm = ac.layers[0].stateMachine;

        AnimatorState State(string name, string clip, float x, float y)
        {
            AnimatorState s = sm.AddState(name, new Vector3(x, y));
            s.motion = Clip(m.Fbx, clip);
            return s;
        }

        void Link(AnimatorState from, AnimatorState to, AnimatorConditionMode mode, string param, float value, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.AddCondition(mode, value, param);
        }

        AnimatorState idle = State("Idle", m.idle, 300, 0);
        AnimatorState move = State("Move", m.move, 300, 120);
        sm.defaultState = idle;
        Link(idle, move, AnimatorConditionMode.Greater, "Speed", 0.1f, 0.15f);
        Link(move, idle, AnimatorConditionMode.Less, "Speed", 0.1f, 0.2f);

        if (m.fire != null)
        {
            ac.AddParameter("IsFiring", AnimatorControllerParameterType.Bool);
            AnimatorState fire = State("Idle Firing", m.fire, 600, 0);
            AnimatorState moveFire = State("Move Firing", MoveFireName(m), 600, 120);
            Link(idle, fire, AnimatorConditionMode.If, "IsFiring", 0f, 0.1f);
            Link(fire, idle, AnimatorConditionMode.IfNot, "IsFiring", 0f, 0.2f);
            Link(move, moveFire, AnimatorConditionMode.If, "IsFiring", 0f, 0.1f);
            Link(moveFire, move, AnimatorConditionMode.IfNot, "IsFiring", 0f, 0.2f);
            Link(fire, moveFire, AnimatorConditionMode.Greater, "Speed", 0.1f, 0.15f);
            Link(moveFire, fire, AnimatorConditionMode.Less, "Speed", 0.1f, 0.2f);
        }

        if (m.melee != null)
        {
            ac.AddParameter("IsMelee", AnimatorControllerParameterType.Bool);
            AnimatorState melee = State("Melee", m.melee, 0, 120);
            AnimatorStateTransition t = sm.AddAnyStateTransition(melee);
            t.hasExitTime = false;
            t.duration = 0.15f;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0f, "IsMelee");
            Link(melee, idle, AnimatorConditionMode.IfNot, "IsMelee", 0f, 0.2f);
        }

        void Work(string param, string name, string clip, float y)
        {
            if (clip == null) return;
            ac.AddParameter(param, AnimatorControllerParameterType.Bool);
            AnimatorState s = State(name, clip, 0, y);
            AnimatorStateTransition t = idle.AddTransition(s);
            t.hasExitTime = false;
            t.duration = 0.2f;
            t.AddCondition(AnimatorConditionMode.If, 0f, param);
            t.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            Link(s, idle, AnimatorConditionMode.IfNot, param, 0f, 0.2f);
            Link(s, move, AnimatorConditionMode.Greater, "Speed", 0.1f, 0.15f);
            if (m.fire != null) Link(s, sm.states.First(c => c.state.name == "Idle Firing").state, AnimatorConditionMode.If, "IsFiring", 0f, 0.1f);
        }

        Work("IsBuilding", "Build", m.build, -120);
        Work("IsCapturing", "Capture", m.capture, 0);
        AddFlight(ac, m);
        AddSpawn(ac, m);
        EditorUtility.SetDirty(ac);
        return ac;
    }

    // Пробуждение после призыва. Состояние включает и проматывает код (RTSUnit.WakeUp), поэтому переходов нет.
    private static void AddSpawn(AnimatorController ac, UnitModel m)
    {
        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        if (m.spawn == null || sm.states.Any(s => s.state.name == "Spawn")) return;

        sm.AddState("Spawn", new Vector3(300, -140)).motion = Clip(m.Fbx, m.spawn);
        EditorUtility.SetDirty(ac);
    }

    // Прыжок: любое состояние → Fly Launch → Fly → Fly Land → Idle. Управляет параметр IsFlying.
    private static void AddFlight(AnimatorController ac, UnitModel m)
    {
        if (m.fly == null || ac.parameters.Any(p => p.name == "IsFlying")) return;

        ac.AddParameter("IsFlying", AnimatorControllerParameterType.Bool);
        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        AnimatorState[] ground = sm.states.Select(s => s.state).ToArray();

        AnimatorState launch = sm.AddState("Fly Launch", new Vector3(300, 260));
        AnimatorState fly = sm.AddState("Fly", new Vector3(560, 260));
        AnimatorState land = sm.AddState("Fly Land", new Vector3(820, 260));
        launch.motion = Clip(m.Fbx, m.flyLaunch);
        fly.motion = Clip(m.Fbx, m.fly);
        land.motion = Clip(m.Fbx, m.flyLand);

        void Link(AnimatorState from, AnimatorState to, float duration, float exitTime, AnimatorConditionMode? flying)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = exitTime > 0f;
            t.exitTime = exitTime;
            t.duration = duration;
            if (flying.HasValue) t.AddCondition(flying.Value, 0f, "IsFlying");
        }

        foreach (AnimatorState s in ground) Link(s, launch, 0.1f, 0f, AnimatorConditionMode.If);
        Link(launch, fly, 0.1f, 0.9f, null);
        Link(fly, land, 0.1f, 0f, AnimatorConditionMode.IfNot);
        Link(land, sm.defaultState, 0.15f, 0.85f, null);
        EditorUtility.SetDirty(ac);
    }

    private static void CreateUnitPrefab(UnitModel m)
    {
        AnimatorController controller = CreateUnitController(m);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(m.Prefab) != null) return;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(m.Fbx));
        GameObject sample = AssetDatabase.LoadAssetAtPath<GameObject>(NecronWarriorPrefab);
        go.layer = sample.layer;

        Animator animator = go.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        EditorUtility.CopySerialized(sample.GetComponent<NavMeshAgent>(), go.AddComponent<NavMeshAgent>());

        CapsuleCollider capsule = go.AddComponent<CapsuleCollider>();
        capsule.radius = 0.55f;
        capsule.height = 2.2f;
        capsule.center = Vector3.up * 1.1f;

        // Круг выделения — такой же, как у Necron Warriors.
        GameObject circle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        circle.name = "SelectionCircle";
        Object.DestroyImmediate(circle.GetComponent<Collider>());
        circle.GetComponent<Renderer>().sharedMaterial =
            sample.GetComponentsInChildren<Renderer>(true).First(r => r.name == "Cylinder").sharedMaterial;
        circle.transform.SetParent(go.transform, false);
        circle.transform.localScale = new Vector3(1.5f, 0.01f, 1.5f);

        RTSUnit unit = go.AddComponent<RTSUnit>();
        var so = new SerializedObject(unit);
        so.FindProperty("selectionIndicator").objectReferenceValue = circle;
        so.FindProperty("animator").objectReferenceValue = animator;
        so.FindProperty("muzzlePoint").objectReferenceValue =
            m.muzzle != null ? go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == m.muzzle) : null;
        so.FindProperty("shotColor").colorValue = m.shot;
        so.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(go, m.Prefab);
        Object.DestroyImmediate(go);
    }

    // ---------- здания и точка ----------

    // Включить только те части модели, которые видны в клипе покоя.
    private static void ApplyVisibility(GameObject go, string fbx, string clip)
    {
        ModelVisibilityPostprocessor.VisClip vis = ModelVisibilityPostprocessor.Find(ModelVisibilityPostprocessor.Load(fbx), clip);
        if (vis == null) return;

        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            ModelVisibilityPostprocessor.VisMesh mesh = vis.meshes.FirstOrDefault(x => x.mesh == r.name);
            if (mesh != null) r.enabled = mesh.on[mesh.on.Length - 1] == 1;
        }
    }

    private static void CreateBuildingPrefab(BuildingModel m)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(m.Controller);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(m.Controller);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idle = sm.AddState("Idle", new Vector3(300, 0));
            idle.motion = Clip(m.Fbx, m.idle);
            sm.defaultState = idle;
            EditorUtility.SetDirty(controller);
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(m.Prefab) != null) return;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(m.Fbx));
        Animator animator = go.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        ApplyVisibility(go, m.Fbx, m.idle);
        PrefabUtility.SaveAsPrefabAsset(go, m.Prefab);
        Object.DestroyImmediate(go);
    }

    // У поста Некронов в FBX нет движения при стройке — делаем клип: монумент поднимается из земли.
    private static AnimationClip RiseClip(string fbx, float height)
    {
        BuildingModel m = Buildings.First(b => b.fbx == fbx);
        string path = $"{Models}{m.folder}/{fbx}_rise.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip != null) return clip;

        clip = new AnimationClip { frameRate = 24 };
        Vector3 rest = AssetDatabase.LoadAssetAtPath<GameObject>(m.Prefab).transform.Find("Armature").localPosition;
        clip.SetCurve("Armature", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, 10f, rest.x));
        clip.SetCurve("Armature", typeof(Transform), "m_LocalPosition.y", AnimationCurve.Linear(0f, rest.y - height, 10f, rest.y));
        clip.SetCurve("Armature", typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, 10f, rest.z));
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }

    private static GameObject CreateStrategicPoint()
    {
        const string folder = Models + "StrategicPoint";
        const string fbx = folder + "/strategic_point.fbx";
        const string prefabPath = folder + "/StrategicPoint.prefab";
        const string controllerPath = folder + "/StrategicPointAnimator.controller";

        ImportModel(fbx, DefaultClips(fbx, "uncaptured_idle", "flag_idle", "captured_idle", "necron_idle"));

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            AnimatorState State(string name, string clip, float x, float y)
            {
                AnimatorState s = sm.AddState(name, new Vector3(x, y));
                s.motion = Clip(fbx, clip);
                return s;
            }

            void Raise(string name, string raise, string idleClip, float y)
            {
                AnimatorState up = State(name + "_Raise", raise, 300, y);
                AnimatorState hold = State(name + "_Idle", idleClip, 560, y);
                AnimatorStateTransition t = up.AddTransition(hold);
                t.hasExitTime = true;
                t.exitTime = 1f;
                t.duration = 0f;
            }

            sm.defaultState = State("Uncaptured", "uncaptured_idle", 300, 0);
            Raise("SM", "captured_raise", "flag_idle", 100);
            Raise("Necron", "necron_raise", "necron_idle", 200);
            EditorUtility.SetDirty(controller);
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab != null) return prefab;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
        Animator animator = go.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        ApplyVisibility(go, fbx, "uncaptured_idle");

        go.AddComponent<CommandPoint>();
        go.AddComponent<StrategicPoint>();
        go.AddComponent<NavMeshModifier>().ignoreFromBuild = true; // модель точки не должна резать NavMesh

        prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        return prefab;
    }

    // ---------- ScriptableObject ----------

    private static T Asset<T>(string path, System.Action<T> init) where T : ScriptableObject
    {
        T a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a != null) return a;

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        a = ScriptableObject.CreateInstance<T>();
        init(a);
        AssetDatabase.CreateAsset(a, path);
        return a;
    }

    private static Sprite IconSprite(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static GameObject UnitPrefab(string fbx) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(Units.First(u => u.fbx == fbx).Prefab);

    private static GameObject BuildingPrefab(string fbx) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(Buildings.First(u => u.fbx == fbx).Prefab);

    private static Weapon Gun(float damage, float range, UnitData like) => new Weapon
    {
        damage = damage, range = range, cooldown = 1.5f,
        penetration = like.weapon.penetration.Select(p => new ArmorPenetration { armor = p.armor, percent = p.percent }).ToList(),
    };

    private static Melee Blade(float damage, UnitData like) => new Melee
    {
        damage = damage, range = 2.5f, cooldown = 1.5f,
        penetration = like.melee.penetration.Select(p => new ArmorPenetration { armor = p.armor, percent = p.percent }).ToList(),
    };

    private static void CreateData(GameObject strategicPoint)
    {
        var warriors = AssetDatabase.LoadAssetAtPath<UnitData>(NecronData + "NecronWarriors.asset");

        // ---- Космодесант: здания ----
        var generator = Asset<BuildingData>(SmData + "SM_PlasmaGenerator.asset", b =>
        {
            b.buildingName = "Plasma Generator"; b.buildingType = BuildingType.EnergyCore; b.prefab = BuildingPrefab("sm_plasma_generator");
            b.description = "Даёт энергию."; b.maxHealth = 2500;
            b.cost = 0; b.requisitionCost = 75; b.requisitionIncreasePerOwned = 25; b.energyIncome = 30;
            b.buildTime = 20; b.stretchToBuildTime = true; b.constructionClipNames = new List<string> { "drop_in", "unfold" };
        });

        var post = Asset<BuildingData>(SmData + "SM_ListeningPost.asset", b =>
        {
            b.buildingName = "Listening Post"; b.buildingType = BuildingType.ObservationPost; b.prefab = BuildingPrefab("sm_listening_post");
            b.description = "Ставится на захваченную точку. Пока стоит, точку нельзя отбить."; b.maxHealth = 1500;
            b.cost = 0; b.requisitionCost = 100; b.requisitionIncome = 20;
            b.buildTime = 25; b.stretchToBuildTime = true; b.startProgress = 0.3f; b.constructionClipNames = new List<string> { "build" };
            b.footprint = new Vector2(3f, 3f);
        });

        var barracks = Asset<BuildingData>(SmData + "SM_Barracks.asset", b =>
        {
            b.buildingName = "Barracks"; b.buildingType = BuildingType.Production; b.prefab = BuildingPrefab("barracks");
            b.description = "Найм Space Marines и Assault Marines."; b.maxHealth = 4000; b.keepsPlayerAlive = true;
            b.cost = 0; b.requisitionCost = 200;
            b.buildTime = 35; b.stretchToBuildTime = true; b.constructionClipNames = new List<string> { "drop_in", "unfold" };
        });

        var hq = Asset<BuildingData>(SmData + "SM_CommandHQ.asset", b =>
        {
            b.buildingName = "Command HQ"; b.buildingType = BuildingType.Production; b.prefab = BuildingPrefab("command_hq");
            b.description = "Главное здание Космодесанта."; b.maxHealth = 10000; b.keepsPlayerAlive = true;
            b.cost = 0; b.requisitionCost = 450; b.requisitionIncome = 20; b.energyCoreCapacity = 10; b.maxQueue = 6;
            b.buildTime = 50; b.stretchToBuildTime = true;
            b.constructionClipNames = new List<string> { "build_1_plane_drop", "build_2_landed", "build_3_take_off", "build_4_unfold", "build_5_unfold_2" };
        });

        var tier2 = Asset<UpgradeData>(SmData + "SM_Tier2.asset", u =>
        {
            u.upgradeName = "Тир 2"; u.description = "Открывает Assault Marines"; u.cost = 150; u.requisitionCost = 300;
            u.researchTime = 60; u.requiredTier = 1; u.requiredBuildings = new List<BuildingData> { barracks }; u.grantsTier = 2;
        });

        // ---- Космодесант: юниты ----
        var servitor = Asset<UnitData>(SmData + "Servitor.asset", u =>
        {
            u.unitName = "Servitor"; u.unitType = UnitType.Builder; u.armorType = ArmorType.Light; u.memberPrefab = UnitPrefab("servitor");
            u.description = "Строитель. Не захватывает точки."; u.maxHealth = 250; u.moveSpeed = 4;
            u.weapon = new Weapon { damage = 0, range = 0 };
            u.requisitionCost = 50; u.buildTime = 10;
            u.buildableBuildings = new List<BuildingData> { generator, barracks, post, hq };
        });

        var scout = Asset<UnitData>(SmData + "Scout.asset", u =>
        {
            u.unitName = "Scouts"; u.unitType = UnitType.Infantry; u.armorType = ArmorType.Light; u.memberPrefab = UnitPrefab("scout");
            u.description = "Быстрая разведка, захват точек."; u.maxHealth = 220; u.moveSpeed = 4.5f;
            u.weapon = Gun(12, 16, warriors); u.melee = Blade(8, warriors); u.fireByAnimation = true;
            u.startSquadSize = 2; u.maxSquadSize = 4; u.formationSpacing = 1.8f;
            u.requisitionCost = 120; u.buildTime = 12; u.reinforceRequisition = 40; u.reinforceTime = 6; u.canCapturePoints = true;
        });

        var commander = Asset<UnitData>(SmData + "ForceCommander.asset", u =>
        {
            u.unitName = "Force Commander"; u.unitType = UnitType.HeavyInfantry; u.armorType = ArmorType.Commander; u.memberPrefab = UnitPrefab("force_commander");
            u.description = "Командир Космодесанта, силён в ближнем бою."; u.maxHealth = 1800; u.moveSpeed = 4;
            u.weapon = Gun(35, 14, warriors); u.melee = Blade(150, warriors); u.fireByAnimation = true; u.defaultCombatMode = CombatMode.Melee;
            u.requisitionCost = 260; u.cost = 50; u.buildTime = 30; u.canCapturePoints = true;
        });

        var marines = Asset<UnitData>(SmData + "SpaceMarines.asset", u =>
        {
            u.unitName = "Space Marines"; u.unitType = UnitType.Infantry; u.armorType = ArmorType.Heavy; u.memberPrefab = UnitPrefab("space_marine");
            u.description = "Основная пехота Космодесанта."; u.maxHealth = 400; u.moveSpeed = 3;
            u.weapon = Gun(28, 18, warriors); u.melee = Blade(18, warriors); u.fireByAnimation = true;
            u.startSquadSize = 4; u.maxSquadSize = 8; u.formationSpacing = 2;
            u.requiredBuildings = new List<BuildingData> { barracks };
            u.requisitionCost = 200; u.buildTime = 18; u.reinforceRequisition = 50; u.reinforceTime = 8; u.canCapturePoints = true;
        });

        var assault = Asset<UnitData>(SmData + "AssaultMarines.asset", u =>
        {
            u.unitName = "Assault Marines"; u.unitType = UnitType.HeavyInfantry; u.armorType = ArmorType.Heavy; u.memberPrefab = UnitPrefab("assault_marine");
            u.description = "Штурмовой отряд ближнего боя. Связывает врага боем: пока его бьют, он не может стрелять."; u.maxHealth = 450; u.moveSpeed = 4;
            u.weapon = new Weapon { damage = 0, range = 0 }; u.melee = Blade(60, warriors); u.tiesUpInMelee = true; u.defaultCombatMode = CombatMode.Melee;
            u.startSquadSize = 4; u.maxSquadSize = 8; u.formationSpacing = 2; u.requiredTier = 2;
            u.requisitionCost = 240; u.cost = 40; u.buildTime = 20; u.reinforceRequisition = 60; u.reinforceTime = 8; u.canCapturePoints = true;
        });

        // Скилл Assault Marines: прыжок на ранцах.
        var jump = Asset<SkillData>(SmData + "AssaultJump.asset", s =>
        {
            s.skillName = "Прыжок"; s.type = SkillType.Jump; s.hotkey = UnityEngine.InputSystem.Key.T;
            s.description = "Отряд перелетает в выбранную точку. В полёте получает на 50% меньше урона.";
            s.icon = IconSprite("Assets/Main/UI/Icons/Skill_AssaultJump.png"); s.cooldown = 30f;
        });
        if (assault.skills.Count == 0)
        {
            assault.skills.Add(jump);
            EditorUtility.SetDirty(assault);
        }

        var marineUpgrade = Asset<UpgradeData>(SmData + "SM_MarineUpgrade.asset", u =>
        {
            u.upgradeName = "Усиление Space Marines"; u.description = "Урон и ХП Space Marines +25%";
            u.icon = IconSprite("Assets/Main/UI/Icons/Upgrade_SpaceMarines.png");
            u.requisitionCost = 150; u.cost = 75; u.researchTime = 30;
            u.affectedUnits = new List<UnitData> { marines };
            u.rangedDamagePercent = 25; u.meleeDamagePercent = 25; u.healthPercent = 25;
        });
        if (barracks.researchableUpgrades.Count == 0) barracks.researchableUpgrades = new List<UpgradeData> { marineUpgrade };

        if (hq.producibleUnits.Count == 0) hq.producibleUnits = new List<UnitData> { servitor, scout, commander };
        if (hq.researchableUpgrades.Count == 0) hq.researchableUpgrades = new List<UpgradeData> { tier2 };
        if (barracks.producibleUnits.Count == 0) barracks.producibleUnits = new List<UnitData> { marines, assault };

        var spaceMarines = Asset<FactionData>(SmData + "SpaceMarines_Faction.asset", f =>
        {
            f.factionName = "Space Marines"; f.displayName = "Космодесант"; f.nameGenitive = "Космодесанта";
            f.tagline = "Реквизиция и энергия · штаб и казармы";
            f.mainBuilding = hq; f.startingUnit = servitor; f.usesRequisition = true; f.requisitionPerPoint = 10; f.pointCapturedState = "SM_Raise";
        });

        // ---- Некроны ----
        var necronPost = Asset<BuildingData>(NecronData + "NecronListeningPost.asset", b =>
        {
            b.buildingName = "Necron Listening Post"; b.buildingType = BuildingType.ObservationPost; b.prefab = BuildingPrefab("necron_listening_post");
            b.description = "Ставится на захваченную точку. Ускоряет найм, стройку и исследования."; b.maxHealth = 1500;
            b.cost = 100; b.timeReductionPercent = 15;
            b.buildTime = 25; b.stretchToBuildTime = true; b.startProgress = 0.3f; b.constructionClips = new List<AnimationClip> { RiseClip("necron_listening_post", 6f) };
            b.footprint = new Vector2(4f, 4f);
        });

        var core = AssetDatabase.LoadAssetAtPath<BuildingData>(NecronData + "SummoningCore.asset");
        var flayed = Asset<UnitData>(NecronData + "FlayedOnes.asset", u =>
        {
            u.unitName = "Flayed Ones"; u.unitType = UnitType.Infantry; u.armorType = ArmorType.Heavy; u.memberPrefab = UnitPrefab("flayed_one");
            u.icon = IconSprite("Assets/Main/UI/Icons/FlayedOnes.png");
            u.description = "Пехота ближнего боя. Призывается в любую видимую точку карты."; u.maxHealth = 450; u.moveSpeed = 1.5f;
            u.weapon = new Weapon { damage = 0, range = 0 }; u.melee = Blade(50, warriors); u.defaultCombatMode = CombatMode.Melee;
            u.deployAnywhere = true; u.wakeUpTime = 15;
            u.startSquadSize = 5; u.maxSquadSize = 8; u.formationSpacing = 2; u.requiredBuildings = new List<BuildingData> { core };
            u.cost = 50; u.buildTime = 12; u.reinforceCost = 35; u.reinforceTime = 10;
        });

        // Как Necron Warriors, но вдвое сильнее, в 1.5 раза быстрее и лучше пробивает здания и технику. Без ближнего боя.
        var immortals = Asset<UnitData>(NecronData + "Immortals.asset", u =>
        {
            u.unitName = "Immortals"; u.unitType = UnitType.HeavyInfantry; u.armorType = ArmorType.Heavy; u.memberPrefab = UnitPrefab("immortal");
            u.icon = IconSprite("Assets/Main/UI/Icons/Immortals.png");
            u.description = "Тяжёлая пехота. Сильна против зданий и техники, но беззащитна вблизи."; u.maxHealth = 860; u.moveSpeed = 2.25f;
            u.weapon = Gun(60, 18, warriors); u.melee = new Melee { damage = 0 }; u.fireByAnimation = true;
            foreach (ArmorPenetration p in u.weapon.penetration)
            {
                if (p.armor == ArmorType.Building || p.armor == ArmorType.Vehicle || p.armor == ArmorType.HeavyVehicle) p.percent *= 1.5f;
            }
            u.startSquadSize = 5; u.maxSquadSize = 8; u.formationSpacing = 2.2f; u.requiredTier = 2;
            u.cost = 200; u.buildTime = 20; u.reinforceCost = 60; u.reinforceTime = 12;
        });

        var monolith = AssetDatabase.LoadAssetAtPath<BuildingData>(NecronData + "Monolith.asset");
        foreach (UnitData u in new[] { flayed, immortals })
        {
            if (monolith.producibleUnits.Contains(u)) continue;
            monolith.producibleUnits.Add(u);
            EditorUtility.SetDirty(monolith);
        }

        var scarabs = AssetDatabase.LoadAssetAtPath<UnitData>(NecronData + "Scarabs.asset");
        scarabs.canCapturePoints = true;
        if (!scarabs.buildableBuildings.Contains(necronPost)) scarabs.buildableBuildings.Add(necronPost);
        EditorUtility.SetDirty(scarabs);

        var necrons = AssetDatabase.LoadAssetAtPath<FactionData>(NecronData + "Necrons.asset");
        if (string.IsNullOrEmpty(necrons.displayName))
        {
            necrons.displayName = "Некроны"; necrons.nameGenitive = "Некронов";
            necrons.tagline = "Только энергия · посты ускоряют найм и стройку";
            necrons.pointCapturedState = "Necron_Raise";
            EditorUtility.SetDirty(necrons);
        }

        var content = Asset<GameContent>("Assets/Resources/GameContent.asset", c =>
        {
            c.factions = new List<FactionData> { necrons, spaceMarines };
            c.strategicPointPrefab = strategicPoint;
        });

        foreach (Object o in new Object[] { hq, barracks, content }) EditorUtility.SetDirty(o);
    }
}
