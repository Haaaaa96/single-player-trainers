using System;
using System.Collections.Generic;

namespace WorldApartMod;

public static class GameData
{
    public static Il2CppObject Tables()
    {
        var tables = Il2CppApi.FindClass("LubanDatas", "Tables").StaticObject("Current");
        tables.RequireClass("LubanDatas.Tables");
        var manager = Il2CppApi.ExistingSingleton("Game", "ConfigManager");
        Il2CppApi.Check(manager.Object("<Tables>k__BackingField").Pointer == tables.Pointer, "配置表正在切换，暂不提供操作。");
        return tables;
    }
    public static IReadOnlyDictionary<int, Il2CppObject> TableRows(string suffix, int max = 10000)
    {
        var tables = Tables(); var table = tables.Object("<Tb" + suffix + ">k__BackingField");
        table.RequireClass("LubanDatas.Tb" + suffix);
        var overrides = table.Object("_overrides");
        if (!overrides.IsNull)
        {
            bool empty;
            if(overrides.Class.FullName=="System.Collections.Generic.Dictionary`2")
            {
                int count=overrides.Int("_count"),free=overrides.Int("_freeCount"); empty=count>=0&&count<=max&&count==free;
            }
            else if(overrides.Class.FullName=="System.Collections.Generic.List`1")
            {
                // OverrideEntry<T> may be a value type; checking an empty list needs no element dereference.
                empty=overrides.Int("_size")==0; _=overrides.Int("_version");
            }
            else throw new InvalidOperationException("配置覆盖容器类型尚未支持。");
            Il2CppApi.Check(empty, "配置表存在覆盖项，此版本暂不修改该项。");
        }
        var result = new Dictionary<int, Il2CppObject>();
        foreach (var row in table.Object("_dataList").ListObjects(max))
        {
            row.RequireClass("LubanDatas.data." + suffix); int id = row.Int("<id>k__BackingField");
            Il2CppApi.Check(!result.ContainsKey(id), "配置行编号重复。"); result.Add(id, row);
        }
        Il2CppApi.Check(Tables().Pointer == tables.Pointer, "读取期间配置表变化。");
        return result;
    }
    public static string Localized(Il2CppObject row, string field)
    {
        var text = row.ValueObject(field, "LubanDatas.L10nText");
        text.RequireClass("LubanDatas.L10nText");
        var languages = text.Object("<Languages>k__BackingField").StringDictionary(32);
        if (languages.TryGetValue("zh-Hans", out string? chinese) && !string.IsNullOrWhiteSpace(chinese)) return chinese;
        if (languages.TryGetValue("en-US", out string? english)) return english;
        return "未命名";
    }
}
