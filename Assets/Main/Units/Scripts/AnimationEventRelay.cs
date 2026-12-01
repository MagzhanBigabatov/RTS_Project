using UnityEngine;

public class AnimationEventRelay : MonoBehaviour
{
    public RTSUnit Unit { get; set; }

    public void OnShoot()
    {
        if (Unit != null)
        {
            Unit.OnShoot();
        }
    }
}
