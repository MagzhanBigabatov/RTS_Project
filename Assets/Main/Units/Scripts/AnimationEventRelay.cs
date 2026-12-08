using UnityEngine;

// Animation Event вызывает методы только на объекте, где стоит Animator.
// Если Animator на дочерней модели, этот компонент передаёт события бойцу (RTSUnit).
public class AnimationEventRelay : MonoBehaviour
{
    public RTSUnit Unit { get; set; }

    // Кадр выстрела в idle_firing / move_firing.
    public void OnShoot()
    {
        if (Unit != null) Unit.OnShoot();
    }

    // Кадр удара в melee_attack.
    public void OnMelee()
    {
        if (Unit != null) Unit.OnMelee();
    }
}
