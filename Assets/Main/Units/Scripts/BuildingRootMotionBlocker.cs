using UnityEngine;

// Вешается на объект с Animator здания. Пустой OnAnimatorMove: Unity отдаёт root motion сюда,
// а мы его никуда не применяем — анимации стройки двигают части модели, но не само здание.
[RequireComponent(typeof(Animator))]
public class BuildingRootMotionBlocker : MonoBehaviour
{
    private void OnAnimatorMove()
    {
    }
}
