using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools → RTS → Setup Construction Animators.
// Для каждого BuildingData с клипами стройки добавляет в Animator Controller его префаба цепочку состояний:
// Build_0 → Build_1 → … → (состояние по умолчанию, обычно Idle). Переходы по Exit Time, тег «Construction».
// Код здания запускает Build_0 и меняет только скорость Animator (0 — никто не строит).
// Повторный запуск пересоздаёт состояния Build_* (например, после изменения списка клипов в SO).
public static class ConstructionAnimatorSetup
{
    [MenuItem("Tools/RTS/Setup Construction Animators")]
    public static void Setup()
    {
        int done = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:BuildingData"))
        {
            BuildingData data = AssetDatabase.LoadAssetAtPath<BuildingData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null || data.prefab == null || data.constructionClipNames == null || data.constructionClipNames.Count == 0)
            {
                continue;
            }

            data.ResolveConstructionClips(true);
            EditorUtility.SetDirty(data);

            Animator animator = data.prefab.GetComponentInChildren<Animator>();
            AnimatorController controller = animator != null ? animator.runtimeAnimatorController as AnimatorController : null;
            if (controller == null)
            {
                Debug.LogWarning($"{data.name}: у префаба {data.prefab.name} нет Animator Controller — пропускаю.", data);
                continue;
            }

            if (data.constructionClips.Count == 0)
            {
                Debug.LogWarning($"{data.name}: не найдено ни одного клипа стройки ({string.Join(", ", data.constructionClipNames)}).", data);
                continue;
            }

            Build(controller, data.constructionClips);
            done++;
            Debug.Log($"{data.name}: в {controller.name} созданы состояния стройки " +
                      $"({data.constructionClips.Count} шт., {data.ConstructionDuration:0} с).", controller);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Setup Construction Animators: готово, контроллеров: {done}.");
    }

    private static void Build(AnimatorController controller, List<AnimationClip> clips)
    {
        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        // Убираем старые Build_* (вместе с переходами в них).
        foreach (ChildAnimatorState cs in sm.states)
        {
            if (cs.state.name.StartsWith(Building.BuildStatePrefix)) sm.RemoveState(cs.state);
        }

        AnimatorState idle = sm.defaultState;
        var states = new List<AnimatorState>();

        for (int i = 0; i < clips.Count; i++)
        {
            AnimatorState s = sm.AddState(Building.BuildStatePrefix + i, new Vector3(300f + i * 220f, -120f, 0f));
            s.motion = clips[i];
            s.tag = "Construction";
            s.writeDefaultValues = true;
            states.Add(s);
        }

        for (int i = 0; i < states.Count; i++)
        {
            AnimatorState next = i + 1 < states.Count ? states[i + 1] : idle;
            if (next == null) break;

            AnimatorStateTransition t = states[i].AddTransition(next);
            t.hasExitTime = true;
            t.exitTime = 1f;
            t.hasFixedDuration = true;
            t.duration = next == idle ? 0.25f : 0f;
        }

        EditorUtility.SetDirty(controller);
    }
}
