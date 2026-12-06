using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WorldApartMod;

public static class ModController
{
    public static MenuModel Create()
    {
        var model = new MenuModel { WritesEnabled = Plugin.EnableWrites, Log = Plugin.WriteLog };
        var players = new PlayerFeatures();
        var games = new MiniGameFeatures();
        var photos = new PhotostoneFeatures();
        PhotoRow? preview = null;
        model.TargetsInvalidated = () => preview = null;
        model.Sections.Add(new("角色与资源", () => players.ReadScalarRows().Where(x => x.Key != "speed").Select(row =>
            new MenuRow(row.Key, row.Name, !row.Enabled && row.Reason.Length > 0 && row.Min == row.Max ? "当前场景不可用" : $"当前 {Format(row.Value)}{row.Units}",
                row.Key == "lifespan" ? $"填写本次新增年数，1–{Format(Math.Min(row.MaxDelta, row.Max-row.Value))}；总上限 {Format(row.Max)}。{row.Reason}" :
                $"目标范围 {Format(row.Min)}–{Format(row.Max)}{row.Units}；单次最多 {Format(row.MaxDelta)}。{row.Reason}",
                row.Key == "lifespan" ? "1" : Format(row.Value), row.Enabled, row.Key == "lifespan" ? "增加" : "设置", input =>
                { players.SetScalar(row.Key, row.Key == "lifespan" ? row.Value + Number(input) : Number(input), row.Value, row.SnapshotToken); return "已修改并核对数值。"; })).ToArray()));
        model.Sections.Add(new("背包数量", () => players.ReadInventory().Select(row => new MenuRow(
            "bag:" + row.Uid, row.Name, $"当前 {row.Count} · {row.Category}",
            $"编号 {row.ItemId}；目标 {row.Minimum}–{row.Maximum}，单次最多变化 {row.MaxDelta}。{row.Reason}",
            row.Count.ToString(CultureInfo.InvariantCulture), row.Enabled, "设置", input =>
            { players.SetInventoryCount(row.Uid, Integer(input), row.Count, row.SnapshotToken); return "背包数量已修改并核对。"; }, Category: row.Category)).ToArray()));
        model.Sections.Add(new("添加物品", () =>
        {
            var rows = players.ReadItemCatalog().Select(row => new MenuRow(
                "item:" + row.Id, row.Name, row.Category + " · 编号 " + row.Id,
                $"填写本次新增数量，单次 1–{row.MaximumAdd}；每堆配置上限 {row.StackLimit}。{row.Reason}",
                "1", row.Enabled, "添加", input =>
                { players.AddItem(row.Id, Integer(input), row.SnapshotToken); return "物品已添加并核对，请在游戏中检查。"; }, Category: row.Category)).ToList();
            var hidden = players.HiddenCatalogReasons;
            if (hidden.Count > 0)
                rows.Add(new MenuRow("item-hidden", "未列出的物品", $"共 {hidden.Values.Sum()} 项不可添加，已隐藏",
                    string.Join("；", hidden.OrderByDescending(pair => pair.Value).Select(pair => $"{pair.Key.TrimEnd('。')} {pair.Value} 项")) + "。",
                    "", false, "", null));
            return rows.ToArray();
        }));
        model.Sections.Add(new("小游戏辅助", () => games.ReadStatuses().Select(row => new MenuRow(
            row.Key, row.Title, MiniGameValue(row),
            row.Reason.Length > 0 ? row.Reason : MiniGameHint(row),
            row.Value.HasValue ? Format(row.Value.Value) : "#action", row.CanExecute, row.Value.HasValue ? "设置" : "执行",
            input => games.Execute(row.Key, row.Value.HasValue ? checked((float)Number(input)) : null, row.RoundIdentity))).ToArray()));
        model.Sections.Add(new("留影完成清单", () =>
        {
            if (preview != null)
            {
                var selected = preview;
                return new[] {
                    new MenuRow("replay-warning", "强制重玩影响", selected.Name + " · " + selected.Stage, PhotostoneFeatures.ReplayPreview(selected), "", false, "", null),
                    new MenuRow("replay-confirm", "确认上述影响", "仅重置所选阶段", "失败或退出不会自动恢复记录。", "#action", true, "确认重玩", _ =>
                    { preview = null; return photos.Execute(selected, true, true); }),
                    new MenuRow("replay-cancel", "取消", "保持原状", "", "#action", true, "返回清单", _ => { preview = null; return "已取消重玩。"; }, false, FocusResult: true) };
            }
            var rows = photos.ReadRows(); var result = new List<MenuRow>();
            int regular = rows.Count(r => r.Status != "废弃配置" && r.Status != "任务／宠物");
            result.Add(new("photo-summary", "常规留影", $"已完成 {rows.Count(r => r.Status == "已完成")} / {regular}",
                "位置来自当前存档，请在人物移动后刷新。普通激活保留完成记录；重玩需先预览。", "", false, "", null));
            foreach (var row in rows)
            {
                string key = $"photo:{row.NpcId}:{row.SubId}";
                result.Add(new(key, row.Name + " · " + row.Stage, $"{row.Status} · {row.Success?.ToString() ?? "?"} / 1",
                    row.Location + "；" + row.Reason, "#action", row.CanActivate, "激活", _ => photos.Execute(row, false, false)));
                if (row.CanReplay) result.Add(new(key + ":preview", row.Name + " · 重玩", "先查看影响", row.ReplayReason,
                    "#action", true, "预览影响", _ => { preview = row; return "请阅读重玩影响，再明确确认。"; }, false, FocusResult: true));
            }
            return result;
        }));
        model.Sections.Add(new("功能与说明", () => new[] {
            new MenuRow("about", "版本", "v" + Plugin.PluginVersion, "MelonLoader 内置版。已在 Steam build 27076172 实机测试读取、修改属性、背包数量、添加物品、小游戏速度、双修、炼器、炼丹、丹方探索、刮玉和留影激活／重玩；功法学习、疏经导脉、秒说服尚未实测。默认可修改，改为只读见“安装与兼容”。", "", false, "", null),
            new MenuRow("help", "操作方法", Plugin.ToggleKeyLabel + " 打开或收起（可在 MelonPreferences.cfg 的 ToggleKey 修改）", "进入存档后，选择页面并读取。修改前备份存档；每次写入后核对游戏，需要保留时正常保存。小游戏先在游戏中正常进入对局。", "", false, "", null),
            new MenuRow("bounds", "输入含义", "目标值 / 新增量", "目标值填修改后的数字。寿元和物品获取填写本次新增量。修改不会绕过游戏原有结算流程。", "", false, "", null),
            new MenuRow("compat", "安装与兼容", "Steam build " + Plugin.TargetBuild, "需要本游戏可用的 MelonLoader 0.7.3 兼容引导版（完整包已附带）；WorldApartMod.dll 在游戏目录 Mods 文件夹，须在游戏关闭时放入、替换或删除。只读查看：UserData/MelonPreferences.cfg 中 EnableWrites = false。不要同时使用独立修改器。", "", false, "", null)
        }));
        return model;
    }

    /// <summary>Short value column; one-shot rows keep their detail in the hint only, so it is not shown twice.</summary>
    private static string MiniGameValue(MiniGameStatus row)
    {
        // A refused row's placeholder value (often 0 with range 0–0) is not a game reading.
        if (row.Value.HasValue && !row.CanExecute && row.Reason.Length > 0) return "当前场景不可用";
        if (row.Value.HasValue) return $"当前 {Format(row.Value.Value)}";
        if (row.Reason.Length > 0) return row.Detail;
        return row.CanExecute ? "可执行" : "";
    }

    /// <summary>Detail sentence plus the allowed range, without doubled or leading punctuation.</summary>
    private static string MiniGameHint(MiniGameStatus row)
    {
        if (!row.Value.HasValue) return row.Detail;
        string range = $"{row.InputLabel} {Format(row.Minimum)}–{Format(row.Maximum)}。";
        string detail = row.Detail.Trim().TrimEnd('；', ';');
        if (detail.Length == 0) return range;
        return detail + (detail.EndsWith("。") ? "" : "。") + range;
    }

    private static string Format(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
    private static double Number(string text)
    {
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            throw new InvalidOperationException("请输入有效数字，不能输入空值、无穷大或 NaN。");
        return value;
    }
    private static int Integer(string text)
    {
        var value = Number(text);
        if (value != Math.Truncate(value) || value < int.MinValue || value > int.MaxValue)
            throw new InvalidOperationException("数量必须是允许范围内的整数。");
        return (int)value;
    }
}
