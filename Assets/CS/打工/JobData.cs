using System;
using UnityEngine;

namespace GameSystem
{
    // 新增：一周的七天
    [Serializable]
    public enum DayOfWeek { Mon, Tue, Wed, Thu, Fri, Sat, Sun }
    [Serializable]
    public enum LuckType { Lucky, Normal, Unlucky }

    [Serializable]
    public enum BackboneRequirementType
    {
        None = 0,
        AtLeast = 1,
        AtMost = 2
    }

    // 更新：一天三个时段
    [Serializable]
    public enum TimeSlot { Morning, Afternoon, Night }

    // 更新：工作可用的时间段类型
    [Serializable]
    public enum TimeType
    {
        AllDay,         // 全天可用
        DayOnly,        // 上午、下午可用
        NightOnly,      // 仅晚上可用
        SundayOnly,     // 仅周日全天
        CharOnly,       // 角色线特殊逻辑
        MorningOnly,    // (可选扩展) 仅上午
        AfternoonOnly,
        SundayMorning,
        OddWeekMorning,
        EvenWeekMorning,
        MusicBarNight
    }

    [Serializable]
    public class WorkEventOption
    {
        public string text;
        public int cashPercentage;
        public int backboneDelta;
        public int affectionDelta;
        public string resultDescription;
    }

    [Serializable]
    public class WorkEventData
    {
        public string id;
        public string title;
        public string description;
        public int thirdOptionRequiredLevel;
        public int requiredAffectionLevel;
        public int thirdOptionRequiredAffectionLevel;
        public BackboneRequirementType thirdOptionBackboneRequirementType;
        public int thirdOptionBackboneRequirementValue;
        public WorkEventOption option1;
        public WorkEventOption option2;
        public WorkEventOption option3;
    }

    [Serializable]
    public class JobData
    {
        public bool ischar = false;
        public string id;
        public string name;
        public int apCost;
        public TimeType timeType;
        public int cdVal;
        public int curcd = 0;
        public int[] rewards;         // 普通工作三档，角色工作四档
        [NonSerialized] public int upgradeThreshold; // 普通工作每次升级所需的完成次数
        public string[] Refs;
        public int unlockWeek;
        public int lockChapter;
        public string unlockDialogKeyword;  // 解锁需要的剧情关键词
        public string unlockCharacterName;  // 关联角色名称
        public int favorIncrement;
        public int Backbone;
        public string[] workEventIds;
        public string imageName;
        public bool isEmpty = false;
        public bool cannotBeRemoved = false; // 是否不能被删除
        public string head;
        public string BG;
        public string BG_1;
        public string BG_2;
        public string npcName;
        public string Description;


        // --- 运行时数据 (非序列化) ---
        [NonSerialized] public int instanceId;
        [NonSerialized] public int currentCd;

        // 普通打工熟练度 0~2，角色打工结算时记录进展 0~3。
        [NonSerialized] public int currentLevel = 0;

        [NonSerialized] public int exp = 0;

        [NonSerialized] public int performedCountThisWeek;

        [NonSerialized] public bool hasClickedCue = false;

        [NonSerialized] public int plannedAffectionLevel = -1;

        [NonSerialized] public int plannedAffection = -1;

        public bool CanPerformAt(DayOfWeek day, TimeSlot slot, int week)
        {
            if (ischar) return slot == TimeSlot.Morning;
            return timeType switch
            {
                TimeType.AllDay => true,
                TimeType.DayOnly => slot == TimeSlot.Morning || slot == TimeSlot.Afternoon,
                TimeType.NightOnly => slot == TimeSlot.Night,
                TimeType.SundayOnly => day == DayOfWeek.Sun,
                TimeType.CharOnly => slot == TimeSlot.Morning,
                TimeType.MorningOnly => slot == TimeSlot.Morning,
                TimeType.AfternoonOnly => slot == TimeSlot.Afternoon,
                TimeType.SundayMorning => day == DayOfWeek.Sun && slot == TimeSlot.Morning,
                TimeType.OddWeekMorning => week % 2 == 1 && slot == TimeSlot.Morning,
                TimeType.EvenWeekMorning => week % 2 == 0 && slot == TimeSlot.Morning,
                TimeType.MusicBarNight => day >= DayOfWeek.Thu && slot == TimeSlot.Night,
                _ => throw new InvalidOperationException($"工作“{name}”时间限制无效：{timeType}")
            };
        }
    }
}
