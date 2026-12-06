using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace WorldApartMod;

public sealed class MiniGameStatus
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public bool CanExecute { get; init; }
    public string Reason { get; init; } = "";
    public string RoundIdentity { get; init; } = "";
    public float? Value { get; init; }
    public float Minimum { get; init; }
    public float Maximum { get; init; }
    public float MaximumChange { get; init; } = 1000;
    public bool IntegerOnly { get; init; }
    public bool OneShot { get; init; }
    public string InputLabel { get; init; } = "目标值";
    internal Action<float?>? Write { get; init; }
}

// Called from the shared main-thread executor, never from IMGUI Layout/Repaint.
// Closing the menu does not reset completed/uncertain rounds.
public sealed class MiniGameFeatures
{
    private static readonly HashSet<string> Dispatched = new();
    private const string LearnNs = "Game.UI.UPFLogic.LearnGongfa.";
    private const string MedNs = "Game.UI.UPFLogic.MedGame.";
    private const string DualNs = "Game.UI.UPFLogic.DualCultivate.";
    private const string JadeNs = "Game.UI.UPFLogic.GambleStone.";
    private const string PillNs = "Game.UI.UPFLogic.RefiningPills.";
    private const string CraftNs = "Game.UI.UPFLogic.Alchemy.";
    private readonly (string Key, string Title, Func<List<MiniGameStatus>> Read)[] groups;

    public MiniGameFeatures()
    {
        groups = new (string, string, Func<List<MiniGameStatus>>)[] {
            ("learning", "功法学习", ReadLearning), ("meridian", "疏经导脉", ReadMeridian),
            ("speed", "游戏速度", ReadSpeed), ("dual", "双修", ReadDual),
            ("alchemy", "炼丹最高品阶", ReadAlchemy), ("pilltalent", "炼丹天赋", ReadPillTalents),
            ("crafting", "炼器最高品阶与全部词条", ReadCrafting), ("crafttalent", "炼器天赋点", ReadCraftTalent),
            ("jade", "刮玉全部揭示", ReadJade), ("persuasion", "秒说服", ReadPersuasion),
            ("recipe", "丹方探索", ReadRecipe)
        };
    }

    public IReadOnlyList<MiniGameStatus> ReadStatuses()
    {
        Il2CppApi.AssertMainThread();
        var result = new List<MiniGameStatus>();
        foreach (var group in groups)
        {
            try { result.AddRange(group.Read().Select(Decorate)); }
            catch (Exception e) { result.Add(Disabled(group.Key, group.Title, e.Message)); }
        }
        return result;
    }

    private static MiniGameStatus Decorate(MiniGameStatus row)
    {
        var reason = MutationSafety.Blocked ? "上次操作结果未确认，已停止全部写入；请检查游戏并保留日志。" :
            row.OneShot && Dispatched.Contains(row.Key + ":" + row.RoundIdentity) ? "本局已执行过，请在游戏中核对结果；不会重复结算。" : row.Reason;
        if (reason.Length == 0) return row;
        return new MiniGameStatus { Key=row.Key, Title=row.Title, Detail=row.Detail, Value=row.Value, Minimum=row.Minimum,
            Maximum=row.Maximum, MaximumChange=row.MaximumChange, IntegerOnly=row.IntegerOnly, InputLabel=row.InputLabel,
            OneShot=row.OneShot, RoundIdentity=row.RoundIdentity, CanExecute=false, Reason=reason };
    }

    public string Execute(string key, float? value, string expectedIdentity)
    {
        Il2CppApi.AssertMainThread();
        Require(!MutationSafety.Blocked, "上次修改结果未确认，当前游戏会话已停止写入。");
        var group = groups.SingleOrDefault(g => key == g.Key || key.StartsWith(g.Key + ".", StringComparison.Ordinal));
        Require(group.Read != null, "未知小游戏功能。");
        var row = Decorate(group.Read!().Single(r => r.Key == key));
        Require(row.CanExecute && row.Write != null, row.Reason.Length > 0 ? row.Reason : "当前功能不可执行。");
        Require(!string.IsNullOrEmpty(expectedIdentity) && row.RoundIdentity == expectedIdentity, "当前局或数值已变化，请刷新后重试。");
        if (row.Value.HasValue)
        {
            Require(value.HasValue, "请填写目标值。");
            ValidateInput(value!.Value, row.Value.Value, row.Minimum, row.Maximum, row.MaximumChange, row.IntegerOnly);
        }
        else Require(!value.HasValue, "此操作不接受数值输入。");
        var stamp = row.Key + ":" + row.RoundIdentity;
        // Every precondition is checked by the fresh reader above before this boundary.
        // Write callbacks include their native readback proof; the common guard journals both.
        MutationSafety.Execute(key, () => {
            if (row.OneShot) Require(Dispatched.Add(stamp), "本局已经派发过该操作。");
            row.Write!(value);
        }, () => { });
        return row.OneShot ? "已执行当前局操作，请在游戏中继续并核对正常结算。" : "已设置并核对数值。";
    }

    public static void ValidateInput(float target, float current, float min, float max, float maxChange, bool integer)
    {
        Require(float.IsFinite(target) && float.IsFinite(current) && float.IsFinite(min) && float.IsFinite(max) &&
            min <= max && target >= min && target <= max && current >= min && current <= max,
            "目标值或当前值超出本局允许范围。");
        Require(!integer || MathF.Truncate(target) == target, "此项目只接受整数。");
        Require(target != current, "目标值与当前值相同。");
        Require(Math.Abs(target-current) <= maxChange, "超过单次允许变化量。");
    }

    private static MiniGameStatus Disabled(string key, string title, string reason) => new() { Key=key, Title=title, Reason=reason };
    private static void Require(bool value, string message) => ActivePanels.Require(value, message);
    private static void False(Il2CppObject obj, params string[] fields)
    { foreach (var f in fields) Require(!obj.Bool(f), "游戏正在加载、暂停或结算：" + f); }
    private static void Present(Il2CppObject obj, params string[] fields)
    { foreach (var f in fields) Require(!obj.Object(f).IsNull, "当前局所需对象尚未准备完成：" + f); }
    private static void Absent(Il2CppObject obj, params string[] fields)
    { foreach (var f in fields) Require(obj.Object(f).IsNull, "游戏协程或过渡尚未完成：" + f); }
    private static void Range(float value, float min, float max) => Require(float.IsFinite(value) && value >= min && value <= max, "游戏数值或配置超出已核验范围。");
    private static string P(Il2CppObject obj) => obj.Pointer.ToString("X");
    private static Il2CppObject Typed(Il2CppObject obj, string name)
    { Require(!obj.IsNull && obj.Class.FullName == name, "游戏对象类型或版本不匹配：" + name); return obj; }
    private static Il2CppObject Player() => PlayerContext.Resolve().Player;
    private static Il2CppObject Tables() => GameData.Tables();
    private static Il2CppObject Table(string name)
    {
        var table = Tables().Object("<Tb" + name + ">k__BackingField");
        table.RequireClass("LubanDatas.Tb" + name);
        var overrides = table.Object("_overrides");
        if (!overrides.IsNull)
        {
            bool empty;
            if (overrides.Class.FullName == "System.Collections.Generic.Dictionary`2")
            {
                int count = overrides.Int("_count"), free = overrides.Int("_freeCount");
                empty = count >= 0 && count <= 10000 && count == free;
            }
            else if (overrides.Class.FullName == "System.Collections.Generic.List`1")
                empty = overrides.Int("_size") == 0;
            else throw new InvalidOperationException("配置覆盖容器类型尚未支持。");
            Require(empty, "配置有运行时覆盖，当前功能暂不支持。");
        }
        return table;
    }

    // No item whitelist is reused here: pill QTE and NPC interaction have their own legal scenes.
    private static Il2CppObject StableScene(string[] allowed, Il2CppObject npc = default)
    {
        var main = Typed(Il2CppApi.FindClass("Game", "A1Main").StaticObject("_instance"), "Game.A1Main");
        Require(main.Bool("<IsInitialized>k__BackingField"), "游戏尚未完成初始化。");
        False(main, "_isDestroying", "m_IsStarting", "m_QuitRequested", "m_QuitAllowed", "m_ManagersDestroyed");
        var managers = main.Object("_managers").ListObjects(128);
        var life = managers.Single(x => x.Class.FullName == "Game.GameLifecycleManager");
        var space = managers.Single(x => x.Class.FullName == "Game.SpaceManager");
        False(life, "m_IsLeaving", "m_ShuttingDown"); False(space, "_isTransitioning", "m_IsUnloadingWorld");
        Absent(space, "_pendingChangeSpaceRequest", "m_TransitionPreparation");
        var handler = space.Object("_currentSpaceHandler");
        Require(allowed.Contains(handler.Class.FullName), "当前场景不适用于此操作，请返回对应的稳定场景。");
        Require(Il2CppApi.FindClass("Game.Logic.Combat", "WaveCombatManager").StaticObject("<Instance>k__BackingField").IsNull,
            "战斗或战斗结算尚未结束。");
        if (handler.Class.FullName == "Game.SpaceHandlers.SingleSpaceHandler")
            Require(!npc.IsNull && handler.Object("CurNpc").Pointer == npc.Pointer, "当前互动场景角色与说服对象不同。");
        return handler;
    }
    private static void StableOrdinary() => StableScene(new[] { "Game.SpaceHandlers.MainSpaceHandler" });
    private static void StablePill() => StableScene(new[] { "Game.SpaceHandlers.MainSpaceHandler", "Game.SpaceHandlers.RefiningPillsSpaceHandler" });
    private static MiniGameStatus Scalar(string key, string title, Il2CppObject obj, string field, float value, float min, float max,
        bool integer, string identity, string detail = "", float change = 1000) => new() {
            Key=key, Title=title, Value=value, Minimum=min, Maximum=max, MaximumChange=change, IntegerOnly=integer,
            CanExecute=true, RoundIdentity=identity + ":" + value.ToString("R", CultureInfo.InvariantCulture), Detail=detail,
            Write=target => {
                if (integer) obj.SetInt(field, checked((int)target!.Value)); else obj.SetFloat(field, target!.Value);
                Require((integer ? obj.Int(field) : obj.Float(field)) == target!.Value, "设置后的读回数值不一致。");
            }
        };
    private static MiniGameStatus Action(string key, string title, string identity, Action run, string detail="") => new() {
        Key=key, Title=title, CanExecute=true, OneShot=true, RoundIdentity=identity, Detail=detail, Write=_=>run() };

    private static List<MiniGameStatus> ReadLearning()
    {
        var panel = ActivePanels.Current(LearnNs + "LearnGongfaPanel");
        var vm = Typed(panel.Object("_runtime"), LearnNs + "LearnGongfaRuntime");
        var cfg = Typed(vm.Object("_config"), "LubanDatas.data.MiniGameLearnGongfa");
        Require(panel.Object("_config").Pointer == cfg.Pointer && panel.Bool("_gameStartedNotified"), "学习局尚未开始或配置已变化。");
        False(panel, "_resultShown", "_resultSuccess", "_learnEffectFailed", "_callbackInvoked", "_shouldCompleteLearningOnExit", "_learnEffectExecuted", "_resultExitHandled");
        False(vm, "_hasConsumedTime"); Require(vm.Bool("_boundsInitialized"), "学习棋盘尚未就绪。");
        int phase=vm.Int("<Phase>k__BackingField"), end=vm.Int("<EndReason>k__BackingField");
        Require(phase >= 1 && phase <= 3 && end == 0, "学习局已经结束或尚未开始。");
        float maximum=cfg.Int("<comprehend_value_limit>k__BackingField"), current=vm.Float("<CurrentValue>k__BackingField"), stars=vm.Float("_epiphanyValue");
        Range(maximum, 1, 1000000); Range(current, 0, maximum); Range(stars,0,100);
        float duration=vm.Float("_gameDurationSeconds"), elapsed=vm.Float("_elapsedSeconds"), demon=vm.Float("<DemonValue>k__BackingField");
        Range(duration,0.01f,1000000); Range(elapsed,0,duration); Range(demon,0,100);
        Require(elapsed < duration && demon < 100, "本局时间已到或心魔已满，请等待游戏处理。");
        var id=ActivePanels.Identity(panel, vm, cfg, panel.Long("_itemUid"), panel.Int("_targetType"), panel.Int("_targetId"), panel.Int("_targetLevel"), panel.Int("_roundInitialValue"));
        var rows = new List<MiniGameStatus> {
            Scalar("learning.value", "功法领悟进度", vm, "<CurrentValue>k__BackingField",current,0,maximum,false,id),
            Scalar("learning.epiphany", "星星 / 顿悟蓄能（%）", vm,"_epiphanyValue",stars,0,100,false,id)
        };
        rows.Add(current >= maximum ? Disabled("learning.complete", "一键完成当前学习局", "领悟进度已达到目标，请等待游戏正常结算。") :
            Action("learning.complete", "一键完成当前学习局", id, () => {
                vm.SetFloat("<CurrentValue>k__BackingField",maximum);
                Require(vm.Float("<CurrentValue>k__BackingField") == maximum,"领悟进度读回不同。");
            }, "仅填满领悟进度；不改顿悟蓄能，游戏按原有流程结算。"));
        return rows;
    }

    private static List<MiniGameStatus> ReadSpeed()
    {
        Player(); var cls=Il2CppApi.FindClass("Game","GameTimeScaleController");
        var get=cls.FindMethod("get_BaseScale",Il2CppKind.R4); var set=cls.FindMethod("SetBaseScale",Il2CppKind.Void,Il2CppKind.R4);
        float current=get.Invoke(default).AsFloat(); Range(current,0,100);
        return new() { new MiniGameStatus { Key="speed",Title="游戏基础速度",Value=current,Minimum=0.5f,Maximum=2,MaximumChange=2,
            CanExecute=current >= 0.5f && current <= 2, Reason=current <0.5f || current>2 ? "当前基础速度不在支持范围，未提供修改。" : "",
            RoundIdentity=P(Player())+":"+current.ToString("R",CultureInfo.InvariantCulture),Detail="设置 0.5～2 倍；原生暂停覆盖不变，输入 1 恢复。",
            Write=v=>{set.Invoke(default,Il2CppArg.Float(v!.Value));Require(get.Invoke(default).AsFloat()==v.Value,"速度读回不同。");} } };
    }

    private static List<MiniGameStatus> ReadDual()
    {
        var panel=ActivePanels.Current(DualNs+"DualCultivatePanel"); var vm=Typed(panel.Object("m_Game"),DualNs+"DualCultivateGameViewModel");
        var cfg=Typed(vm.Object("m_Config"),DualNs+"DualCultivateGameConfig");
        int npc=panel.Int("m_NpcId"), configId=panel.Int("m_DualCultivateId");
        Require(npc>0 && configId>0 && vm.Int("m_NpcId")==npc && vm.Int("m_DualCultivateId")==configId,"双修角色或配置不一致。");
        False(panel,"m_SettlementStarted","m_ResultCallbackInvoked");
        Require(vm.Int("m_Phase")==1 && vm.Bool("m_IsPresentationReady"),"请开始本局双修，并等待演出就绪。");
        Present(vm,"m_Completed"); // Optional m_ActionOnGameEnd is deliberately not required.
        var slots=vm.Object("<Slots>k__BackingField").Object("items").ListObjects(3);
        Require(slots.Count==3 && slots.All(s=>s.Class.FullName==DualNs+"DualCultivateSlotViewModel" && s.Object("m_Owner").Pointer==vm.Pointer),"双修引导槽不属于当前局。");
        int required=cfg.Int("RequiredResonance"), limit=cfg.Int("TimeLimitSec"); float remaining=vm.Float("m_TimeRemaining");
        Range(required,1,1000000);Range(limit,1,86400);Range(remaining,0.001f,limit);Range(vm.Float("m_Resonance"),0,1000000);
        var method=vm.Class.FindMethod("Complete",Il2CppKind.Void,Il2CppKind.Boolean);
        var id=ActivePanels.Identity(panel,vm,cfg,npc,configId,vm.Object("m_Completed"),panel.Object("m_ActionOnGameEnd"));
        return new() { Action("dual","立即完成当前双修",id,()=>{
            method.Invoke(vm,Il2CppArg.Bool(true));
            Require(panel.Object("m_Game").Pointer==vm.Pointer && vm.Int("m_Phase")==2 && panel.Bool("m_SettlementStarted") && panel.Bool("m_PendingResultIsWin"),"双修正常结算尚未确认。");
        },"必须先在游戏里开始本局；保留游戏的消耗、奖励和结算。") };
    }

    private static List<MiniGameStatus> ReadAlchemy()
    {
        StablePill(); var panel=ActivePanels.Current(PillNs+"UPFRefiningPillsQtePanel"); var context=Typed(panel.Object("_context"),"Game.CondenseContext");
        // Newer builds open the QTE in a "waiting for spirit ignition" phase (_awaitingIgnition) before
        // _running becomes true; the player must ignite normally, the mod never ignites on their behalf.
        Require(!panel.Bool("_awaitingIgnition"),"请先在游戏内正常注入灵力点火，再使用炼丹辅助。");
        Require(panel.Bool("_running"),"当前炼丹火候局尚未开始。");
        False(panel,"_qteResultEmitted","_fireResultDeferred","_abortConfirmPending","_cinematicPending");False(context,"HerbsRefunded");
        Require(context.Object("PendingHerbCosts").IsNull || context.Bool("_pendingCostsCommitted"),"材料尚未完成正常扣除。");
        Present(panel,"OnQteFinished"); Typed(context.Object("Recipe"),"Game.RefiningPillsRecipeCardModel");
        string operation=context.Text("OperationId");Require(!string.IsNullOrWhiteSpace(operation) && operation.Length<=80,"炼丹事务编号无效。");
        int maximum=Table("Constants").Object("_data").Int("<ALCHEMY_QTE_PROGRESS_MAX>k__BackingField");
        Require(maximum==1000,"炼丹火候配置与已审核范围不同。");
        float fan=panel.Float("_fanThreshold"),xian=panel.Float("_xianThreshold"),shen=panel.Float("_shenThreshold"),remaining=panel.Float("_totalRemainSec");
        Range(panel.Float("_progressPct"),0,maximum);Range(fan,0,xian);Range(xian,fan,shen);Range(shen,0.001f,maximum);
        Range(remaining,0.001f,3600);Range(panel.Float("_stageRemainSec"),0.001f,remaining+1);Range(panel.Float("_score"),0,100000000);
        var stages=panel.Object("_stages"); int count=stages.Int("_size"),stage=panel.Int("_curStageIdx");
        Require(count>0 && count<=32 && stage>=0 && stage<count,"炼丹阶段与配置不一致。");
        var finish=panel.Class.FindMethod("FinishQte",Il2CppKind.Void); var id=ActivePanels.Identity(panel,context,context.Object("Recipe"),operation,panel.Object("OnQteFinished"));
        return new(){Action("alchemy","一键最高火候品阶",id,()=>{
            panel.SetFloat("_progressPct",maximum);finish.Invoke(panel);
            Require(panel.Object("_context").Pointer==context.Pointer && panel.Float("_progressPct")==maximum && !panel.Bool("_running") &&
                (panel.Bool("_qteResultEmitted") || panel.Bool("_fireResultDeferred")),"炼丹结算状态未确认。");
        },"正常消耗材料，成丹、数量和丹毒仍由游戏处理。")};
    }

    private static readonly string[] TalentNames={"灵视扩界","高阶引效","炸炉止损","探索省材","批量省材","聚灵增速","灵韵增次"};
    private static readonly int[][] TalentLevels={new[]{1,5,10,16,21},new[]{3,8,14,20,25},new[]{1,6,13,19,23},new[]{3,8,14,20,25},new[]{4,10,15,20,25},new[]{2,6,11,18,23},new[]{4,10,15,20,25}};
    private static readonly int[][] TalentValues={new[]{10,20,30,40,50},new[]{1,2,3,4,5},new[]{55,60,70,80,90},new[]{5,10,15,20,25},new[]{95,90,85,80,75},new[]{5,10,15,20,25},new[]{1,2,3,4,5}};
    private static readonly int[][] TalentCosts={new[]{200,500,1000,2000,4000},new[]{300,600,1200,2500,5000},new[]{200,500,1000,2000,4000},new[]{300,600,1200,2500,5000},new[]{300,600,1200,2500,5000},new[]{200,500,1000,2000,4000},new[]{300,600,1200,2500,5000}};
    private static List<MiniGameStatus> ReadPillTalents()
    {
        StablePill();ActivePanels.RequireClosed(PillNs+"UPFRefiningPillsTalentPanel",PillNs+"UPFRefiningPillsExplorePanel",PillNs+"UPFRefiningPillsQtePanel");
        var player=Player();var model=Typed(player.Object("refiningPills"),"Game.Model.Player.Components.RefiningPillsModel");
        int level=model.Int("<Level>k__BackingField");Range(level,1,25);
        var dictionary=model.Object("<TalentRanks>k__BackingField");
        var ranks=dictionary.IsNull ? new Dictionary<int,int>() : dictionary.ListIntValues(64);
        Require(ranks.All(kv=>kv.Key>=1000001 && kv.Key<=1000007 && kv.Value>=1 && kv.Value<=5),"炼丹天赋存档范围不符。");
        var configs=Table("PillTalent").Object("_dataList").ListObjects(16);
        Require(configs.Count==7,"炼丹天赋配置不是已审核的七项。");
        var method=model.Class.FindMethod("SetTalentRank",Il2CppKind.Void,Il2CppKind.I4,Il2CppKind.I4);
        var output=new List<MiniGameStatus>();
        for(int index=0;index<7;index++)
        {
            int id=1000001+index;var cfg=configs.Single(c=>c.Int("<id>k__BackingField")==id);
            var levels=cfg.Object("<levels>k__BackingField").ListObjects(8);
            Require(levels.Count==5 && levels.All(r=>r.Class.FullName=="LubanDatas.TalentLevel") &&
                levels.Select(r=>r.Int("<required_level>k__BackingField")).SequenceEqual(TalentLevels[index]) &&
                levels.Select(r=>r.Int("<rank>k__BackingField")).SequenceEqual(new[]{1,2,3,4,5}) &&
                levels.Select(r=>r.Int("<value>k__BackingField")).SequenceEqual(TalentValues[index]) &&
                levels.Select(r=>r.Int("<cost>k__BackingField")).SequenceEqual(TalentCosts[index]),"炼丹天赋等级、费用或效果配置已变化。");
            int cap=TalentLevels[index].Count(x=>x<=level),current=ranks.TryGetValue(id,out var rank)?rank:0;
            output.Add(new MiniGameStatus{Key="pilltalent."+id,Title=TalentNames[index],Value=current,Minimum=0,Maximum=cap,IntegerOnly=true,
                CanExecute=current<=cap,Reason=current>cap?"当前天赋超过本炼丹等级允许值，暂不修改。":"",RoundIdentity=P(player)+":"+P(model)+":"+level+":"+id+":"+current,
                Detail="当前炼丹等级 "+level+"；设为 0 移除此天赋。",Write=v=>{
                    method.Invoke(model,Il2CppArg.Int(id),Il2CppArg.Int((int)v!.Value));
                    var after=model.Object("<TalentRanks>k__BackingField").ListIntValues(64); var expected=new Dictionary<int,int>(ranks);
                    if(v.Value==0)expected.Remove(id);else expected[id]=(int)v.Value;
                    Require(after.Count==expected.Count && expected.All(kv=>after.TryGetValue(kv.Key,out int result)&&result==kv.Value),"炼丹天赋读回与预期不同。");
                }});
        }
        return output;
    }

    private static List<MiniGameStatus> ReadCraftTalent()
    {
        StableOrdinary(); ActivePanels.RequireClosed(CraftNs+"UPFAlchemyPanel",CraftNs+"UPFAlchemyTalentPanel","Game.AlchemyTalentPanel");
        var player=Player();var model=Typed(player.Object("alchemy"),"Game.Model.Player.Components.AlchemyModel");
        var owner=model.Object("<entity>k__BackingField");Require(owner.IsNull || owner.Pointer==player.Pointer,"炼器组件属于其它角色。");
        Require(model.Int("<TalentStateVersion>k__BackingField")==1,"请先打开并关闭游戏中的炼器天赋页，使存档初始化。");
        Present(model,"<UnlockedTalentIds>k__BackingField","<LearnedTalentIds>k__BackingField");
        int current=model.Int("<TalentPoints>k__BackingField");Range(current,0,1000);
        return new(){Scalar("crafttalent","炼器天赋点",model,"<TalentPoints>k__BackingField",current,0,1000,true,P(player)+":"+P(model))};
    }

    public sealed record MeridianCell(int Col, int Row, int Role, int Kind, int Shape, int Variant, bool Hidden, bool Generated, int SolutionShape, int SolutionVariant);
    private static readonly int[] Variants={3,6,6,2,6,1};
    private static readonly int[][] Ports={new[]{0,3},new[]{0,1},new[]{0,2},new[]{0,2,4},new[]{0,1,2},new[]{0,1,2,3,4,5}};
    public static int ValidateRestoredBoard(IReadOnlyList<MeridianCell> cells, int cols, int rows, int startCol, int startRow, int endCol, int endRow)
    {
        Require(cols>=1 && rows>=1 && cols<=64 && rows<=64 && cols*rows<=1024 && cells.Count==cols*rows,"疏经棋盘大小或格子数量不符。");
        var map=new Dictionary<(int,int),MeridianCell>(); int changed=0;
        foreach(var c in cells)
        {
            Require(c.Col>=0 && c.Col<cols && c.Row>=0 && c.Row<rows && map.TryAdd((c.Col,c.Row),c),"疏经格子坐标重复或越界。");
            Require(c.Role>=0 && c.Role<=2 && c.Kind>=0 && c.Kind<=3 && c.Shape>=0 && c.Shape<6 && c.SolutionShape>=0 && c.SolutionShape<6,"疏经形状或状态不符。");
            Require(c.Variant>=0 && c.Variant<Variants[c.Shape] && c.SolutionVariant>=0 && c.SolutionVariant<Variants[c.SolutionShape],"疏经方向不符。");
            if(c.Generated && (c.Hidden || c.Kind!=0 || c.Shape!=c.SolutionShape || c.Variant!=c.SolutionVariant))changed++;
        }
        Require(cells.Count(c=>c.Role==1)==1 && cells.Count(c=>c.Role==2)==1 &&
            map.TryGetValue((startCol,startRow),out var start) && start.Role==1 && map.TryGetValue((endCol,endRow),out var end) && end.Role==2,"疏经起止点与配置不同。");
        var seen=new HashSet<(int,int)>();var pending=new Queue<(int,int)>();seen.Add((startCol,startRow));pending.Enqueue((startCol,startRow));
        bool Accessible(MeridianCell c)=>c.Generated || (!c.Hidden && c.Kind!=3);
        IEnumerable<int> CellPorts(MeridianCell c)=>Ports[c.Generated?c.SolutionShape:c.Shape].Select(d=>(d+(c.Generated?c.SolutionVariant:c.Variant))%6);
        while(pending.Count>0)
        {
            var here=pending.Dequeue();var c=map[here];if(!Accessible(c))continue; int odd=c.Row&1;
            var neighbors=new[]{(c.Col+1,c.Row),(c.Col+odd,c.Row+1),(c.Col-1+odd,c.Row+1),(c.Col-1,c.Row),(c.Col-1+odd,c.Row-1),(c.Col+odd,c.Row-1)};
            foreach(int d in CellPorts(c))if(map.TryGetValue(neighbors[d],out var next) && Accessible(next) && CellPorts(next).Contains((d+3)%6) && seen.Add(neighbors[d])) pending.Enqueue(neighbors[d]);
        }
        Require(seen.Contains((endCol,endRow)),"本局生成路线不能完整连通，未调用游戏。");
        Require(changed>0,"原始通路已对齐，请等待游戏判定，不重复调用。");
        return changed;
    }

    private static List<MiniGameStatus> ReadMeridian()
    {
        var panel=ActivePanels.Current(MedNs+"MedGamePanel",false); var vm=Typed(panel.Object("_game"),MedNs+"MedGameViewModel");
        Require(panel.Bool("_boardLoaded") && vm.Bool("_boardLayoutReady"),"疏经棋盘尚未完成加载。");
        False(panel,"_boardLoading","_settlementStarted","_settlementCompletionDelegated");False(vm,"_finished","_hasWon","_pendingTransform","_revealAnimating");
        Require(vm.Int("<FailureReason>k__BackingField")==0,"本局已判定失败。");
        var cfg=Typed(vm.Object("_config"),MedNs+"MedGameConfig");
        int cols=cfg.Int("Cols"),rows=cfg.Int("Rows"),startCol=cfg.Int("StartCol"),startRow=cfg.Int("StartRow"),endCol=cfg.Int("EndCol"),endRow=cfg.Int("EndRow");
        Require(cols>=1 && rows>=1 && cols<=64 && rows<=64 && cols*rows<=1024,"疏经棋盘尺寸异常。");
        var objects=vm.Object("<Cells>k__BackingField").Object("items").ListObjects(1024);
        Require(objects.Count==cols*rows && objects.Select(P).Distinct().Count()==objects.Count,"疏经格子数量或身份异常。");
        var cells=new List<MeridianCell>();
        foreach(var obj in objects)
        {
            Typed(obj,MedNs+"MedCellViewModel");Require(obj.Object("_owner").Pointer==vm.Pointer,"疏经格子属于其它局。");
            Range(obj.Int("_rotateCount"),0,1000000);
            cells.Add(new(obj.Int("_col"),obj.Int("_row"),obj.Int("<Role>k__BackingField"),obj.Int("_kind"),obj.Int("_shape"),obj.Int("_variant"),obj.Bool("_hidden"),obj.Bool("_isGeneratedPath"),obj.Int("_solutionShape"),obj.Int("_solutionVariant")));
        }
        // The stable identity omits ticking time; execution performs all readiness checks afresh.
        var id=ActivePanels.Identity(panel,vm,cfg,vm.Int("_seed"),string.Join(",",objects.Select(P)));
        bool paused=vm.Bool("_paused"),confirm=panel.Bool("_exitConfirmOpen");
        var result=new List<MiniGameStatus>();
        string editReason="资源编辑需要在游戏点退出，停在退出确认框；完成后取消退出。";
        int timeLimit=cfg.Int("TimeLimit"),rotationLimit=cfg.Int("RotationLimit"),bonus=vm.Int("_bonusNeedleGained"),passive=vm.Int("_passiveNeedleBonus");
        Range(bonus,0,1000000);Range(passive,0,1000000);
        Require(timeLimit>=-1 && timeLimit!=0 && timeLimit<=1000000 && rotationLimit>=-1 && rotationLimit!=0 && rotationLimit<=1000000,"疏经资源配置不符。");
        if(paused && confirm && vm.Object("_timerCts").IsNull)
        {
            if(timeLimit>0)result.Add(Scalar("meridian.time","疏经剩余时间（秒）",vm,"_timeRemaining",vm.Float("_timeRemaining"),0.01f,Math.Min(timeLimit,3600),false,id));
            if(rotationLimit>0 && (long)rotationLimit+bonus+passive<=1000000) result.Add(Scalar("meridian.needles","疏经已用针数",vm,"_needleUsed",vm.Int("_needleUsed"),0,rotationLimit+bonus+passive,true,id));
            result.Add(Scalar("meridian.transform","疏经剩余变换次数",vm,"_transformLeft",vm.Int("_transformLeft"),0,999,true,id));
            result.Add(Scalar("meridian.reveal","疏经剩余揭示次数",vm,"_revealLeft",vm.Int("_revealLeft"),0,999,true,id));
        }
        else result.Add(Disabled("meridian.resources","疏经局内资源",editReason));
        try
        {
            Require(!paused && !confirm && ActivePanels.IsActionable(panel),"先取消退出确认，再使用一键疏通。");
            Present(vm,"_completed");Absent(vm,"_revealAnimationCts","_bonusFlashCts","_boardShakeCts","_winPathAnimationCts");
            int changed=ValidateRestoredBoard(cells,cols,rows,startCol,startRow,endCol,endRow);
            var method=vm.Class.FindMethod("RevealSolutionPathForEditor",Il2CppKind.Boolean);
            string fingerprint=string.Join(";",cells.Select(c=>c.ToString()));
            result.Add(Action("meridian.solve","一键疏通当前局",id+":"+fingerprint,()=>{
                Require(method.Invoke(vm).AsBool(),"游戏未确认恢复原始通路。");
                Require(vm.Bool("_finished") && vm.Bool("_hasWon") && vm.Int("<FailureReason>k__BackingField")==0,"疏经成功状态未确认。");
            },"恢复本局原始通路（"+changed+" 格）；不扣用针、变换或揭示次数。"));
        }
        catch(Exception e){result.Add(Disabled("meridian.solve","一键疏通当前局",e.Message));}
        return result;
    }
    private static void CraftReady(Il2CppObject panel, Il2CppObject logic, Il2CppObject receipt, Il2CppObject player)
    {
        Require(ActivePanels.IsActionable(panel),"炼器界面当前不可交互。");
        False(panel,"_alchemySessionTerminated","_hasPendingSession","_preactivatedForPrewarm","m_AlchemySettlementStarted","_isPlayingFlyInAnimation");
        Require(panel.Bool("_sessionInteractionEnabled"),"炼器棋盘尚未开放操作。");
        Absent(panel,"_pendingSessionCoroutine","_prewarmCoroutine");
        Require(panel.Object("_logic").Pointer==logic.Pointer && panel.Object("_sessionCostReceipt").Pointer==receipt.Pointer,"炼器局次对象改变。");
        var pending=panel.Object("_pendingSettlement");Require(!pending.IsNull,"缺少炼器落子结算对象。");
        Require(pending.Object("ClearedCells").Int("_size")==0 && pending.Object("AddedCells").Int("_size")==0 &&
            pending.Int("ScoreBefore")==-1 && pending.Int("ScoreAfter")==-1,"请等待当前炼器落子动画与分数结算结束。");
        Range(pending.Int("ElementType"),0,5);
        Require(receipt.Bool("_launchCommitted") && !receipt.Bool("_sessionCompleted"),"炼器费用凭证未提交或已完成。");
        var bag=player.Object("bag");var combat=player.Object("combat");
        Require(receipt.Object("_bag").Pointer==bag.Pointer && receipt.Object("_combat").Pointer==combat.Pointer &&
            bag.Object("<entity>k__BackingField").Pointer==player.Pointer && combat.Object("<entity>k__BackingField").Pointer==player.Pointer,"炼器费用凭证不属于当前角色。");
    }
    private static List<MiniGameStatus> ReadCrafting()
    {
        var panel=ActivePanels.Current(CraftNs+"UPFAlchemyPanel");var player=Player();
        var logic=Typed(panel.Object("_logic"),"Game.AlchemyGameLogic");var receipt=Typed(panel.Object("_sessionCostReceipt"),CraftNs+"AlchemyLaunchCostReceipt");
        CraftReady(panel,logic,receipt,player);
        var proto=Typed(logic.Object("<Prototype>k__BackingField"),"LubanDatas.data.AlchemyPrototype");
        int protoId=proto.Int("<id>k__BackingField");Require(protoId>0 && protoId==panel.Int("_selectedProtoItemId"),"炼器器胚与本局不匹配。");
        var tiers=proto.Object("<score_tiers>k__BackingField").ListObjects(32);Require(tiers.Count>0,"当前器胚没有品阶配置。");
        var tierIds=new HashSet<int>();var thresholds=new HashSet<int>();int highest=0,tier=0;
        foreach(var row in tiers)
        {
            int n=row.Int("<tier_id>k__BackingField"),min=row.Int("<score_min>k__BackingField");Range(n,1,1000000);Range(min,0,1000000);
            Require(tierIds.Add(n) && thresholds.Add(min),"器胚品阶或阈值配置重复。");if(min>=highest){highest=min;tier=n;}
        }
        Require(highest>0,"最高品阶门槛无效。");int score=logic.Int("<Score>k__BackingField");Range(score,0,1000000);int targetScore=Math.Max(score,highest);
        var energy=logic.Object("<Energy>k__BackingField");var energyBefore=energy.ListIntValues(5);
        Require(energyBefore.All(kv=>kv.Key>=1 && kv.Key<=5 && kv.Value>=0 && kv.Value<=1000000),"炼器元素能量值异常。");
        var effects=logic.Object("<Effects>k__BackingField").ListObjects(32);var configs=proto.Object("<effects>k__BackingField").ListObjects(32);
        Require(effects.Count==configs.Count,"炼器词条数和器胚配置不同。");
        var expectedEnergy=new Dictionary<int,int>(energyBefore);var effectStamp=new List<string>();
        var fields=new[]{"effect_type","effect_id","element_type","required_energy","sort"};
        for(int i=0;i<effects.Count;i++)
        {
            var effect=Typed(effects[i],"Game.AlchemyEffectState");var cfg=Typed(effect.Object("Config"),"LubanDatas.AlchemyEffect");
            foreach(var field in fields)Require(cfg.Int("<"+field+">k__BackingField")==configs[i].Int("<"+field+">k__BackingField"),"当前词条与器胚配置不一致。");
            Require(cfg.Int("<effect_type>k__BackingField")==2,"本器胚含尚未审核的词条类型。");
            int element=cfg.Int("<element_type>k__BackingField"),required=cfg.Int("<required_energy>k__BackingField");Range(element,1,5);Range(required,0,1000000);Range(cfg.Int("<effect_id>k__BackingField"),1,1000000);
            Require(expectedEnergy.ContainsKey(element),"本局没有词条所需元素；请选齐材料，不创建缺少的能量条目。");
            expectedEnergy[element]=Math.Max(expectedEnergy[element],required);
            float affix=effect.Float("AffixValue");Require(float.IsFinite(affix),"炼器词条当前数值异常。");
            effectStamp.Add(P(effect)+":"+P(cfg)+":"+effect.Bool("IsActivated")+":"+effect.Int("AffixConfigId")+":"+affix.ToString("R",CultureInfo.InvariantCulture));
        }
        var activate=logic.Class.FindMethod("CheckEffectActivation",Il2CppKind.Void,Il2CppKind.Boolean);
        var complete=panel.Class.FindMethod("OnBtnComplete",Il2CppKind.Void);var bonusMethod=logic.Class.FindMethod("GetBonusRatio",Il2CppKind.R4);
        float bonus=bonusMethod.Invoke(logic).AsFloat();Range(bonus,0,10);Require(targetScore*(1.0+bonus)<=100000000,"炼器加成后分数超出范围。");
        var setEnergy=energy.Class.FindMethod("set_Item",Il2CppKind.Void,Il2CppKind.I4,Il2CppKind.I4);
        string id=ActivePanels.Identity(panel,player,logic,receipt,proto,protoId,panel.Int("_prewarmGeneration"),panel.Long("_reforgeTargetUid"),score,
            string.Join(";",energyBefore.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value)),string.Join(";",effectStamp));
        return new(){Action("crafting","最高品阶并激活全部词条",id,()=>{
            foreach(var pair in expectedEnergy)if(pair.Value!=energyBefore[pair.Key])setEnergy.Invoke(energy,Il2CppArg.Int(pair.Key),Il2CppArg.Int(pair.Value));
            if(score!=targetScore)logic.SetInt("<Score>k__BackingField",targetScore);
            activate.Invoke(logic,Il2CppArg.Bool(true));
            Require(Player().Pointer==player.Pointer && ActivePanels.Current(CraftNs+"UPFAlchemyPanel").Pointer==panel.Pointer,"词条回调期间切换了角色或面板。");
            CraftReady(panel,logic,receipt,player);
            Require(logic.Object("<Prototype>k__BackingField").Pointer==proto.Pointer && logic.Int("<Score>k__BackingField")==targetScore,"词条回调改变了器胚或分数。");
            var afterEnergy=energy.ListIntValues(5);Require(afterEnergy.Count==expectedEnergy.Count && expectedEnergy.All(kv=>afterEnergy.TryGetValue(kv.Key,out int value)&&value==kv.Value),"元素能量读回不同。");
            var afterEffects=logic.Object("<Effects>k__BackingField").ListObjects(32);
            Require(afterEffects.Select(P).SequenceEqual(effects.Select(P)) && effects.All(e=>e.Bool("IsActivated") && e.Int("AffixConfigId")>0 && float.IsFinite(e.Float("AffixValue"))),"部分词条尚未由游戏正常激活。");
            complete.Invoke(panel);
            Require(panel.Object("_logic").Pointer==logic.Pointer && panel.Object("_sessionCostReceipt").Pointer==receipt.Pointer && panel.Bool("m_AlchemySettlementStarted"),"炼器正常结算尚未确认。");
        },"最高配置品阶 "+tier+"；词条由游戏原池生成，不把随机词条数值改为最大。")};
    }

    private static List<MiniGameStatus> ReadJade()
    {
        var panel=ActivePanels.Current(JadeNs+"UPFGambleStonePanel");var vm=Typed(panel.Object("m_ViewModel"),JadeNs+"UPFGambleStonePanelViewModel");
        var stone=Typed(vm.Object("m_SelectedStone"),JadeNs+"GambleStoneInstance");var source=Typed(stone.Object("SourceItem"),"Game.Model.Components.GambleStoneBagItem");
        var record=Typed(stone.Object("SaveRecord"),"Game.Model.Player.Components.GambleStoneSaveRecord");
        var player=Player();var bag=player.Object("bag");var items=bag.Object("<Items>k__BackingField").ListObjects(4096);
        Require(bag.Object("<entity>k__BackingField").Pointer==player.Pointer && items.Count(x=>x.Pointer==source.Pointer)==1,"当前原石不属于本角色的唯一背包条目。");
        long uid=source.Long("Uid"),sid=source.Long("<StoneInstanceId>k__BackingField");int itemId=stone.Int("ItemId"),seed=stone.Int("Seed");
        Require(uid>0 && sid>0 && source.Int("Count")>0 && !source.Bool("IsEquipped") && items.Where(x=>!x.IsNull).Count(x=>x.Long("Uid")==uid)==1,"原石背包身份或数量异常。");
        Require(record.Long("<InstanceId>k__BackingField")==sid && record.Int("<SourceItemId>k__BackingField")==itemId && source.Int("ItemId")==itemId && record.Int("<Seed>k__BackingField")==seed,"原石与持久化记录不匹配。");
        Require(stone.Bool("DetailsRestored") && panel.Bool("m_ViewBound") && vm.Bool("m_CanScratch"),"原石细节尚未加载或当前无法刮擦。");
        False(record,"<GenerationPending>k__BackingField","<Exchanged>k__BackingField");False(stone,"Exchanged");
        False(vm,"m_ExchangeChoiceVisible","m_ExchangeResultVisible","m_ScratchSessionActive","m_ScratchDirty","m_HasPendingScratchSettlement");
        Present(stone,"Template","Flesh");float ratio=stone.Float("RevealRatio");Range(ratio,0,1);Require(ratio<1,"原石已经全部揭示；兑换仍受游戏估值和原石类型限制。");
        Range(stone.Int("CurrentValue"),0,int.MaxValue);Range(record.Float("<RevealRatio>k__BackingField"),0,1);
        var features=new List<Il2CppObject>();var immutable=new List<string>();
        foreach(var name in new[]{"Blooms","Cracks"})
        {
            var list=stone.Object(name).ListObjects(64);
            foreach(var f in list){Present(f,"<Config>k__BackingField");f.Bool("<Seen>k__BackingField");features.Add(f);immutable.Add(name+":"+P(f)+":"+P(f.Object("<Config>k__BackingField")));}
        }
        var reveal=vm.Class.FindMethod("RevealAll",Il2CppKind.Void);
        string identity=ActivePanels.Identity(panel,player,vm,stone,source,record,sid,uid,itemId,seed,vm.Int("m_StoneSelectionVersion"),ratio,stone.Int("CurrentValue"));
        var flesh=stone.Object("Flesh");var template=stone.Object("Template");
        return new(){Action("jade","全部揭示当前原石",identity,()=>{
            reveal.Invoke(vm);
            Require(Player().Pointer==player.Pointer && panel.Object("m_ViewModel").Pointer==vm.Pointer && vm.Object("m_SelectedStone").Pointer==stone.Pointer &&
                stone.Object("SourceItem").Pointer==source.Pointer && stone.Object("SaveRecord").Pointer==record.Pointer,"刮玉期间原石或角色改变。");
            Require(stone.Object("Flesh").Pointer==flesh.Pointer && stone.Object("Template").Pointer==template.Pointer && features.All(f=>f.Bool("<Seen>k__BackingField")),"原石品质或特征揭示未核对完成。");
            var afterFeatures=new[]{"Blooms","Cracks"}.SelectMany(name=>stone.Object(name).ListObjects(64).Select(f=>name+":"+P(f)+":"+P(f.Object("<Config>k__BackingField"))));
            Require(immutable.SequenceEqual(afterFeatures),"刮玉揭示期间原石花色或裂纹配置改变。");
            Require(stone.Float("RevealRatio")==1 && record.Float("<RevealRatio>k__BackingField")==1 && stone.Int("CurrentValue")==record.Int("<CurrentValue>k__BackingField"),"原石完整揭示或保存记录未确认。");
        },"保留天然品质、花色、裂纹和估值；不自动兑换，也不保证达到兑换门槛。")};
    }
    private static byte[] ValueField(Il2CppObject owner,string name,string fullName,int size)
    {
        var field=owner.Class.Field(name);var type=Il2CppApi.Native.il2cpp_field_get_type(field);
        var cls=new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(type));
        Require(cls.FullName==fullName && cls.IsValueType && Il2CppApi.ValueSize(type)==size,"未审核的局内值类型："+name);
        IntPtr memory=Marshal.AllocHGlobal(size);
        try{Il2CppApi.Native.il2cpp_field_get_value(owner.Pointer,field,memory);var bytes=new byte[size];Marshal.Copy(memory,bytes,0,size);return bytes;}
        finally{Marshal.FreeHGlobal(memory);}
    }
    private static void ValueLayout(string fullName, string fieldName, int offset, Il2CppKind kind)
    {
        int dot=fullName.LastIndexOf('.');var cls=Il2CppApi.FindClass(dot<0?"":fullName[..dot],dot<0?fullName:fullName[(dot+1)..]);
        var field=cls.Field(fieldName);
        Require((int)Il2CppApi.Native.il2cpp_field_get_offset(field)-Il2CppApi.ObjectHeader==offset &&
            Il2CppApi.Kind(Il2CppApi.Native.il2cpp_field_get_type(field))==kind,"值类型字段布局已变化："+fullName+"."+fieldName);
    }
    private static byte[] ArrayBytes(Il2CppObject array,int stride,int maximum,string? elementName=null)
    {
        Require(!array.IsNull && array.Class.FullName.EndsWith("[]",StringComparison.Ordinal),"局内集合不是数组。");
        var element=new Il2CppClass(Il2CppApi.Native.il2cpp_class_get_element_class(array.Class.Pointer));
        Require((elementName==null || element.FullName==elementName) && Il2CppApi.Native.il2cpp_array_element_size(array.Class.Pointer)==stride,"局内数组元素类型或长度不同。");
        int count=checked((int)Il2CppApi.Native.il2cpp_array_length(array.Pointer));Require(count>=0 && count<=maximum,"局内数组过长。");
        var bytes=new byte[checked(count*stride)];Marshal.Copy(IntPtr.Add(array.Pointer,Il2CppApi.ArrayHeader),bytes,0,bytes.Length);return bytes;
    }
    private static Il2CppObject[] ArrayObjects(Il2CppObject array,int max)
    {
        var element=new Il2CppClass(Il2CppApi.Native.il2cpp_class_get_element_class(array.Class.Pointer));Require(!element.IsValueType,"局内数组元素不是对象引用。");
        var bytes=ArrayBytes(array,IntPtr.Size,max);var objects=new Il2CppObject[bytes.Length/IntPtr.Size];
        for(int i=0;i<objects.Length;i++)objects[i]=new(new IntPtr(BitConverter.ToInt64(bytes,i*IntPtr.Size)));return objects;
    }
    private static string NpcMembership(Il2CppObject world,Il2CppObject npc)
    {
        var dict=Typed(world.Object("<NpcModels>k__BackingField"),"System.Collections.Concurrent.ConcurrentDictionary`2");
        var tables=dict.Object("_tables");var buckets=tables.Object("_buckets");var locks=tables.Object("_locks");var counts=tables.Object("_countPerLock");
        var heads=ArrayObjects(buckets,16384);var lockRefs=ArrayObjects(locks,4096);var countBytes=ArrayBytes(counts,4,4096,"System.Int32");
        Require(heads.Length>0 && lockRefs.Length>0 && lockRefs.Length<=heads.Length && countBytes.Length==lockRefs.Length*4,"NPC集合容量异常。");
        var totals=new int[lockRefs.Length];for(int i=0;i<totals.Length;i++){totals[i]=BitConverter.ToInt32(countBytes,i*4);Range(totals[i],0,4096);}
        Require(totals.Sum()<=4096,"NPC集合条目过多。");
        ValueLayout("SimpleSave.EntityID","Id",0,Il2CppKind.String);
        var seen=new HashSet<IntPtr>();var keys=new HashSet<string>();var observed=new int[totals.Length];int found=0;string identity="";
        var anchors=new List<(Il2CppObject Node,IntPtr Key,IntPtr Value,IntPtr Next,int Hash)>();
        for(int bucket=0;bucket<heads.Length;bucket++)
        {
            var node=heads[bucket];
            while(!node.IsNull)
            {
                Require(seen.Count<4096 && seen.Add(node.Pointer),"NPC集合包含循环或重复节点。");
                int hash=node.Int("_hashcode");Require((hash&int.MaxValue)%heads.Length==bucket,"NPC散列桶归属异常。");
                var keyRaw=ValueField(node,"_key","SimpleSave.EntityID",IntPtr.Size);
                var key=new Il2CppObject(new IntPtr(BitConverter.ToInt64(keyRaw,0))).AsString();Require(key.Length>0 && key.Length<=128 && keys.Add(key),"NPC逻辑编号不唯一。");
                var value=node.Object("_value");Require(!value.IsNull,"NPC集合中存在空角色.");if(value.Pointer==npc.Pointer){found++;identity=P(dict)+":"+P(node)+":"+key;}
                var next=node.Object("_next");anchors.Add((node,new IntPtr(BitConverter.ToInt64(keyRaw,0)),value.Pointer,next.Pointer,hash));
                observed[bucket%totals.Length]++;node=next;
            }
        }
        Require(found==1 && observed.SequenceEqual(totals) && dict.Object("_tables").Pointer==tables.Pointer &&
            tables.Object("_buckets").Pointer==buckets.Pointer && tables.Object("_locks").Pointer==locks.Pointer && tables.Object("_countPerLock").Pointer==counts.Pointer &&
            countBytes.SequenceEqual(ArrayBytes(counts,4,4096,"System.Int32")) &&
            heads.Select(P).SequenceEqual(ArrayObjects(buckets,16384).Select(P)),"NPC世界成员在读取期间变化。");
        foreach(var a in anchors)Require(a.Node.Object("_next").Pointer==a.Next && a.Node.Object("_value").Pointer==a.Value && a.Node.Int("_hashcode")==a.Hash &&
            new IntPtr(BitConverter.ToInt64(ValueField(a.Node,"_key","SimpleSave.EntityID",IntPtr.Size),0))==a.Key,"NPC集合节点在读取期间变化。");
        return identity;
    }
    private static Il2CppObject DelegateTarget(Il2CppObject callback,Il2CppMethod? expected=null)
    {
        Require(!callback.IsNull && callback.Object("delegates").IsNull,"说服回调为空或不是单一委托。");
        if(expected!=null)Require(callback.PointerField("method")==expected.Pointer,"说服回调方法身份不同。");
        return new Il2CppObject(callback.PointerField("method_code"));
    }
    private static void PersuasionEvent(Il2CppObject npc,Il2CppObject panel)
    {
        var callback=npc.Object("OnPersuadeEnded");Require(!callback.IsNull,"说服没有正常结束订阅。");
        var list=callback.Object("delegates");var callbacks=list.IsNull?new[]{callback}:ArrayObjects(list,16);
        var expected=panel.Class.FindMethodExact("OnPersuadeEnded",Il2CppKind.Void,"System.Boolean","System.String");int found=0;
        foreach(var item in callbacks)if(DelegateTarget(item).Pointer==panel.Pointer){DelegateTarget(item,expected);found++;}
        Require(found==1,"当前面板没有唯一的正常说服结束订阅。");
    }
    private static (Il2CppObject Closure,Il2CppObject Context,Il2CppObject Command,IntPtr CancellationSource,string Callbacks,int Sub,int Activation) PersuasionFlow(Il2CppObject panel,int npcId,int topic)
    {
        var alive=panel.Object("_isFlowAlive");var closure=DelegateTarget(alive);
        Require(!closure.IsNull && closure.Class.FullName=="<>c__DisplayClass5_0" &&
            closure.Class.DeclaringType?.Pointer==Il2CppApi.FindClass("Game","MiniGamePersuadeCommand").Pointer,"说服流程回调不是已审核的正常小游戏流程。");
        // Compiler lambda numbers (<RunAsync>b__N) shifted between game builds, so each panel callback
        // is identified by the method actually bound to its delegate: same closure instance, declared
        // on the reviewed closure class, compiler-generated RunAsync lambda, 0 parameters, expected return.
        var methods=new[]{("_isFlowAlive",Il2CppKind.Boolean),("_actionOnWin",Il2CppKind.Void),("_actionOnLose",Il2CppKind.Void),("_actionOnClose",Il2CppKind.Void)};
        var bound=new List<IntPtr>();
        foreach(var row in methods)
        {
            var callback=panel.Object(row.Item1);
            Require(DelegateTarget(callback).Pointer==closure.Pointer,"说服回调分属不同流程。");
            IntPtr method=callback.PointerField("method");
            Require(method!=IntPtr.Zero && Il2CppApi.Native.il2cpp_method_get_declaring_type(method)==closure.Class.Pointer,"说服回调不属于已审核的流程闭包。");
            string name=Il2CppApi.Utf8(Il2CppApi.Native.il2cpp_method_get_name(method));
            Require(name.StartsWith("<RunAsync>b__",StringComparison.Ordinal) && Il2CppApi.Native.il2cpp_method_get_param_count(method)==0 &&
                Il2CppApi.Kind(Il2CppApi.Native.il2cpp_method_get_return_type(method))==row.Item2,"说服回调签名与已审核流程不同。");
            Require(!bound.Contains(method),"说服流程的不同回调指向同一方法，未继续。");
            bound.Add(method);
        }
        False(closure,"notified");var command=Typed(closure.Object("<>4__this"),"Game.MiniGamePersuadeCommand");
        Require(command.Int("_npcId")==npcId && command.Int("_topicId")==topic,"说服流程命令与当前角色/话题不同。");
        int? sub=command.NullableInt("_subId","System.Int32");Require(sub.HasValue && sub.Value>0,"说服互动子编号未准备完成。");
        var context=Typed(closure.Object("ctx"),"A1.Flow.ProcContext");False(context,"_endedNotified");
        ValueLayout("System.Threading.CancellationToken","_source",0,Il2CppKind.Class);
        var raw=ValueField(context,"<Ct>k__BackingField","System.Threading.CancellationToken",IntPtr.Size);
        var source=new Il2CppObject(new IntPtr(BitConverter.ToInt64(raw,0)));
        if(!source.IsNull){Typed(source,"System.Threading.CancellationTokenSource");Range(source.Int("_state"),0,1);False(source,"_disposed");}
        return (closure,context,command,source.Pointer,string.Join(",",methods.Select(row=>P(panel.Object(row.Item1)))),sub!.Value,context.Int("<ActivationId>k__BackingField"));
    }
    private static List<MiniGameStatus> ReadPersuasion()
    {
        var panel=ActivePanels.Current("Game.NpcPersuadePanel");var npc=Typed(panel.Object("_subscribedNpc"),"Game.Model.NpcModel");
        int npcId=panel.Int("_npcId"),topic=panel.Int("_topicId"),session=npc.Int("<PersuadeSessionId>k__BackingField");
        Require(npcId>0 && topic>0 && session>0 && npc.Int("<NpcCfgId>k__BackingField")==npcId,"说服角色或局次未就绪。");
        StableScene(new[]{"Game.SpaceHandlers.MainSpaceHandler","Game.SpaceHandlers.SingleSpaceHandler"},npc);
        False(panel,"_persuadeEnded","_persuadeResultNotified","_userInitiatedClose");Absent(panel,"_settlementDelayCts","_peekLoadingCo");
        False(npc,"IsProcessingPersuadeMessage","<IsProcessingChatMessage>k__BackingField","<IsSummarizingChatHistory>k__BackingField");
        Require(npc.Int("<LastPersuadeEndReason>k__BackingField")==0 && npc.Int("<CurrentPersuadeTopicId>k__BackingField")==topic,"NPC已结束或切换了当前话题。");
        var input=Typed(panel.Object("DialogueInput"),"Game.DialogueInputPanel");Require(input.PointerField("m_CachedPtr")!=IntPtr.Zero && input.Bool("m_CanSubmit"),"请等待AI回复或输入审核结束。");
        // m_SubmitAvailable only depends on input text; empty input is legal and is never submitted.
        var flow=PersuasionFlow(panel,npcId,topic);PersuasionEvent(npc,panel);
        var topicCfg=Table("NpcPersuadeTopic").Object("_dataList").ListObjects(2048).Single(c=>c.Int("<id>k__BackingField")==topic);
        Require(topicCfg.Int("<npcId>k__BackingField")==npcId,"说服话题配置属于其它角色。");
        int max=topicCfg.Int("<maxRounds>k__BackingField");Range(max,1,1000);Range(npc.Int("<PersuadeRound>k__BackingField"),0,max);
        int? delay=topicCfg.NullableInt("<autoExitDelayMs>k__BackingField","System.Int32");Require(delay.HasValue && delay.Value>=1 && delay.Value<=600000,"未找到有效的游戏原有结算倒计时。");
        var entry=Table("NpcInteractGameEntry").Object("_dataList").ListObjects(8192).Single(c=>c.Int("<npcId>k__BackingField")==npcId && c.Int("<subId>k__BackingField")==flow.Sub);
        Require(entry.Int("<interactGameType>k__BackingField")==2 && entry.Int("<interactGameParam>k__BackingField")==topic,"当前互动条目不是这个说服小游戏。");
        var player=Player();var world=Typed(npc.Object("<GameWorld>k__BackingField"),"Game.Model.GameWorldModel");Require(world.Object("<PlayerModel>k__BackingField").Pointer==player.Pointer,"说服NPC不属于当前世界。");string membership=NpcMembership(world,npc);
        var chat=Typed(npc.Object("<PersuadeChatMessages>k__BackingField"),"System.Collections.Generic.List`1");var ledger=Typed(npc.Object("_persuadeLedger"),"System.Collections.Generic.List`1");
        var endedEvent=npc.Object("OnPersuadeEnded");int processingToken=npc.Int("_persuadeProcessingToken");
        int peek=panel.Int("_peekRequestToken");var result=npc.Class.FindMethodExact("OnPersuadeResult",Il2CppKind.Void,"System.Boolean","Game.Model.PersuadeEndReason");
        string id=ActivePanels.Identity(panel,player,world,npc,npcId,topic,session,flow.Closure,flow.Context,flow.Command,flow.Sub,flow.Activation,flow.Callbacks,flow.CancellationSource,membership,processingToken,peek,chat,ledger,endedEvent);
        return new(){Action("persuasion","立即判定本局说服成功",id,()=>{
            result.Invoke(npc,Il2CppArg.Bool(true),Il2CppArg.Enum(1,"Game.Model.PersuadeEndReason"));
            Require(Player().Pointer==player.Pointer && npc.Object("<GameWorld>k__BackingField").Pointer==world.Pointer && panel.Object("_subscribedNpc").Pointer==npc.Pointer,"说服执行期间角色或世界变化。");
            Require(NpcMembership(world,npc)==membership,"说服NPC的世界成员身份变化。");PersuasionEvent(npc,panel);var afterFlow=PersuasionFlow(panel,npcId,topic);
            Require(afterFlow.Closure.Pointer==flow.Closure.Pointer && afterFlow.Context.Pointer==flow.Context.Pointer && afterFlow.Activation==flow.Activation &&
                afterFlow.Command.Pointer==flow.Command.Pointer && afterFlow.Callbacks==flow.Callbacks && afterFlow.CancellationSource==flow.CancellationSource,"说服结算流程切换。");
            False(panel,"_userInitiatedClose");Absent(panel,"_peekLoadingCo");False(npc,"IsProcessingPersuadeMessage","<IsProcessingChatMessage>k__BackingField","<IsSummarizingChatHistory>k__BackingField");
            Require(npc.Int("<PersuadeSessionId>k__BackingField")==session && npc.Int("_persuadeProcessingToken")==processingToken &&
                npc.Object("OnPersuadeEnded").Pointer==endedEvent.Pointer && npc.Object("<PersuadeChatMessages>k__BackingField").Pointer==chat.Pointer &&
                npc.Object("_persuadeLedger").Pointer==ledger.Pointer && panel.Object("DialogueInput").Pointer==input.Pointer,"说服局次或结算容器改变。");
            Require(panel.Bool("_persuadeEnded") && panel.Bool("_settlementIsWin") && !input.Bool("m_CanSubmit") &&
                npc.Int("<LastPersuadeEndReason>k__BackingField")==1 && npc.Int("<CurrentPersuadeTopicId>k__BackingField")==0 &&
                npc.Int("<PersuadeRound>k__BackingField")==0 && npc.Int("<PersuadeEmotionValue>k__BackingField")==0 &&
                panel.Int("_peekRequestToken")==unchecked(peek+1),"说服成功或正常结算状态未确认。");
        },"保留游戏原有 "+(delay!.Value/1000.0).ToString("0.#",CultureInfo.InvariantCulture)+" 秒倒计时与奖励结算。")};
    }
    public sealed record RecipePoint(int Index,int Id,int Kind,int Tier,int StringIndex,int X,int Y);
    public static IReadOnlyList<RecipePoint> IsolatedRecipes(IReadOnlyList<RecipePoint> points,float x,float y,float radius,int furnace)
    {
        Require(points.Count>=1 && points.Count<=8192 && float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(radius) && radius>0 && radius<=1000 && furnace>=1 && furnace<=5,"丹方地图参数异常。");
        Require(points.Select(p=>p.Id).Distinct().Count()==points.Count && points.Select(p=>p.Index).Distinct().Count()==points.Count &&
            points.All(p=>p.Id>0 && p.Index>=0 && p.Index<points.Count && p.X>=0 && p.X<=1000000 && p.Y>=0 && p.Y<=1000000),"丹方地图节点身份或坐标异常。");
        double Distance(double a,double b,double c,double d)=>(a-c)*(a-c)+(b-d)*(b-d);
        return points.Where(p=>p.Kind==2 && p.Tier>=1 && p.Tier<=furnace && !points.Any(q=>q.Index!=p.Index && Distance(p.X,p.Y,q.X,q.Y)<=radius*radius))
            .OrderBy(p=>Distance(p.X,p.Y,x,y)).ThenBy(p=>p.Index).ToArray();
    }
    private static void RecipeReady(Il2CppObject panel,Il2CppObject dataset,Il2CppObject move,Il2CppObject state,Il2CppObject vm)
    {
        Require(ActivePanels.IsActionable(panel),"请先关闭炼丹探索暂停或遮挡界面。");
        Require(panel.Object("_dataset").Pointer==dataset.Pointer && panel.Object("_movementController").Pointer==move.Pointer &&
            panel.Object("_exploreState").Pointer==state.Pointer && panel.Object("_vm").Pointer==vm.Pointer &&
            move.Object("_dataset").Pointer==dataset.Pointer && move.Object("_state").Pointer==state.Pointer,"炼丹探索局次引用改变。");
        False(panel,"_mapLoadPending","_spaceHoldRefine","_pointerHoldRefine","_wasInputBlockedByModal","_portalConfirmOpen","_isCoveredByFullScreenPanel","_portalAvgRunning");
        Absent(panel,"_mapLoadCoroutine","_transitionBlockHandoffCoroutine","_explodeTransitionCoroutine","_portalWarpCoroutine");
        False(move,"_holdingMove","_pendingExplosionReset","_simulationSuspended");
        Require(ValueField(move,"_phase","Game.Logic.RefiningPills.Map.RefiningPillsActionPhase",1)[0]==0,"请等待当前药材轨迹完成后寻方。");
        Require(state.Int("<ActiveRecipeId>k__BackingField")==0,"本次探索已有丹方，仅能寻找本局第一张。");
        False(state,"<HasObtainedRecipeEver>k__BackingField");False(vm,"_recipeCardIsFilled","_isExplodeTransitionVisible");
        Present(move,"CanConsumePoi","OnPositionChanged","OnPoiConsumed");Present(state,"OnPoiCollected");
    }
    private static List<MiniGameStatus> ReadRecipe()
    {
        const string ns="Game.Logic.RefiningPills.Map.";
        var panel=ActivePanels.Current(PillNs+"UPFRefiningPillsExplorePanel");var dataset=Typed(panel.Object("_dataset"),ns+"RefiningPillsMapDataset");
        var move=Typed(panel.Object("_movementController"),ns+"RefiningPillsMovementController");var state=Typed(panel.Object("_exploreState"),ns+"RefiningPillsExploreState");
        var vm=Typed(panel.Object("_vm"),PillNs+"UPFRefiningPillsExplorePanelViewModel");RecipeReady(panel,dataset,move,state,vm);var player=Player();
        ValueLayout(ns+"RefiningPillsExploreConfig","poiConsumeRadius",8,Il2CppKind.R4);
        var config=ValueField(move,"_config",ns+"RefiningPillsExploreConfig",60);float radius=BitConverter.ToSingle(config,8);
        ValueLayout("UnityEngine.Vector2","x",0,Il2CppKind.R4);ValueLayout("UnityEngine.Vector2","y",4,Il2CppKind.R4);
        var position=ValueField(move,"_currentPixel","UnityEngine.Vector2",8);float x=BitConverter.ToSingle(position,0),y=BitConverter.ToSingle(position,4);
        var list=Typed(dataset.Object("<Pois>k__BackingField"),ns+"RefiningPillsPoiList");var array=list.Object("<All>k__BackingField");
        var poiType=ns+"RefiningPillsPoi";
        foreach(var field in new[]{("Id",0), ("RecipeIdIndex",12), ("X",16), ("Y",20)})ValueLayout(poiType,field.Item1,field.Item2,Il2CppKind.I4);
        ValueLayout(poiType,"Type",4,Il2CppKind.ValueType);ValueLayout(poiType,"Tier",6,Il2CppKind.U1);
        var raw=ArrayBytes(array,36,8192,poiType);var points=new List<RecipePoint>();
        for(int i=0;i<raw.Length/36;i++){int off=i*36;points.Add(new(i,BitConverter.ToInt32(raw,off),raw[off+4],raw[off+6],BitConverter.ToInt32(raw,off+12),BitConverter.ToInt32(raw,off+16),BitConverter.ToInt32(raw,off+20)));}
        int furnace=panel.Int("_furnaceLevel");var candidates=IsolatedRecipes(points,x,y,radius,furnace);
        var map=vm.Object("<Map>k__BackingField");var views=map.Object("<Pois>k__BackingField").Object("items").ListObjects(8192);Require(views.Count==points.Count,"丹方显示清单与地图节点不一致。");
        var pool=ArrayObjects(dataset.Object("<StringPool>k__BackingField"),8192);
        RecipePoint? chosen=null;string label="";int recipeId=0;
        foreach(var candidate in candidates)
        {
            var view=Typed(views[candidate.Index],PillNs+"UPFRefiningPillsExplorePoiViewModel");Require(view.Bool("_isRecipe"),"丹方显示类型不一致。");
            if(!view.Bool("_isVisible"))continue;string text=view.Text("_label");if(string.IsNullOrWhiteSpace(text) || text.Contains("未知",StringComparison.Ordinal))continue;
            Require(candidate.StringIndex>=0 && candidate.StringIndex<pool.Length,"丹方编号池索引越界。");string numeric=pool[candidate.StringIndex].AsString();
            Require(numeric.Length<=10 && numeric.All(c=>c>='0' && c<='9') && int.TryParse(numeric,NumberStyles.None,CultureInfo.InvariantCulture,out recipeId) && recipeId>0,"丹方编号无效。");
            chosen=candidate;label=text;break;
        }
        Require(chosen!=null,"当前已显示范围没有可以独立触发的丹方；请继续探索后刷新。");
        var target=chosen!;var available=panel.Class.FindMethod("IsRecipePoiEnabled",Il2CppKind.Boolean,Il2CppKind.I4);
        Require(available.Invoke(panel,Il2CppArg.Int(target.Index)).AsBool(),"游戏当前未开放此丹方节点。");
        var teleport=move.Class.FindMethodExact("TeleportTo",Il2CppKind.Void,"UnityEngine.Vector2");var collect=move.Class.FindMethod("CheckPoiConsumption",Il2CppKind.Void);
        var callbacks=new[]{move.Object("CanConsumePoi"),move.Object("OnPositionChanged"),move.Object("OnPoiConsumed"),state.Object("OnPoiCollected")};
        var id=ActivePanels.Identity(panel,player,dataset,move,state,vm,string.Join(",",callbacks.Select(P)),target.Id,recipeId);
        void CheckIdentity(bool empty)
        {
            Require(Player().Pointer==player.Pointer && ActivePanels.Current(PillNs+"UPFRefiningPillsExplorePanel").Pointer==panel.Pointer &&
                panel.Object("_dataset").Pointer==dataset.Pointer && panel.Object("_movementController").Pointer==move.Pointer && panel.Object("_exploreState").Pointer==state.Pointer && panel.Object("_vm").Pointer==vm.Pointer &&
                move.Object("_dataset").Pointer==dataset.Pointer && move.Object("_state").Pointer==state.Pointer,"寻方回调切换了角色或探索地图。");
            var at=ValueField(move,"_currentPixel","UnityEngine.Vector2",8);Require(BitConverter.ToSingle(at,0)==target.X && BitConverter.ToSingle(at,4)==target.Y,"移动未到达本局丹方位置。");
            if(empty)
            {
                RecipeReady(panel,dataset,move,state,vm);
                Require(callbacks.Select(P).SequenceEqual(new[]{move.Object("CanConsumePoi"),move.Object("OnPositionChanged"),move.Object("OnPoiConsumed"),state.Object("OnPoiCollected")}.Select(P)),"移动回调改变了丹方收集回调。");
                Require(list.Object("<All>k__BackingField").Pointer==array.Pointer && raw.SequenceEqual(ArrayBytes(array,36,8192,poiType)),"移动回调改变了地图节点。");
            }
        }
        return new(){Action("recipe","取得本局首张丹方："+label,id,()=>{
            var vector=new byte[8];BitConverter.GetBytes((float)target.X).CopyTo(vector,0);BitConverter.GetBytes((float)target.Y).CopyTo(vector,4);
            teleport.Invoke(move,Il2CppArg.Struct(vector,"UnityEngine.Vector2"));CheckIdentity(true);collect.Invoke(move);CheckIdentity(false);
            Require(state.Bool("<HasObtainedRecipeEver>k__BackingField") && state.Int("<ActiveRecipeId>k__BackingField")==recipeId && vm.Bool("_recipeCardIsFilled"),"本局丹方收集结果未确认。");
        },"只选择已显示且不会同时触发其它地点的丹方；投药、凝丹、经验和丹毒仍按游戏处理。")};
    }
}
