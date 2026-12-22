using System.Collections.Generic;
using UnityEngine;

// Общий список: какие расы доступны в меню и какой префаб у стратегической точки.
// Один ассет Assets/Resources/GameContent.asset. Новая раса = новый FactionData в списке factions.
[CreateAssetMenu(menuName = "RTS/Game Content", fileName = "GameContent")]
public class GameContent : ScriptableObject
{
    [Tooltip("Расы в меню, по порядку.")]
    public List<FactionData> factions = new();
    [Tooltip("Префаб с компонентом StrategicPoint — ставится на все стратегические точки карты.")]
    public GameObject strategicPointPrefab;

    private static GameContent instance;

    public static GameContent Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<GameContent>("GameContent");
            return instance;
        }
    }
}
