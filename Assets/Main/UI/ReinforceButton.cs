using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Кнопка пополнения выделенного отряда. Цена и время — из UnitData отряда.
[RequireComponent(typeof(Button))]
public class ReinforceButton : MonoBehaviour
{
    [Tooltip("Если пусто — берётся первый TMP_Text внутри кнопки.")]
    [SerializeField] private TMP_Text label;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (label == null) label = GetComponentInChildren<TMP_Text>();
        button.onClick.AddListener(OnClick);
    }

    private void Update()
    {
        Squad s = PlayerController.Instance != null ? PlayerController.Instance.PrimarySquad : null;
        button.interactable = s != null && s.CanReinforce(out _);

        if (label != null)
        {
            label.text = s != null && s.Data.CanReinforce
                ? $"Пополнить\n{s.Data.reinforceCost} эн. · {s.Data.reinforceTime:0} с"
                : "Пополнить";
        }
    }

    private void OnClick()
    {
        Squad s = PlayerController.Instance != null ? PlayerController.Instance.PrimarySquad : null;
        if (s != null) s.RequestReinforce();
    }
}
