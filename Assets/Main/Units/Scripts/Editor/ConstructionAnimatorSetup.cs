using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools → RTS → Setup Construction Animators.
// Для каждого BuildingData добавляет в Animator Controller его префаба:
// 1) стройку: Build_0 → Build_1 → … → состояние по умолчанию (обычно Idle), переходы по Exit Time, тег «Construction»;
// 2) исследования здания (UpgradeData.researchClipNames, например Тир 2): Res_<улучшение>_0 → _1 → …,
//    последнее состояние держит позу (здание остаётся в ней после исследования).
// Код здания запускает первое состояние и меняет только скорость Animator.
// Повторный запуск пересоздаёт состояния Build_* и Res_* (например, после изменения списков клипов в SO).
public static class ConstructionAnimatorSetup
{
    [MenuItem("Tools/RTS/Setup Construction Animators")]
    public static void Setup()
    {
        int done = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:BuildingData"))
        {
            BuildingData data = AssetDatabase.LoadAssetAtPath<BuildingData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null || data.prefab == null) continue;

            Animator animator = data.prefab.GetComponentInChildren<Animator>();
            AnimatorController controller = animator != null ? animator.runtimeAnimatorController as AnimatorController : null;
            if (controller == null)
            {
                Debug.LogWarning($"{data.name}: у префаба {data.prefab.name} нет Animator Controller — пропускаю.", data);
                continue;
            }

            List<AnimationClip> allClips = LoadModelClips(data.prefab);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            RemoveStates(sm, Building.BuildStatePrefix);
            RemoveStates(sm, Building.ResearchStatePrefix);
            bool changed = false;

            // ---- стройка ----
            // По именам из FBX, а если имён нет — клипы, перетащенные в список constructionClips вручную.
            if (data.constructionClipNames != null && data.constructionClipNames.Count > 0)
            {
                data.constructionClips = FindClips(allClips, data.constructionClipNames, data.name);
                EditorUtility.SetDirty(data);
            }

            if (data.constructionClips != null && data.constructionClips.Count > 0)
            {
                BuildChain(sm, Building.BuildStatePrefix, data.constructionClips, "Construction", sm.defaultState, -120f);
                Debug.Log($"{data.name}: стройка — {data.constructionClips.Count} клип(а), {data.ConstructionDuration:0} с.", controller);
                changed = true;
            }

            // ---- исследования ----
            float row = 0f;
            if (data.researchableUpgrades != null)
            {
                foreach (UpgradeData up in data.researchableUpgrades)
                {
                    if (up == null || up.researchClipNames == null || up.researchClipNames.Count == 0) continue;

                    up.researchClips = FindClips(allClips, up.researchClipNames, up.name);
                    EditorUtility.SetDirty(up);
                    if (up.researchClips.Count == 0) continue;

                    string prefix = $"{Building.ResearchStatePrefix}{up.name}_";
                    BuildChain(sm, prefix, up.researchClips, "Research", null, 120f + row);
                    row += 120f;
                    Debug.Log($"{data.name}: исследование «{up.upgradeName}» — {up.researchClips.Count} клип(а), {up.ResearchDuration:0} с.", controller);
                    changed = true;
                }
            }

            if (changed)
            {
                EditorUtility.SetDirty(controller);
                done++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Construction Animators: готово, контроллеров: {done}.");
    }

    // Все клипы модели (FBX), из которой сделан префаб.
    private static List<AnimationClip> LoadModelClips(GameObject prefab)
    {
        Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(prefab);
        string path = AssetDatabase.GetAssetPath(source != null ? source : prefab);
        var all = new List<AnimationClip>();
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (o is AnimationClip clip && !clip.name.StartsWith("__preview__")) all.Add(clip);
        }
        return all;
    }

    private static List<AnimationClip> FindClips(List<AnimationClip> all, List<string> names, string owner)
    {
        var found = new List<AnimationClip>();
        foreach (string n in names)
        {
            AnimationClip match = all.Find(c => c.name == n) ?? all.Find(c => c.name.EndsWith("|" + n));
            if (match != null) found.Add(match);
            else Debug.LogWarning($"{owner}: клип «{n}» не найден в модели.");
        }
        return found;
    }

    private static void RemoveStates(AnimatorStateMachine sm, string prefix)
    {
        foreach (ChildAnimatorState cs in sm.states)
        {
            if (cs.state.name.StartsWith(prefix)) sm.RemoveState(cs.state);
        }
    }

    // Цепочка состояний prefix0 → prefix1 → … по Exit Time. end != null — в конце переход в end, иначе держим позу.
    private static void BuildChain(AnimatorStateMachine sm, string prefix, List<AnimationClip> clips, string tag,
                                   AnimatorState end, float y)
    {
        var states = new List<AnimatorState>();
        for (int i = 0; i < clips.Count; i++)
        {
            AnimatorState s = sm.AddState(prefix + i, new Vector3(300f + i * 220f, y, 0f));
            s.motion = clips[i];
            s.tag = tag;
            s.writeDefaultValues = true;
            states.Add(s);
        }

        for (int i = 0; i < states.Count; i++)
        {
            AnimatorState next = i + 1 < states.Count ? states[i + 1] : end;
            if (next == null) break;

            AnimatorStateTransition t = states[i].AddTransition(next);
            t.hasExitTime = true;
            t.exitTime = 1f;
            t.hasFixedDuration = true;
            t.duration = next == end ? 0.25f : 0f;
        }
    }
}
