using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class DialogArtNotice
{
    private const string ResourcePath = "SchemaTable/Configs/StoryMissingArt";
    private readonly Dictionary<(string, int), (string type, string name, string placeholder)> notes
        = new Dictionary<(string, int), (string, string, string)>();
    private bool loaded;
    public bool CGLoadFailed { get; private set; }
    private DialogNode current;
    private string cg;
    private string scene;
    private RectTransform panel;
    private TextMeshProUGUI label;

    private void LoadNotes()
    {
        loaded = true;
        TextAsset table = Resources.Load<TextAsset>(ResourcePath);
        if (table == null)
        {
            Debug.LogError($"缺少剧情素材标注表 Resources/{ResourcePath}.csv");
            return;
        }

        string[] rows = table.text.Split('\n');
        for (int i = 1; i < rows.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(rows[i])) continue;
            string[] cells = rows[i].Trim().Split(',');
            if (cells.Length != 6 || !int.TryParse(cells[1], out int first)
                || !int.TryParse(cells[2], out int last) || first < 1 || last < first || last > 100000
                || (cells[3] != "CG" && cells[3] != "场景"))
            {
                Debug.LogError($"剧情素材标注表第 {i + 1} 行格式错误。");
                continue;
            }
            for (int id = first; id <= last; id++)
                notes[(cells[0], id)] = (cells[3], cells[4], cells[5]);
        }
    }

    public void BeginLine(string sheet, DialogNode node, string background)
    {
        current = node;
        dirty = true;
        cg = scene = null;
        CGLoadFailed = false;
        if (!loaded) LoadNotes();
        if (!string.IsNullOrEmpty(DialogCGResources.GetPath(node.cg))) return;
        if (!notes.TryGetValue((sheet, node.index), out var note)) return;
        if (note.type == "CG" && node.cg == note.placeholder)
            cg = note.name;
        if (note.type == "场景" && background == note.placeholder)
            scene = note.name;
    }

    public void MissingCG(DialogNode node)
    {
        if (node != current) return;
        cg = node.cg;
        CGLoadFailed = true;
        dirty = true;
    }

    public void MissingScene(DialogNode node, string background)
    {
        if (node != current || node.cg == "黑屏") return;
        scene = background;
        dirty = true;
    }

    public void Clear()
    {
        current = null;
        cg = scene = null;
        CGLoadFailed = false;
        if (panel != null) panel.gameObject.SetActive(false);
    }

    public void Refresh(DialogVisual owner)
    {
        if (owner.IsUIHidden || owner.IsHistory || (cg == null && scene == null))
        {
            if (panel != null && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
            return;
        }
        if (panel == null) CreatePanel(owner);
        if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);
        if (!dirty) return;

        string detail = cg == null ? "" : "CG · " + cg;
        if (scene != null) detail += (cg == null ? "" : "\n") + "场景 · " + scene;
        label.text = "此处素材缺失\n" + detail;
        Vector2 size = label.GetPreferredValues(label.text, 500f, Mathf.Infinity);
        panel.sizeDelta = new Vector2(Mathf.Min(500f, Mathf.Ceil(size.x) + 4f) + 36f, Mathf.Ceil(size.y) + 20f);
        dirty = false;
    }

    private bool dirty;
    private void CreatePanel(DialogVisual owner)
    {
        var root = new GameObject("Missing Art", typeof(RectTransform), typeof(Image));
        root.layer = owner.gameObject.layer;
        panel = root.GetComponent<RectTransform>();
        panel.SetParent(owner.transform, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
        panel.anchoredPosition = new Vector2(-28f, -82f);
        var image = root.GetComponent<Image>();
        image.color = new Color32(39, 25, 20, 222);
        image.raycastTarget = false;

        var child = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        child.layer = root.layer;
        label = child.GetComponent<TextMeshProUGUI>();
        var rect = label.rectTransform;
        rect.SetParent(panel, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(16f, 8f);
        rect.offsetMax = new Vector2(-16f, -8f);
        label.font = owner.text.font;
        label.fontSize = 24f;
        label.alignment = TextAlignmentOptions.Right;
        label.color = new Color32(255, 223, 155, 255);
        label.richText = false;
        label.raycastTarget = false;
        dirty = true;
    }
}

