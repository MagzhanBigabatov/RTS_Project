using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Кнопка заказа отряда в выделенном здании. Перетащите UnitData в поле — и всё.
[RequireComponent(typeof(Button))]
public class ProduceUnitButton : MonoBehaviour
{
    [SerializeField] private UnitData unit;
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
        Building b = PlayerController.Instance != null ? PlayerController.Instance.SelectedBuilding : null;
        button.interactable = b != null && unit != null && b.CanOrder(unit, out _);

        if (label != null && unit != null)
        {
            label.text = $"{unit.unitName}\n{unit.cost} эн. · {unit.buildTime:0} с";
        }
    }

    private void OnClick()
    {
        Building b = PlayerController.Instance != null ? PlayerController.Instance.SelectedBuilding : null;
        if (b != null) b.Order(unit);
    }
}
