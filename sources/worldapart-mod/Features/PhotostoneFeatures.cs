using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WorldApartMod;

public sealed record PhotoRow(int NpcId, int SubId, string Name, string Stage, string Location,
    string Status, int? Success, bool CanActivate, bool CanReplay, string Reason, string ReplayReason, string Identity);

public sealed class PhotostoneFeatures
{
    private static string? _uncertain;
    private static readonly HashSet<string> Dispatched = new();
    private const string NpcIdType = "LubanDatas.TbNpcBaseCfgId";
    private const string SubIdType = "LubanDatas.TbNpcInteractGameEntrySubid";
    private sealed record Evidence(PlayerContext Context, Il2CppObject Manager, Il2CppObject Npc,
        Il2CppObject Runtime, Il2CppObject Entry, IReadOnlyDictionary<int, int> Statistics, string Usage,
        string Quests, int Active, string Scene, string Time, Il2CppObject StatisticsObject,
        Il2CppObject UsageObject, Il2CppObject DateObject, string Identity, PhotoRow Row);

    public IReadOnlyList<PhotoRow> ReadRows() => ReadEvidence().Select(x => x.Row).ToArray();

    private static Il2CppObject Manager()
    {
        var main = Il2CppApi.FindClass("Game", "A1Main").StaticObject("_instance");
        main.RequireClass("Game.A1Main");
        var matches = main.Object("_managers").ListObjects(128)
            .Where(x => !x.IsNull && x.Class.FullName == "Game.NpcLogicManager").ToArray();
        Require(matches.Length == 1, "留影管理器尚未唯一就绪。");
        return matches[0];
    }

    private static string QuestState(Il2CppObject manager, int npcId, out bool owned)
    {
        var typed = new Il2CppGame.NpcLogicManager(manager.Pointer);
        var owners = typed._questSpecialStateOwners;
        Require(owners != null, "任务特殊互动集合尚未初始化。");
        var values = new List<string>();
        var iterator = owners!.GetEnumerator();
        owned = false;
        try
        {
            while (iterator.MoveNext())
            {
                Require(values.Count < 4096, "任务特殊互动集合过大。");
                var current = iterator.Current;
                owned |= current.NpcId.Value == npcId;
                values.Add($"{current.QuestId.Value}:{current.NpcId.Value}:{current.SubId.Value}");
            }
        }
        finally { iterator.Dispose(); }
        return string.Join(";", values.OrderBy(x => x, StringComparer.Ordinal));
    }

    private static string UsageState(Il2CppObject runtime)
    {
        var usage = runtime.Object("<ActionUsageRecords>k__BackingField");
        Require(!usage.IsNull, "互动使用记录尚未初始化。");
        return string.Join(";", usage.ListIntDictionary(1024).OrderBy(x => x.Key).Select(x =>
        {
            x.Value.RequireClass("Game.Model.NpcInteractionActionUsageRecord");
            int count = x.Value.Int("<UsedCount>k__BackingField");
            Require(x.Key > 0 && count >= 0, "互动使用记录异常。");
            return $"{x.Key}:{x.Value.Pointer:X}:{count}:{x.Value.Long("<CycleKey>k__BackingField")}";
        }));
    }

    private static string Location(PlayerContext context, Il2CppObject npc)
    {
        // Display-only lookup: location failure never changes activation semantics.
        try
        {
            if (npc.Int("<WorldStatus>k__BackingField") != 0) return "角色未登场或已离场";
            var typedNpc = new Il2CppGame.Model.NpcModel(npc.Pointer);
            var world = new Il2CppGame.Model.GameWorldModel(context.World.Pointer);
            if (!world.Spaces.TryGetValue(typedNpc.CurrentSpaceUuid, out var space) || space == null)
                return "场景暂不可定位";
            if (space.GameWorld.Pointer != context.World.Pointer || (int)space.WorldStatus != 0)
                return "场景尚未开放";
            var tables = GameData.Tables();
            var typedTables = new Il2CppLubanDatas.Tables(tables.Pointer);
            var parts = new List<string>(); var seen = new HashSet<int>();
            var id = space.SpaceId;
            while (id.Value > 0)
            {
                Require(seen.Add(id.Value) && seen.Count <= 16, "场景父级链循环。");
                var cfg = typedTables.TbSpace.GetOrDefault(id);
                if (cfg == null) { parts.Add("场景 " + id.Value); break; }
                string text = cfg.spaceName.GetText("zh-Hans");
                parts.Add(string.IsNullOrWhiteSpace(text) ? "场景 " + id.Value : text);
                // fatherSpace is Nullable<TbSpaceId>; the interop wrapper boxes it, which drops the
                // has-value flag, so read the raw field with its layout checked instead.
                int? father = new Il2CppObject(cfg.Pointer).NullableInt("<fatherSpace>k__BackingField", "LubanDatas.TbSpaceId");
                if (!father.HasValue) break;
                id = new Il2CppLubanDatas.TbSpaceId(father.Value);
            }
            parts.Reverse();
            return string.Join(" / ", parts.Distinct());
        }
        catch (Exception ex) { return "位置未能核实：" + ex.Message; }
    }

    private static string Fingerprint(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    private static string Stats(IReadOnlyDictionary<int, int> values) => string.Join(";", values.OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Value}"));
    private static string CurrentTime(PlayerContext context)
    {
        var date = context.World.Object("<CurrentGameTime>k__BackingField");
        return string.Join("-", new[] { "Year", "Month", "Day", "Unit" }.Select(date.Int));
    }

    private static IReadOnlyList<Evidence> ReadEvidence()
    {
        Il2CppApi.AssertMainThread();
        var context = PlayerContext.Resolve();
        var manager = Manager();
        string scene = "", sceneReason = "";
        try { scene = PlayerContext.RequireOrdinaryScene(); }
        catch (Exception ex) { sceneReason = ex.Message; }
        if (manager.Bool("_isExecutingNpcInteractAction")) sceneReason = "请结束当前角色互动，回到普通场景再激活。";
        string time = CurrentTime(context);
        var dateObject = context.World.Object("<CurrentGameTime>k__BackingField");
        var tables = GameData.Tables();
        var table = tables.Object("<TbNpcInteractGameEntry>k__BackingField");
        table.RequireClass("LubanDatas.TbNpcInteractGameEntry");
        var overrides = table.Object("_overrides");
        bool original = overrides.IsNull || (overrides.Class.FullName == "System.Collections.Generic.List`1" ? overrides.Int("_size") == 0 :
            overrides.Class.FullName == "System.Collections.Generic.Dictionary`2" && overrides.Int("_count") >= 0 &&
            overrides.Int("_count") == overrides.Int("_freeCount"));
        var configRows = table.Object("_dataList").ListObjects(8192);
        var result = new List<Evidence>();
        var getter = context.World.Class.FindMethodExact("GetNpc", Il2CppKind.Class, NpcIdType, "System.Boolean");
        foreach (var group in PhotoCatalog.Entries.GroupBy(x => x.NpcId))
        {
            var npc = getter.Invoke(context.World, Il2CppArg.IntStruct(group.Key, NpcIdType), Il2CppArg.Bool(true));
            IReadOnlyDictionary<int, int> stats = new Dictionary<int, int>();
            Il2CppObject runtime = default, statistics = default, usageObject = default;
            int active = 0; string usage = "", reason = "", quests = "", place = "未知";
            bool questOwned = false; bool known = false;
            if (npc.IsNull) reason = "当前存档未找到此角色。";
            else
            {
                npc.RequireClass("Game.Model.NpcModel");
                Require(npc.Int("<NpcCfgId>k__BackingField") == group.Key && npc.Object("<GameWorld>k__BackingField").Pointer == context.World.Pointer,
                    "角色身份或所属存档变化。");
                place = Location(context, npc);
                runtime = npc.Object("<NpcInteractionRuntime>k__BackingField");
                statistics = npc.Object("<MiniGameStatistics>k__BackingField");
                known = !statistics.IsNull;
                if (known) stats = statistics.ListIntValues(512);
                Require(stats.All(x => x.Key > 0 && x.Value >= 0), "留影完成记录异常。");
                quests = QuestState(manager, group.Key, out questOwned);
                if (!runtime.IsNull)
                {
                    runtime.RequireClass("Game.Model.NpcInteractionRuntimeState");
                    active = runtime.Int("<SpecialSubId>k__BackingField");
                    usage = UsageState(runtime);
                    usageObject = runtime.Object("<ActionUsageRecords>k__BackingField");
                }
                if (npc.Int("<WorldStatus>k__BackingField") != 0) reason = "角色尚未登场或已离场。";
                else if (runtime.IsNull || !known) reason = "互动状态未初始化，请先在游戏中与角色正常互动。";
                else if (questOwned) reason = "角色有任务保留的特殊互动，不能覆盖。";
                else if (sceneReason.Length > 0) reason = sceneReason;
            }
            int first = group.Where(x => known && stats.GetValueOrDefault(x.SubId) < x.MaxSuccess).Select(x => x.Stage).DefaultIfEmpty(-1).Min();
            foreach (var entry in group)
            {
                string blocked = reason;
                var matches = configRows.Where(x => x.Int("<npcId>k__BackingField") == entry.NpcId && x.Int("<subId>k__BackingField") == entry.SubId).ToArray();
                var config = matches.Length == 1 ? matches[0] : default;
                if (entry.Category != "regular") blocked = entry.Category == "deprecated" ? "废弃配置，仅显示。" : "任务／宠物专用，依游戏任务触发。";
                else if (blocked.Length == 0 && !original) blocked = "留影配置表被其他 MOD 覆盖，仅显示。";
                else if (blocked.Length == 0 && config.IsNull) blocked = $"游戏配置中找不到此阶段（找到 {matches.Length} 条），仅显示。";
                else if (blocked.Length == 0 && Mismatch(config, entry) is { Length: > 0 } difference) blocked = $"游戏配置与留影清单不一致（{difference}），仅显示。";
                else if (blocked.Length == 0 && active != 0) blocked = active == entry.SubId ? "本阶段已激活，请回游戏继续。" : "角色已有其他特殊互动，请先正常处理。";
                else if (blocked.Length == 0 && entry.Depends.HasValue && !stats.ContainsKey(entry.Depends.Value)) blocked = "前置阶段记录不存在，请先完成前置留影。";
                else if (blocked.Length == 0 && npc.Int("<Intimacy>k__BackingField") < entry.Intimacy) blocked = "亲密度未达到要求。";
                string replayReason = blocked;
                int? count = known ? stats.GetValueOrDefault(entry.SubId) : null;
                if (blocked.Length == 0 && count >= entry.MaxSuccess) blocked = "此阶段已完成，重玩需先查看并确认影响。";
                if (blocked.Length == 0 && first != entry.Stage) blocked = "请先激活最前面的未完成阶段。";
                int intimacy = npc.IsNull ? 0 : npc.Int("<Intimacy>k__BackingField");
                string identity = Fingerprint($"{context.Token}|{manager.Pointer:X}|{tables.Pointer:X}|{scene}|{time}|{dateObject.Pointer:X}|{npc.Pointer:X}|{runtime.Pointer:X}|{config.Pointer:X}|{statistics.Pointer:X}|{usageObject.Pointer:X}|{intimacy}|{active}|{Stats(stats)}|{usage}|{quests}|{blocked}|{replayReason}");
                if (_uncertain != null || MutationSafety.Blocked) blocked = replayReason = "上次修改结果未确认，当前会话已停止写入。";
                if (Dispatched.Contains(identity)) blocked = replayReason = "该请求已执行，请在游戏中核对，勿重试。";
                string status = entry.Category != "regular" ? entry.Category == "deprecated" ? "废弃配置" : "任务／宠物" :
                    count == null ? "未知" : active == entry.SubId ? "已激活" : count >= entry.MaxSuccess ? "已完成" : "未完成";
                var row = new PhotoRow(entry.NpcId, entry.SubId, entry.Name, new[] { "", "普通", "精品", "珍贵" }[Math.Clamp(entry.Stage, 0, 3)], place,
                    status, count, blocked.Length == 0, replayReason.Length == 0, blocked, replayReason, identity);
                result.Add(new Evidence(context, manager, npc, runtime, config, stats, usage, quests, active, scene, time,
                    statistics, usageObject, dateObject, identity, row));
            }
        }
        context.RequireSame(PlayerContext.Resolve());
        Require(GameData.Tables().Pointer == tables.Pointer && Manager().Pointer == manager.Pointer && CurrentTime(context) == time,
            "读取期间配置、角色管理器或日期变化，请重新读取。");
        return result;
    }

    /// <summary>Names every config value that differs from the catalog; empty when the stage matches.</summary>
    private static string Mismatch(Il2CppObject row, PhotoEntry c)
    {
        if (row.Class.FullName != "LubanDatas.data.NpcInteractGameEntry") return "配置类型 " + row.Class.FullName;
        var differences = new List<string>();
        void Compare(string label, object? actual, object? expected)
        {
            if (!Equals(actual, expected)) differences.Add($"{label} {actual?.ToString() ?? "空"}，清单 {expected?.ToString() ?? "空"}");
        }
        Compare("角色", row.Int("<npcId>k__BackingField"), c.NpcId);
        Compare("阶段", row.Int("<subId>k__BackingField"), c.SubId);
        Compare("玩法类型", row.Int("<interactGameType>k__BackingField"), 1);
        Compare("玩法参数", row.Int("<interactGameParam>k__BackingField"), c.GameParam);
        Compare("奖励", row.Int("<reward>k__BackingField"), c.Reward);
        Compare("亲密度", row.Int("<UnlockIntimacy>k__BackingField"), c.Intimacy);
        Compare("优先级", row.Int("<triggerPriority>k__BackingField"), c.Priority);
        Compare("次数上限", row.NullableInt("<maxSuccessCount>k__BackingField", "System.Int32"), (int?)c.MaxSuccess);
        Compare("前置阶段", row.NullableInt("<dependsSubId>k__BackingField", SubIdType), c.Depends);
        return string.Join("；", differences);
    }

    public string Execute(PhotoRow shown, bool force, bool confirmed)
    {
        Require(_uncertain == null && !MutationSafety.Blocked, "先前操作结果未确认，当前会话已停止写入。");
        Require(!force || confirmed, "强制重玩必须先明确确认影响。");
        var before = ReadEvidence().Single(x => x.Row.NpcId == shown.NpcId && x.Row.SubId == shown.SubId);
        Require(before.Identity == shown.Identity, "留影状态已变化，请刷新后重试。");
        Require(force ? before.Row.CanReplay : before.Row.CanActivate, force ? before.Row.ReplayReason : before.Row.Reason);
        var eligible = before.Manager.Class.FindMethodExact("MeetsSpecialEntryRequirements", Il2CppKind.Boolean,
            "Game.Model.NpcModel", "LubanDatas.data.NpcInteractGameEntry", "System.Boolean");
        Require(eligible.Invoke(default, Il2CppArg.Reference(before.Npc), Il2CppArg.Reference(before.Entry), Il2CppArg.Bool(force)).AsBool(),
            "游戏未允许该阶段，未修改。");
        var afterEligibility = ReadEvidence().Single(x => x.Row.NpcId == shown.NpcId && x.Row.SubId == shown.SubId);
        Require(afterEligibility.Identity == before.Identity, "游戏条件检查后状态变化，未派发激活；请刷新。");
        var selected = force ? before.Manager.Class.FindMethodExact("ForceSetSpecialState", Il2CppKind.Boolean, NpcIdType, SubIdType) :
            before.Manager.Class.FindMethodExact("SetSpecialState", Il2CppKind.Boolean, "Game.Model.NpcModel", "System.Int32", "System.Boolean");
        Require(!Dispatched.Contains(before.Identity), "本请求已派发，不能重复执行。");
        bool started = false;
        try
        {
            MutationSafety.Execute(force ? "photostone.replay" : "photostone.activate", () =>
            {
            Dispatched.Add(before.Identity);
            started = true;
            bool ok = force ? selected.Invoke(before.Manager, Il2CppArg.IntStruct(shown.NpcId, NpcIdType), Il2CppArg.IntStruct(shown.SubId, SubIdType)).AsBool() :
                selected.Invoke(default, Il2CppArg.Reference(before.Npc), Il2CppArg.Int(shown.SubId), Il2CppArg.Bool(true)).AsBool();
            Require(ok, "游戏未确认激活结果。");
            }, () =>
            {
            before.Context.RequireSame(PlayerContext.Resolve());
            Require(Manager().Pointer == before.Manager.Pointer && PlayerContext.RequireOrdinaryScene() == before.Scene &&
                CurrentTime(before.Context) == before.Time, "通知回调后管理器、场景或日期变化，结果未确认。");
            var canonicalNpc = before.Context.World.Class.FindMethodExact("GetNpc", Il2CppKind.Class, NpcIdType, "System.Boolean")
                .Invoke(before.Context.World, Il2CppArg.IntStruct(shown.NpcId, NpcIdType), Il2CppArg.Bool(true));
            Require(canonicalNpc.Pointer == before.Npc.Pointer &&
                before.Npc.Object("<GameWorld>k__BackingField").Pointer == before.Context.World.Pointer &&
                before.Npc.Int("<NpcCfgId>k__BackingField") == shown.NpcId && before.Npc.Int("<WorldStatus>k__BackingField") == 0,
                "通知回调后角色登记或所属存档变化。");
            Require(before.Context.World.Object("<CurrentGameTime>k__BackingField").Pointer == before.DateObject.Pointer &&
                before.Npc.Object("<MiniGameStatistics>k__BackingField").Pointer == before.StatisticsObject.Pointer &&
                before.Runtime.Object("<ActionUsageRecords>k__BackingField").Pointer == before.UsageObject.Pointer,
                "通知回调后日期或互动记录对象变化，结果未确认。");
            Require(before.Npc.Object("<NpcInteractionRuntime>k__BackingField").Pointer == before.Runtime.Pointer,
                "操作后角色互动对象已更换。");
            Require(before.Runtime.Int("<SpecialSubId>k__BackingField") == shown.SubId, "激活状态未保留。");
            var expected = before.Statistics.ToDictionary(x => x.Key, x => x.Value);
            if (force) expected.Remove(shown.SubId);
            Require(Stats(before.Npc.Object("<MiniGameStatistics>k__BackingField").ListIntValues(512)) == Stats(expected), "完成记录变化超出预期。");
            Require(UsageState(before.Runtime) == before.Usage && QuestState(before.Manager, shown.NpcId, out _) == before.Quests,
                "互动使用记录或任务归属变化超出预期。");
            });
            return "已激活，请回游戏与角色进行留影互动。";
        }
        catch (Exception ex)
        {
            if (!started) throw;
            _uncertain = ex.Message;
            throw new InvalidOperationException("操作结果未确认，勿重复执行：" + ex.Message, ex);
        }
    }

    public static string ReplayPreview(PhotoRow row) => $"{row.Name} · {row.Stage}（{row.SubId}），成功 {row.Success} 次。\n" +
        "将删除本阶段已有成功记录并激活；其他阶段保持原样。不立即发奖或推进时间，之后完成可能再次获得正常奖励。失败、退出或未开始都不会自动恢复，可能影响后续条件。请先备份存档。";
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
}
