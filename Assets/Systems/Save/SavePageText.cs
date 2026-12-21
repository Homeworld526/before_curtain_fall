using TMPro;
using UnityEngine;

[RequireComponent(typeof(TextMeshProUGUI))]
public class SavePageText : MonoBehaviour
{
    [SerializeField] private string format = "{0}/{1}";
    private TextMeshProUGUI _text;
    private SaveManager _saveManager;

    private void Awake()
    {
        _text = GetComponent<TextMeshProUGUI>();
    }

    private void OnEnable()
    {
        _saveManager = SaveManager.Instance;
        _saveManager.OnPageChanged += Refresh;
        Refresh(_saveManager.CurrentPage, _saveManager.TotalPages);
    }

    private void OnDisable()
    {
        // 销毁或切换场景时 SaveManager 可能已经先销毁，Instance 已不可用；
        // 保留订阅对象引用用于正确解绑，避免 OnDisable 再访问已销毁的单例。
        if (_saveManager != null)
            _saveManager.OnPageChanged -= Refresh;
        _saveManager = null;
    }

    private void Refresh(int current, int total)
    {
        _text.text = string.Format(format, current + 1, total);
    }
}
