using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class DateManager : MonoBehaviour
{
    public static DateManager Instance;

    private static readonly System.DateTime StartDate = new System.DateTime(2026, 10, 15);

    public int Day = 0;
    public TextMeshProUGUI DayText;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        UpdateUI();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
    public void DayChanged()
    {
        Day++;
        UpdateUI();
    }
    void UpdateUI()
    {
        // 主场景两个脚本引用同一周次栏，统一由打工时间系统刷新该栏。
        if (JobManager.Instance != null && JobManager.Instance.OwnsWeekLabel(DayText))
            return;

        System.DateTime currentDate = StartDate.AddDays(Day);
        DayText.text = $"{currentDate.Month}/{currentDate.Day}";
    }
}
