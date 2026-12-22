using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using GameSystem;

public class ConfigManager : MonoBehaviour
{
    private const string NormalJobsResourcePath = "SchemaTable/Configs/NormalJobs";
    private const string CharacterJobsResourcePath = "SchemaTable/Configs/CharacterJobs";
    private const string WorkEventsResourcePath = "SchemaTable/Configs/WorkEvents";
    private const string CharacterWorkEventsResourcePath = "SchemaTable/Configs/CharacterWorkEvents";
    private const int WorkEventColumnCount = 15;
    private const int CharacterWorkEventColumnCount = 16;
    private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static readonly Encoding Gb18030 = Encoding.GetEncoding(936);

    public static ConfigManager Instance { get; private set; }

    public List<JobData> normalJobs = new List<JobData>();
    public List<JobData> characterJobs = new List<JobData>();
    public Dictionary<string, WorkEventData> workEvents = new Dictionary<string, WorkEventData>();
    public Dictionary<string, WorkEventData> characterWorkEvents = new Dictionary<string, WorkEventData>();

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        LoadAllConfigs();
    }

    private void OnDestroy()
    {
        // 清空静态变量，避免指向已销毁的对象
        if (Instance == this)
        {
            Instance = null;
        }
    }

    void LoadAllConfigs()
    {
        // 清空现有列表，避免重复加载
        normalJobs.Clear();
        characterJobs.Clear();
        workEvents.Clear();
        characterWorkEvents.Clear();

        LoadWorkEvents();
        Debug.Log($"打工事件加载完成: {workEvents.Count}个");

        LoadCharacterWorkEvents();
        Debug.Log($"角色打工事件加载完成: {characterWorkEvents.Count}个");
        
        LoadCsv(NormalJobsResourcePath, normalJobs, false);
        Debug.Log($"普通工作加载完成: {normalJobs.Count}个");
        
        LoadCsv(CharacterJobsResourcePath, characterJobs, true);
        Debug.Log($"角色工作加载完成: {characterJobs.Count}个");
        
        Debug.Log($"配置加载完成: 普通工作{normalJobs.Count}个, 角色工作{characterJobs.Count}个");
    }

    void LoadCsv(string resourceName, List<JobData> list, bool isCharacter)
    {
        TextAsset text = Resources.Load<TextAsset>(resourceName);
        if (text == null)
        {
            Debug.LogError($"未找到文件: {resourceName}");
            return;
        }

        List<string[]> rows = ParseCsvRows(DecodeCsvText(text), resourceName);
        Debug.Log($"[LoadCsv] {resourceName} 共有 {rows.Count} 行");
        
        if (rows.Count < 2)
        {
            Debug.LogWarning($"[LoadCsv] {resourceName} 行数不足，只有 {rows.Count} 行");
            return;
        }

        // 跳过表头 (i=1)
        for (int i = 1; i < rows.Count; i++)
        {
            string[] cols = rows[i];
            if (IsBlankCsvRow(cols)) continue;
            
            string rowPreview = string.Join(",", cols);
            Debug.Log($"[LoadCsv] {resourceName} 第 {i} 行: {cols.Length} 列, 内容: {rowPreview.Substring(0, Mathf.Min(50, rowPreview.Length))}...");
            
            // 角色打工第20列为可选的角色打工事件 ID 组，以兼容已有配置。
            int requiredCols = isCharacter ? 19 : 16;
            if (cols.Length < requiredCols)
            {
                Debug.LogWarning($"[LoadCsv] {resourceName} 第 {i} 行列数不足，需要 {requiredCols} 列，实际 {cols.Length} 列");
                continue;
            }
            
            JobData job = new JobData();
            int colIndex = 0;

            job.id = $"{(isCharacter ? "CHAR_" : "NORM_")}{i}";
            job.name = cols[colIndex++];
            job.apCost = int.Parse(cols[colIndex++]);

            string timeStr = cols[colIndex++];
            job.timeType = ParseTimeType(timeStr, isCharacter);

            if (!isCharacter)
            {
                job.cdVal = int.Parse(cols[colIndex++]);
                job.rewards = new int[3];
                for (int k = 0; k < 3; k++) job.rewards[k] = int.Parse(cols[colIndex++]);
                job.Backbone = int.Parse(cols[colIndex++]);
                job.upgradeThreshold = int.Parse(cols[colIndex++]);
                if (job.upgradeThreshold <= 0)
                    throw new InvalidDataException($"[LoadCsv] {resourceName} 第 {i} 行每级升级次数必须大于 0。");
                job.imageName = cols[colIndex++];
                job.unlockWeek = 1;
                job.favorIncrement = 0;
                job.Refs = new string[3];
                for (int k = 0; k < 3; k++) job.Refs[k] = cols[colIndex++];
                job.Description = colIndex < cols.Length ? cols[colIndex++] : "";
                colIndex++; // 跳过备注列
                
                // 加载剧情解锁关键词 (第16列，索引15)
                if (cols.Length > colIndex && !string.IsNullOrEmpty(cols[colIndex]))
                {
                    job.unlockDialogKeyword = cols[colIndex].Trim();
                }
                colIndex++;

                job.workEventIds = cols.Length > colIndex
                    ? ParseWorkEventIds(cols[colIndex], resourceName, i)
                    : new string[0];
            }
            else
            {
                colIndex++;
                job.ischar = true;
                job.rewards = new int[4];
                for (int k = 0; k < 4 && colIndex < cols.Length; k++) 
                {
                    job.rewards[k] = int.Parse(cols[colIndex++]);
                }
                job.cdVal = 0;
                job.unlockWeek = colIndex < cols.Length ? int.Parse(cols[colIndex++]) : 1;
                job.lockChapter = colIndex < cols.Length ? int.Parse(cols[colIndex++]) : 1;
                job.imageName = colIndex < cols.Length ? cols[colIndex++] : "";
                job.favorIncrement = colIndex < cols.Length ? int.Parse(cols[colIndex++]) : 0;
                job.head = colIndex < cols.Length ? cols[colIndex++] : "";
                job.BG = colIndex < cols.Length ? cols[colIndex++] : "";
                job.BG_1 = colIndex < cols.Length ? cols[colIndex++] : "";
                job.BG_2 = colIndex < cols.Length ? cols[colIndex++] : "";
                job.npcName = colIndex < cols.Length ? cols[colIndex++] : "";
                job.Refs = new string[2];
                job.Refs[0] = colIndex < cols.Length ? cols[colIndex++] : "";
                job.Refs[1] = colIndex < cols.Length ? cols[colIndex++] : "";
                colIndex++; // 跳过备注列
                
                // 加载剧情解锁关键词 (第19列，索引18)
                if (cols.Length > 18 && !string.IsNullOrEmpty(cols[18]))
                {
                    job.unlockDialogKeyword = cols[18].Trim();
                }

                job.workEventIds = cols.Length > 19
                    ? ParseWorkEventIds(cols[19], characterWorkEvents, resourceName, i)
                    : new string[0];
            }

            // 初始化运行时数据
            job.currentCd = 0;
            job.currentLevel = 0;
            job.performedCountThisWeek = 0;
            list.Add(job);
            
            Debug.Log($"[LoadCsv] 加载打工: {job.name}, 解锁关键词: {job.unlockDialogKeyword}");
        }
    }

    private void LoadWorkEvents()
    {
        TextAsset text = Resources.Load<TextAsset>(WorkEventsResourcePath);
        if (text == null)
            throw new FileNotFoundException($"未找到打工事件配置: {WorkEventsResourcePath}");

        List<string[]> rows = ParseCsvRows(DecodeCsvText(text), WorkEventsResourcePath);
        if (rows.Count < 2)
        {
            throw new InvalidDataException($"[LoadWorkEvents] {WorkEventsResourcePath} 至少需要表头和一条事件配置。");
        }

        for (int i = 1; i < rows.Count; i++)
        {
            string[] cols = rows[i];
            if (IsBlankCsvRow(cols))
                continue;

            if (cols.Length != WorkEventColumnCount)
            {
                throw new InvalidDataException(
                    $"[LoadWorkEvents] {WorkEventsResourcePath} 第 {i} 行列数错误，需要 {WorkEventColumnCount} 列，实际 {cols.Length} 列。");
            }

            WorkEventData workEvent = new WorkEventData
            {
                id = cols[0].Trim(),
                title = cols[1].Trim(),
                description = cols[2].Trim(),
                option1 = CreateWorkEventOption(cols, 6, WorkEventsResourcePath, i, 1),
                option2 = CreateWorkEventOption(cols, 9, WorkEventsResourcePath, i, 2)
            };
            if (HasThirdOption(cols, 12, WorkEventsResourcePath, i))
            {
                workEvent.thirdOptionRequiredLevel = ParseThirdChoiceRequiredLevel(cols[3], WorkEventsResourcePath, i);
                ParseThirdOptionBackboneRequirement(cols[4], cols[5], WorkEventsResourcePath, i, workEvent);
                workEvent.option3 = CreateWorkEventOption(cols, 12, WorkEventsResourcePath, i, 3);
            }

            if (string.IsNullOrWhiteSpace(workEvent.id)
                || string.IsNullOrWhiteSpace(workEvent.title)
                || string.IsNullOrWhiteSpace(workEvent.description))
            {
                throw new InvalidDataException(
                    $"[LoadWorkEvents] {WorkEventsResourcePath} 第 {i} 行缺少事件 ID、标题或描述。");
            }

            if (workEvents.ContainsKey(workEvent.id))
            {
                throw new InvalidDataException(
                    $"[LoadWorkEvents] {WorkEventsResourcePath} 第 {i} 行的事件 ID “{workEvent.id}”重复。");
            }

            workEvents.Add(workEvent.id, workEvent);
        }
    }

    private void LoadCharacterWorkEvents()
    {
        TextAsset text = Resources.Load<TextAsset>(CharacterWorkEventsResourcePath);
        if (text == null)
            throw new FileNotFoundException($"未找到角色打工事件配置: {CharacterWorkEventsResourcePath}");

        List<string[]> rows = ParseCsvRows(DecodeCsvText(text), CharacterWorkEventsResourcePath);
        if (rows.Count == 0 || IsBlankCsvRow(rows[0]))
        {
            throw new InvalidDataException(
                $"[LoadCharacterWorkEvents] {CharacterWorkEventsResourcePath} 缺少表头。");
        }

        for (int i = 1; i < rows.Count; i++)
        {
            string[] cols = rows[i];
            if (IsBlankCsvRow(cols))
                continue;

            if (cols.Length != CharacterWorkEventColumnCount)
            {
                throw new InvalidDataException(
                    $"[LoadCharacterWorkEvents] {CharacterWorkEventsResourcePath} 第 {i} 行列数错误，需要 {CharacterWorkEventColumnCount} 列，实际 {cols.Length} 列。");
            }

            WorkEventData workEvent = new WorkEventData
            {
                id = cols[0].Trim(),
                title = cols[1].Trim(),
                description = cols[2].Trim(),
                requiredAffectionLevel = ParseNonNegativeInt(
                    cols[3], CharacterWorkEventsResourcePath, i, "事件解锁好感度要求"),
                option1 = CreateCharacterWorkEventOption(cols, 7, CharacterWorkEventsResourcePath, i, 1),
                option2 = CreateCharacterWorkEventOption(cols, 10, CharacterWorkEventsResourcePath, i, 2)
            };
            if (HasThirdOption(cols, 13, CharacterWorkEventsResourcePath, i))
            {
                workEvent.thirdOptionRequiredAffectionLevel = ParseNonNegativeInt(
                    cols[4], CharacterWorkEventsResourcePath, i, "第三选项解锁好感度要求");
                ParseThirdOptionBackboneRequirement(cols[5], cols[6], CharacterWorkEventsResourcePath, i, workEvent);
                workEvent.option3 = CreateCharacterWorkEventOption(cols, 13, CharacterWorkEventsResourcePath, i, 3);
            }

            if (string.IsNullOrWhiteSpace(workEvent.id)
                || string.IsNullOrWhiteSpace(workEvent.title)
                || string.IsNullOrWhiteSpace(workEvent.description))
            {
                throw new InvalidDataException(
                    $"[LoadCharacterWorkEvents] {CharacterWorkEventsResourcePath} 第 {i} 行缺少事件 ID、标题或描述。");
            }

            if (characterWorkEvents.ContainsKey(workEvent.id))
            {
                throw new InvalidDataException(
                    $"[LoadCharacterWorkEvents] {CharacterWorkEventsResourcePath} 第 {i} 行的事件 ID “{workEvent.id}”重复。");
            }

            characterWorkEvents.Add(workEvent.id, workEvent);
        }
    }

    // 只有选项三的三项内容全空时才省略它，同时忽略其专属门槛。
    private static bool HasThirdOption(string[] cols, int startIndex, string resourceName, int rowIndex)
    {
        bool hasText = !string.IsNullOrWhiteSpace(cols[startIndex]);
        bool hasDeltas = !string.IsNullOrWhiteSpace(cols[startIndex + 1]);
        bool hasResult = !string.IsNullOrWhiteSpace(cols[startIndex + 2]);
        if (!hasText && !hasDeltas && !hasResult)
            return false;

        if (!hasText || !hasDeltas || !hasResult)
        {
            throw new InvalidDataException(
                $"[LoadCsv] {resourceName} 第 {rowIndex} 行的选项三文本、影响数值和结果文本必须全部填写或全部留空。");
        }

        return true;
    }

    private static WorkEventOption CreateWorkEventOption(
        string[] cols,
        int startIndex,
        string resourceName,
        int rowIndex,
        int optionIndex)
    {
        WorkEventOption option = new WorkEventOption
        {
            text = cols[startIndex].Trim(),
            resultDescription = cols[startIndex + 2].Trim()
        };
        int[] deltas = ParseOptionDeltas(
            cols[startIndex + 1], 2, resourceName, rowIndex, optionIndex, "报酬百分比|骨气");
        option.cashPercentage = deltas[0];
        option.backboneDelta = deltas[1];

        if (string.IsNullOrWhiteSpace(option.text) || string.IsNullOrWhiteSpace(option.resultDescription))
        {
            throw new InvalidDataException(
                $"[LoadWorkEvents] {resourceName} 第 {rowIndex} 行的选项 {optionIndex} 缺少文本或结果说明。");
        }

        return option;
    }

    private static WorkEventOption CreateCharacterWorkEventOption(
        string[] cols,
        int startIndex,
        string resourceName,
        int rowIndex,
        int optionIndex)
    {
        WorkEventOption option = new WorkEventOption
        {
            text = cols[startIndex].Trim(),
            resultDescription = cols[startIndex + 2].Trim()
        };
        int[] deltas = ParseOptionDeltas(
            cols[startIndex + 1], 3, resourceName, rowIndex, optionIndex, "报酬百分比|骨气|好感度");
        option.cashPercentage = deltas[0];
        option.backboneDelta = deltas[1];
        option.affectionDelta = deltas[2];

        if (string.IsNullOrWhiteSpace(option.text) || string.IsNullOrWhiteSpace(option.resultDescription))
        {
            throw new InvalidDataException(
                $"[LoadCharacterWorkEvents] {resourceName} 第 {rowIndex} 行的选项 {optionIndex} 缺少文本或结果说明。");
        }

        return option;
    }

    private static int[] ParseOptionDeltas(
        string value,
        int expectedCount,
        string resourceName,
        int rowIndex,
        int optionIndex,
        string valueFormat)
    {
        string[] values = value.Split('|');
        if (values.Length != expectedCount)
        {
            throw new InvalidDataException(
                $"[LoadCsv] {resourceName} 第 {rowIndex} 行选项 {optionIndex} 的影响数值必须为“{valueFormat}”格式，实际为“{value}”。");
        }

        int[] deltas = new int[expectedCount];
        for (int i = 0; i < values.Length; i++)
        {
            if (!int.TryParse(values[i].Trim(), out deltas[i]))
            {
                throw new InvalidDataException(
                    $"[LoadCsv] {resourceName} 第 {rowIndex} 行选项 {optionIndex} 的影响数值“{values[i]}”不是有效整数。");
            }
        }

        return deltas;
    }

    private string[] ParseWorkEventIds(string value, string resourceName, int rowIndex)
    {
        return ParseWorkEventIds(value, workEvents, resourceName, rowIndex);
    }

    private string[] ParseWorkEventIds(
        string value,
        Dictionary<string, WorkEventData> availableEvents,
        string resourceName,
        int rowIndex)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new string[0];

        string[] rawIds = value.Split(new[] { '|', ';', '、' }, System.StringSplitOptions.RemoveEmptyEntries);
        List<string> ids = new List<string>();
        HashSet<string> uniqueIds = new HashSet<string>();
        foreach (string rawId in rawIds)
        {
            string eventId = rawId.Trim();
            if (!uniqueIds.Add(eventId))
            {
                throw new InvalidDataException(
                    $"[LoadCsv] {resourceName} 第 {rowIndex} 行的打工事件 ID 组包含重复 ID “{eventId}”。");
            }

            if (!availableEvents.ContainsKey(eventId))
            {
                throw new InvalidDataException(
                    $"[LoadCsv] {resourceName} 第 {rowIndex} 行引用了不存在的打工事件 ID “{eventId}”。");
            }

            ids.Add(eventId);
        }

        return ids.ToArray();
    }

    public WorkEventData GetWorkEvent(string eventId)
    {
        if (!workEvents.TryGetValue(eventId, out WorkEventData workEvent))
            throw new KeyNotFoundException($"未找到打工事件 ID “{eventId}”。");

        return workEvent;
    }

    public WorkEventData GetCharacterWorkEvent(string eventId)
    {
        if (!characterWorkEvents.TryGetValue(eventId, out WorkEventData workEvent))
            throw new KeyNotFoundException($"未找到角色打工事件 ID “{eventId}”。");

        return workEvent;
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

    private static List<string[]> ParseCsvRows(string csvText, string resourceName)
    {
        List<string[]> rows = new List<string[]>();
        List<string> row = new List<string>();
        StringBuilder field = new StringBuilder();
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
                    $"[ParseCsv] {resourceName} 第 {rows.Count + 1} 行的引号字段结束后包含非法字符“{current}”。");
            }

            if (current == '"')
            {
                if (field.Length > 0 || quotedFieldClosed)
                {
                    throw new InvalidDataException(
                        $"[ParseCsv] {resourceName} 第 {rows.Count + 1} 行包含位置非法的双引号。");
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
                $"[ParseCsv] {resourceName} 第 {rows.Count + 1} 行存在未闭合的双引号字段。");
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

    private int ParseThirdChoiceRequiredLevel(string value, string resourceName, int rowIndex)
    {
        return value.Trim() switch
        {
            "新手" => 0,
            "熟手" => 1,
            "老手" => 2,
            _ => throw new InvalidDataException(
                $"[LoadCsv] {resourceName} 第 {rowIndex} 行第三个打工选项的熟练度条件必须为“新手”、“熟手”或“老手”，实际为“{value}”。")
        };
    }

    private static int ParseNonNegativeInt(string value, string resourceName, int rowIndex, string fieldName)
    {
        if (!int.TryParse(value.Trim(), out int parsedValue) || parsedValue < 0)
        {
            throw new InvalidDataException(
                $"[LoadCsv] {resourceName} 第 {rowIndex} 行“{fieldName}”必须为非负整数，实际为“{value}”。");
        }

        return parsedValue;
    }

    private static void ParseThirdOptionBackboneRequirement(
        string typeValue,
        string requirementValue,
        string resourceName,
        int rowIndex,
        WorkEventData workEvent)
    {
        if (!int.TryParse(typeValue.Trim(), out int parsedType) || parsedType < 0 || parsedType > 2)
        {
            throw new InvalidDataException(
                $"[LoadCsv] {resourceName} 第 {rowIndex} 行“选项三骨气要求类型”只能为 0、1 或 2，实际为“{typeValue}”。");
        }

        BackboneRequirementType requirementType = (BackboneRequirementType)parsedType;
        if (requirementType == BackboneRequirementType.None)
        {
            if (!string.IsNullOrWhiteSpace(requirementValue))
            {
                throw new InvalidDataException(
                    $"[LoadCsv] {resourceName} 第 {rowIndex} 行“选项三骨气要求类型”为 0 时，“选项三骨气要求数值”必须留空。");
            }

            workEvent.thirdOptionBackboneRequirementType = requirementType;
            workEvent.thirdOptionBackboneRequirementValue = 0;
            return;
        }

        if (!int.TryParse(requirementValue.Trim(), out int parsedRequirementValue))
        {
            throw new InvalidDataException(
                $"[LoadCsv] {resourceName} 第 {rowIndex} 行“选项三骨气要求数值”必须为整数，实际为“{requirementValue}”。");
        }

        workEvent.thirdOptionBackboneRequirementType = requirementType;
        workEvent.thirdOptionBackboneRequirementValue = parsedRequirementValue;
    }

    TimeType ParseTimeType(string str, bool isChar)
    {
        if (isChar) return TimeType.CharOnly;
        str = str.Trim();

        // 兼容中文和英文
        switch (str)
        {
            case "AllDay":
            case "全天": return TimeType.AllDay;
            case "DayOnly":
            case "白天": return TimeType.DayOnly;
            case "NightOnly":
            case "晚上": return TimeType.NightOnly;
            case "SundayOnly":
            case "周日": return TimeType.SundayOnly;
            case "SundayMorning": return TimeType.SundayMorning;
            case "OddWeekMorning": return TimeType.OddWeekMorning;
            case "EvenWeekMorning": return TimeType.EvenWeekMorning;
            case "MusicBarNight": return TimeType.MusicBarNight;
            case "MorningOnly":
            case "上午": return TimeType.MorningOnly;
            case "AfternoonOnly":
            case "下午": return TimeType.AfternoonOnly;
            default:
                Debug.LogWarning($"未知的时间类型: {str}, 默认为全天");
                return TimeType.AllDay;
        }
    }
}
