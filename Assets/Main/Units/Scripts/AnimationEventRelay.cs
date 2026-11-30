using UnityEngine;

// Animation Event вызывает методы только на объекте, где стоит Animator.
// Если Animator на дочерней модели, этот компонент передаёт OnShoot бойцу (RTSUnit).
// Добавляется автоматически из RTSUnit.
public class AnimationEventRelay : MonoBehaviour
{
    public RTSUnit Unit { get; set; }

    // Вызывается событием в клипах idle_firing / move_firing (кадр отдачи).
    public void OnShoot()
    {
        if (Unit != null)
        {
            Unit.OnShoot();
        }
    }
}
