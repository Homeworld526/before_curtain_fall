using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

[Flags]
public enum ReturnHomeTriggerSource
{
    None = 0,
    WeeklySettlementClosed = 1 << 0,
    DialogEnded = 1 << 1,
    All = WeeklySettlementClosed | DialogEnded,
}

public enum ReturnHomeTriggerType
{
    Ending = 1,
    Story = 2,
    WeeklyStory = 3,
}

public enum ReturnHomeConditionType
{
    Money = 0,
    Backbone = 1,
    XiaLunAffection = 2,
    ZhangHaixinAffection = 3,
    ChenYushuAffection = 4,
    Week = 5,
}

public enum ReturnHomeConditionComparison
{
    GreaterThanOrEqual = 1,
    LessThanOrEqual = 2,
}

/// <summary>
/// 回家时检测的规则表，与打工事件一样从 Resources/SchemaTable/Configs 下的 CSV 加载。
/// 每行最多五组条件；空白组忽略，已填写的组全部满足才触发。
/// </summary>
public sealed class ReturnHomeStoryConfig
{
    public const int ColumnCount = 19;
    public const int ConditionGroupCount = 5;
    private const int FirstConditionColumn = 4;
    private const int ConditionColumnCount = 3;

    private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static readonly Encoding Gb18030 = Encoding.GetEncoding(936);

    [Serializable]
    public sealed class Condition
    {
        public ReturnHomeConditionType type;
        public long value;
        public ReturnHomeConditionComparison comparison;

        public bool IsEligible(string ruleId, int groupIndex)
        {
            long currentValue;
            switch (type)
            {
                case ReturnHomeConditionType.Week:
                    if (JobManager.Instance == null)
                    {
                        throw new InvalidOperationException(
                            $"回家自动剧情“{ruleId}”的条件{groupIndex}（周数）需要活动的 JobManager 实例。");
                    }

                    currentValue = JobManager.Instance.currentWeek;
                    break;
                default:
                    currentValue = ((GameResourceType)(int)type).GetCurrentValue();
                    break;
            }

            switch (comparison)
            {
                case ReturnHomeConditionComparison.GreaterThanOrEqual:
                    return currentValue >= value;
                case ReturnHomeConditionComparison.LessThanOrEqual:
                    return currentValue <= value;
                default:
                    throw new InvalidOperationException(
                        $"回家自动剧情“{ruleId}”的条件{groupIndex}比较类型无效：{(int)comparison}。");
            }
        }
    }

    [Serializable]
    public sealed class Entry
    {
        public string id;
        public int priority;
        public ReturnHomeTriggerType triggerType;
        public string triggerIndex;
        public List<Condition> conditions = new List<Condition>();

        public bool IsEligible()
        {
            for (int i = 0; i < conditions.Count; i++)
            {
                if (!conditions[i].IsEligible(id, i + 1))
                    return false;
            }

            return true;
        }
    }

    public List<Entry> entries = new List<Entry>();
    public string sourceName;

    public static ReturnHomeStoryConfig FromCsv(TextAsset csv)
    {
        if (csv == null)
            throw new ArgumentNullException(nameof(csv));

        return ParseCsv(DecodeCsvText(csv), csv.name);
    }

    public static ReturnHomeStoryConfig ParseCsv(string csvText, string sourceName)
    {
        var config = new ReturnHomeStoryConfig { sourceName = sourceName };
        List<string[]> rows = ParseCsvRows(csvText, sourceName);
        if (rows.Count == 0 || IsBlankCsvRow(rows[0]))
            throw new InvalidDataException($"[ReturnHomeStory] {sourceName} 缺少表头。");
        if (rows[0].Length != ColumnCount)
        {
            throw new InvalidDataException(
                $"[ReturnHomeStory] {sourceName} 表头列数错误，需要 {ColumnCount} 列，实际为 {rows[0].Length} 列。");
        }

        for (int i = 1; i < rows.Count; i++)
        {
            string[] columns = rows[i];
            if (IsBlankCsvRow(columns))
                continue;

            int rowNumber = i + 1;
            if (columns.Length != ColumnCount)
            {
                throw new InvalidDataException(
                    $"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行列数错误，需要 {ColumnCount} 列，实际为 {columns.Length} 列。");
            }

            var entry = new Entry
            {
                id = columns[0].Trim(),
                priority = ParsePriority(columns[1], sourceName, rowNumber),
                triggerType = ParseTriggerType(columns[2], sourceName, rowNumber),
                triggerIndex = columns[3].Trim(),
            };

            if (string.IsNullOrEmpty(entry.id))
                throw new InvalidDataException($"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行缺少 id。");
            if (string.IsNullOrEmpty(entry.triggerIndex))
                throw new InvalidDataException($"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行缺少触发索引。");

            for (int groupIndex = 0; groupIndex < ConditionGroupCount; groupIndex++)
            {
                int start = FirstConditionColumn + groupIndex * ConditionColumnCount;
                string typeText = columns[start].Trim();
                string valueText = columns[start + 1].Trim();
                string comparisonText = columns[start + 2].Trim();
                bool allEmpty = typeText.Length == 0 && valueText.Length == 0 && comparisonText.Length == 0;
                if (allEmpty)
                    continue;
                if (typeText.Length == 0 || valueText.Length == 0 || comparisonText.Length == 0)
                {
                    throw new InvalidDataException(
                        $"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行条件{groupIndex + 1}的类型、数值、比较类型必须同时填写。");
                }

                entry.conditions.Add(new Condition
                {
                    type = ParseConditionType(typeText, sourceName, rowNumber, groupIndex + 1),
                    value = ParseConditionValue(valueText, sourceName, rowNumber, groupIndex + 1),
                    comparison = ParseComparison(comparisonText, sourceName, rowNumber, groupIndex + 1),
                });
            }

            config.entries.Add(entry);
        }

        return config;
    }

    public void ValidateEntries()
    {
        string label = string.IsNullOrEmpty(sourceName) ? "ReturnHomeStories" : sourceName;
        if (entries == null)
            throw new InvalidOperationException($"回家自动剧情配置 {label} 的 entries 不能为空。");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (entry == null)
                throw new InvalidOperationException($"回家自动剧情配置 {label} 的第 {i + 1} 条规则为空。");
            if (string.IsNullOrWhiteSpace(entry.id))
                throw new InvalidOperationException($"回家自动剧情配置 {label} 的第 {i + 1} 条规则缺少 id。");
            if (!ids.Add(entry.id))
                throw new InvalidOperationException($"回家自动剧情配置 {label} 包含重复 id：{entry.id}。");
            if (!Enum.IsDefined(typeof(ReturnHomeTriggerType), entry.triggerType))
            {
                throw new InvalidOperationException(
                    $"回家自动剧情“{entry.id}”的触发类型无效：{(int)entry.triggerType}，可选值为 1（结局）、2（回家剧情）或 3（周结算剧情）。");
            }
            if (string.IsNullOrWhiteSpace(entry.triggerIndex))
                throw new InvalidOperationException($"回家自动剧情“{entry.id}”缺少触发索引。");
            if (entry.triggerType == ReturnHomeTriggerType.Ending && !EndingService.Contains(entry.triggerIndex))
            {
                throw new InvalidOperationException(
                    $"回家自动剧情“{entry.id}”引用了不存在的结局 ID：{entry.triggerIndex}。");
            }
            if (entry.conditions == null)
                throw new InvalidOperationException($"回家自动剧情“{entry.id}”的条件列表不能为空。");
            if (entry.conditions.Count > ConditionGroupCount)
                throw new InvalidOperationException($"回家自动剧情“{entry.id}”的条件超过 {ConditionGroupCount} 组。");

            for (int groupIndex = 0; groupIndex < entry.conditions.Count; groupIndex++)
            {
                Condition condition = entry.conditions[groupIndex];
                if (condition == null)
                    throw new InvalidOperationException($"回家自动剧情“{entry.id}”的第 {groupIndex + 1} 组条件为空。");
                if (!Enum.IsDefined(typeof(ReturnHomeConditionType), condition.type))
                {
                    throw new InvalidOperationException(
                        $"回家自动剧情“{entry.id}”的条件{groupIndex + 1}类型无效：{(int)condition.type}。");
                }
                if (!Enum.IsDefined(typeof(ReturnHomeConditionComparison), condition.comparison))
                {
                    throw new InvalidOperationException(
                        $"回家自动剧情“{entry.id}”的条件{groupIndex + 1}比较类型无效：{(int)condition.comparison}。");
                }
            }
        }
    }

    private static int ParsePriority(string text, string sourceName, int rowNumber)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int priority))
            throw new InvalidDataException($"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行优先级“{text}”不是有效整数。");
        return priority;
    }

    private static ReturnHomeTriggerType ParseTriggerType(string text, string sourceName, int rowNumber)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            || !Enum.IsDefined(typeof(ReturnHomeTriggerType), value))
        {
            throw new InvalidDataException(
                $"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行触发类型“{text}”无效，只能为 1（结局）、2（回家剧情）或 3（周结算剧情）。");
        }

        return (ReturnHomeTriggerType)value;
    }

    private static ReturnHomeConditionType ParseConditionType(string text, string sourceName, int rowNumber, int groupIndex)
    {
        string value = text.Trim();
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numeric))
        {
            var numericType = (ReturnHomeConditionType)numeric;
            if (Enum.IsDefined(typeof(ReturnHomeConditionType), numericType))
                return numericType;
        }
        else if (Enum.TryParse(value, true, out ReturnHomeConditionType namedType)
            && Enum.IsDefined(typeof(ReturnHomeConditionType), namedType))
        {
            return namedType;
        }

        throw new InvalidDataException(
            $"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行条件{groupIndex}类型“{text}”无效；可用 0-5 或 Money、Backbone、XiaLunAffection、ZhangHaixinAffection、ChenYushuAffection、Week。");
    }

    private static long ParseConditionValue(string text, string sourceName, int rowNumber, int groupIndex)
    {
        if (!long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
            throw new InvalidDataException($"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行条件{groupIndex}数值“{text}”不是有效整数。");
        return value;
    }

    private static ReturnHomeConditionComparison ParseComparison(string text, string sourceName, int rowNumber, int groupIndex)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            || (value != (int)ReturnHomeConditionComparison.GreaterThanOrEqual
                && value != (int)ReturnHomeConditionComparison.LessThanOrEqual))
        {
            throw new InvalidDataException(
                $"[ReturnHomeStory] {sourceName} 第 {rowNumber} 行条件{groupIndex}比较类型“{text}”无效，只能为 1（大于等于）或 2（小于等于）。");
        }

        return (ReturnHomeConditionComparison)value;
    }

    private static string DecodeCsvText(TextAsset text)
    {
        try
        {
            return StrictUtf8.GetString(text.bytes);
        }
        catch (DecoderFallbackException)
        {
            return Gb18030.GetString(text.bytes);
        }
    }

    private static List<string[]> ParseCsvRows(string csvText, string sourceName)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        bool quotedFieldClosed = false;

        for (int i = 0; i < csvText.Length; i++)
        {
            char current = csvText[i];
            if (inQuotes)
            {
                if (current == '"')
                {
                    if (i + 1 < csvText.Length && csvText[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                        quotedFieldClosed = true;
                    }
                }
                else if (current == '\r')
                {
                    if (i + 1 < csvText.Length && csvText[i + 1] == '\n')
                        i++;
                    field.Append('\n');
                }
                else
                {
                    field.Append(current);
                }

                continue;
            }

            if (quotedFieldClosed && current != ',' && current != '\r' && current != '\n')
            {
                throw new InvalidDataException(
                    $"[ReturnHomeStory] {sourceName} 第 {rows.Count + 1} 行的引号字段结束后包含非法字符“{current}”。");
            }

            if (current == '"')
            {
                if (field.Length > 0 || quotedFieldClosed)
                {
                    throw new InvalidDataException(
                        $"[ReturnHomeStory] {sourceName} 第 {rows.Count + 1} 行包含位置非法的双引号。");
                }

                inQuotes = true;
            }
            else if (current == ',')
            {
                row.Add(field.ToString());
                field.Clear();
                quotedFieldClosed = false;
            }
            else if (current == '\r' || current == '\n')
            {
                if (current == '\r' && i + 1 < csvText.Length && csvText[i + 1] == '\n')
                    i++;

                row.Add(field.ToString());
                rows.Add(row.ToArray());
                row.Clear();
                field.Clear();
                quotedFieldClosed = false;
            }
            else
            {
                field.Append(current);
            }
        }

        if (inQuotes)
        {
            throw new InvalidDataException(
                $"[ReturnHomeStory] {sourceName} 第 {rows.Count + 1} 行存在未闭合的双引号字段。");
        }

        if (row.Count > 0 || field.Length > 0 || quotedFieldClosed)
        {
            row.Add(field.ToString());
            rows.Add(row.ToArray());
        }

        return rows;
    }

    private static bool IsBlankCsvRow(string[] row)
    {
        return row.Length == 0 || (row.Length == 1 && string.IsNullOrWhiteSpace(row[0]));
    }
}

public static class ReturnHomeStoryService
{
    private const string ResourcePath = "SchemaTable/Configs/ReturnHomeStories";
    private const string LegacyTriggeredFlagPrefix = "ReturnHomeStory.";
    private const string LegacyTriggeredFlagSuffix = ".Triggered";
    private static ReturnHomeStoryConfig _config;
    private static readonly HashSet<string> TriggeredRuleIds = new HashSet<string>(StringComparer.Ordinal);
    private static bool _automaticStoryActive;
    private static string _activeStoryId;

    /// <summary>供存档保存的全部已触发规则 id。</summary>
    public static List<string> GetTriggeredRuleIds()
    {
        return new List<string>(TriggeredRuleIds);
    }

    /// <summary>
    /// 读档时恢复已触发规则 id。旧存档没有该记录时，兼容迁移旧的
    /// DialogStats 一次性标记。
    /// </summary>
    public static void LoadTriggeredRuleIds(List<string> savedIds, int restoredStoryIndex = -1)
    {
        ResetRuntimeState();
        TriggeredRuleIds.Clear();
        if (savedIds != null)
        {
            foreach (string id in savedIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                    TriggeredRuleIds.Add(id);
            }
        }

        DialogList dialogList = RequireDialogList();
        ReturnHomeStoryConfig config = GetConfig();
        foreach (ReturnHomeStoryConfig.Entry entry in config.entries)
        {
            if (dialogList.statData.GetInt(GetLegacyTriggeredFlag(entry.id), 0) != 0)
                TriggeredRuleIds.Add(entry.id);

            // 自动剧情中途读档时，用已触发的规则和当前对话恢复来源。
            if (restoredStoryIndex >= 0 && entry.triggerType != ReturnHomeTriggerType.Ending
                && TriggeredRuleIds.Contains(entry.id)
                && dialogList.FindDialogIndexByName(entry.triggerIndex) == restoredStoryIndex)
            {
                _automaticStoryActive = true;
                _activeStoryId = entry.id;
            }
        }
    }

    public static void ResetForNewGame(DialogStatDataSO statData)
    {
        if (statData == null)
            throw new ArgumentNullException(nameof(statData));

        ReturnHomeStoryConfig config = GetConfig();
        TriggeredRuleIds.Clear();
        foreach (ReturnHomeStoryConfig.Entry entry in config.entries)
            statData.SetInt(GetLegacyTriggeredFlag(entry.id), 0);

        EndingService.ResetForNewGame(statData);

        _automaticStoryActive = false;
        _activeStoryId = null;
    }

    public static bool CompleteAutomaticStory()
    {
        if (!_automaticStoryActive)
            return false;

        Debug.Log($"[ReturnHomeStory] 自动剧情“{_activeStoryId}”已结束，本次回家不再重复检测。");
        _automaticStoryActive = false;
        _activeStoryId = null;
        return true;
    }

    public static void ResetRuntimeState()
    {
        _automaticStoryActive = false;
        _activeStoryId = null;
    }

    public static bool TryStartForReturnHome(ReturnHomeTriggerSource source)
    {
        if (_automaticStoryActive)
            return false;

        ReturnHomeStoryConfig config = GetConfig();
        DialogList dialogList = RequireDialogList();
        ReturnHomeStoryConfig.Entry selected = SelectEntry(config, source);
        if (selected == null)
            return false;

        switch (selected.triggerType)
        {
            case ReturnHomeTriggerType.Ending:
                TriggeredRuleIds.Add(selected.id);
                _automaticStoryActive = true;
                _activeStoryId = selected.id;
                if (!EndingService.TryStart(selected.triggerIndex))
                {
                    throw new InvalidOperationException(
                        $"回家自动剧情“{selected.id}”引用了不存在的结局 ID：{selected.triggerIndex}。");
                }

                if (!EndingService.IsAwaitingStoryCompletion)
                    CompleteAutomaticStory();

                Debug.Log($"[ReturnHomeStory] {source} 触发结局“{selected.triggerIndex}”（规则 {selected.id}）。");
                return true;
            case ReturnHomeTriggerType.WeeklyStory:
            case ReturnHomeTriggerType.Story:
                int dialogIndex = dialogList.FindDialogIndexByName(selected.triggerIndex);
                if (dialogIndex < 0)
                {
                    throw new InvalidOperationException(
                        $"回家自动剧情“{selected.id}”引用的剧情表“{selected.triggerIndex}”没有注册到 DialogList.dialogs。");
                }

                GameObject dialog = RequireDialogObject();
                ShowDialog showDialog = RequireShowDialog();
                TriggeredRuleIds.Add(selected.id);
                _automaticStoryActive = true;
                _activeStoryId = selected.id;
                showDialog.HideImmediate();
                dialog.SetActive(true);
                dialogList.InvokeDialog(dialogIndex, 0);
                Debug.Log(
                    $"[ReturnHomeStory] {source} 触发剧情“{selected.triggerIndex}”（规则 {selected.id}，DialogList 索引 {dialogIndex}）。");
                return true;
            default:
                throw new InvalidOperationException(
                    $"回家自动剧情“{selected.id}”的触发类型无效：{(int)selected.triggerType}。");
        }
    }

    private static ReturnHomeStoryConfig.Entry SelectEntry(ReturnHomeStoryConfig config, ReturnHomeTriggerSource source)
    {
        ReturnHomeStoryConfig.Entry selected = null;
        foreach (ReturnHomeStoryConfig.Entry entry in config.entries)
        {
            if (entry.triggerType == ReturnHomeTriggerType.WeeklyStory
                && source != ReturnHomeTriggerSource.WeeklySettlementClosed)
                continue;
            if (TriggeredRuleIds.Contains(entry.id) || !entry.IsEligible())
                continue;

            if (selected == null || entry.priority > selected.priority)
                selected = entry;
        }

        return selected;
    }

    private static DialogList RequireDialogList()
    {
        if (DialogList.Instance == null)
            throw new InvalidOperationException("回家自动剧情需要活动的 DialogList 实例。");
        if (DialogList.Instance.statData == null)
            throw new InvalidOperationException("回家自动剧情需要 DialogList 配置 DialogStatDataSO。");
        if (DialogList.Instance.dialogs == null)
            throw new InvalidOperationException("回家自动剧情需要 DialogList.dialogs 配置。");

        return DialogList.Instance;
    }

    private static GameObject RequireDialogObject()
    {
        if (DialogLocator.Instance == null || DialogLocator.Instance.Dialog == null)
            throw new InvalidOperationException("回家自动剧情需要 DialogLocator 配置 Dialog 对象。");

        return DialogLocator.Instance.Dialog;
    }

    private static ShowDialog RequireShowDialog()
    {
        if (ShowDialog.Instance == null)
            throw new InvalidOperationException("回家自动剧情需要场景中的 ShowDialog 组件来隐藏主界面。");

        return ShowDialog.Instance;
    }

    private static string GetLegacyTriggeredFlag(string ruleId)
    {
        return LegacyTriggeredFlagPrefix + ruleId + LegacyTriggeredFlagSuffix;
    }

    private static ReturnHomeStoryConfig GetConfig()
    {
        if (_config != null)
            return _config;

        TextAsset csv = Resources.Load<TextAsset>(ResourcePath);
        if (csv == null)
        {
            throw new InvalidOperationException(
                $"缺少回家自动剧情配置表 Resources/{ResourcePath}.csv。请恢复或创建该配置表。");
        }

        _config = ReturnHomeStoryConfig.FromCsv(csv);
        _config.ValidateEntries();
        return _config;
    }
}
