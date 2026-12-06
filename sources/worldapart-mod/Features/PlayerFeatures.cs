using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldApartMod;

public sealed record ScalarRow(string Key, string Name, double Value, double Min, double Max,
    double MaxDelta, bool Enabled, string Reason, string SnapshotToken = "", string Units = "");
public sealed record InventoryRow(long Uid, int ItemId, string Name, string Category, int Count,
    int Maximum, int MaxDelta, bool Enabled, string Reason, string SnapshotToken, int Minimum = 1);
public sealed record ItemCatalogRow(int Id, string Name, string Category, int StackLimit,
    int MaximumAdd, bool Enabled, string Reason, string SnapshotToken);

public sealed class PlayerFeatures
{
    private static readonly Dictionary<int, string> Growth = new() { [2]="攻击", [3]="防御", [4]="生命上限", [5]="幸运", [6]="魅力", [21]="速度", [22]="灵力上限", [24]="韧性上限", [201]="精力上限", [7]="移速", [111]="暴击率", [112]="暴击伤害", [113]="抗暴", [114]="暴伤减免", [115]="命中", [116]="闪避" };
    private static readonly Dictionary<int, string> Interact = new() { [1001]="灵机", [1002]="体魄", [1003]="神识", [1004]="辩道", [1005]="医术" };
    private static readonly (string Key, string Label, string Suffix, int Minimum)[] Resources = { ("health","当前生命","Health",1), ("mana","当前灵力","Mana",0), ("stamina","当前精力","Stamina",0) };
    private readonly Dictionary<string, ScalarRow> _shown = new();
    private readonly Dictionary<long, InventoryRow> _shownInventory = new();
    private readonly Dictionary<int, ItemCatalogRow> _shownCatalog = new();
    private static bool Percent(int id) => id >= 111 && id <= 116;
    private static string Version(Il2CppObject dictionary) => dictionary.IsNull ? "null" : dictionary.Pointer.ToInt64().ToString("x") + ":" + dictionary.Int("_version");
    private static string Identity(PlayerContext context, string scene) => context.Token + "|" + scene + "|" + context.Combat.Int("<CurrentLayerId>k__BackingField") + "|" + Version(context.Combat.Object("<GrowthAttrs>k__BackingField")) + "|" + Version(context.Player.Object("interactAttributes")) + "|" + GameData.Tables().Pointer.ToInt64().ToString("x");
    private static (int Realm, int Reserve, Dictionary<int, int> ExperienceCaps) Limits(PlayerContext context)
    {
        var layers = GameData.TableRows("CultivateLayer", 128); var phases = GameData.TableRows("CultivatePhase", 64); var realms = GameData.TableRows("CultivateRealm", 32);
        int layer = context.Combat.Int("<CurrentLayerId>k__BackingField");
        Il2CppApi.Check(layers.ContainsKey(layer), "当前修为层级无配置。"); int phase = layers[layer].Int("<phase>k__BackingField");
        Il2CppApi.Check(phases.ContainsKey(phase), "当前修为阶段无配置。"); int realm = phases[phase].Int("<realm>k__BackingField");
        Il2CppApi.Check(realm > 0 && realms.ContainsKey(realm), "当前境界无配置。");
        int reserve = realms[realm].Int("<cultivate_reserve_exp_limit>k__BackingField"); Il2CppApi.Check(reserve > 0, "境界储备灵气上限无效。");
        var caps = new Dictionary<int, int>(); var configs = GameData.TableRows("InteractAttribute", 16);
        Il2CppApi.Check(configs.Keys.OrderBy(x => x).SequenceEqual(Interact.Keys.OrderBy(x => x)), "资质配置项目与已审核列表不符。");
        foreach (int id in Interact.Keys)
        {
            int maximum = 0; bool stopped = false;
            foreach (var row in configs[id].Object("<levelConfigs>k__BackingField").ListObjects(32))
            {
                row.RequireClass("LubanDatas.InteractAttributeLevelConfig");
                int levelRealm = row.Int("<realmId>k__BackingField"), maxExp = row.Int("<maxExp>k__BackingField");
                if (levelRealm > realm) { stopped = true; continue; }
                if (!stopped && maxExp > 0) maximum = maxExp;
            }
            Il2CppApi.Check(maximum > 0 && maximum <= 5700, "资质阈值超出已审核范围。"); caps.Add(id, maximum);
        }
        return (realm, Math.Min(reserve, 1000000), caps);
    }
    public IReadOnlyList<ScalarRow> ReadScalarRows()
    {
        _shown.Clear(); var result = ReadRows(); foreach (var row in result) _shown.Add(row.Key, row); return result;
    }
    private static List<ScalarRow> ReadRows()
    {
        var context = PlayerContext.Resolve(); string scene = "", reason = "";
        try { scene = PlayerContext.RequireOrdinaryScene(allowIndoor: true); context.RequireNoCultivationTransition(); }
        catch (InvalidOperationException e) { reason = e.Message; }
        string token = Identity(context, scene); var rows = new List<ScalarRow>();
        void Add(string key, string name, double value, double minimum, double maximum, double delta, bool safe, string note = "", string units = "")
        {
            bool valid = double.IsFinite(value) && value >= minimum && value <= maximum;
            bool enabled = valid && safe && !MutationSafety.Blocked;
            string why = MutationSafety.Blocked ? "先前操作结果未确认，修改已停用。" : !valid ? "现值超出可编辑范围，仅供查看。" : !safe ? reason : note;
            rows.Add(new ScalarRow(key,name,value,minimum,maximum,delta,enabled,why,token,units));
        }
        Add("spirit", "剩余灵根点", context.TalentPath.Int("<SpiritPointRemain>k__BackingField"), 0,1000,1000,true);
        Add("path", "剩余道途点", context.TalentPath.Int("<PathPoints>k__BackingField"),0,1000,1000,true);
        var growth = context.Combat.Object("<GrowthAttrs>k__BackingField").ListFloatValues(256);
        foreach (var pair in Growth)
        {
            float value = growth.TryGetValue(pair.Key, out float current) ? current : 0;
            bool percent = Percent(pair.Key); double scale = percent ? 100 : 1;
            double maximum = pair.Key == 112 ? 3 : percent ? 1 : pair.Key == 7 ? 10 : 1000000;
            double delta = percent ? 0.1 : pair.Key == 7 ? 1 : 1000;
            Add("growth:"+pair.Key,pair.Value+"（成长加成）",value*scale,0,maximum*scale,delta*scale,reason.Length==0,"填写永久成长加成，最终面板还包含其它来源。",percent?"%":"");
        }
        try
        {
            var limits = Limits(context); var experience = context.Player.Object("interactAttributes").ListIntValues(64);
            int reserveValue=context.Combat.Int("<CultivateReserveExp>k__BackingField");
            foreach (var pair in Interact) Add("interact:"+pair.Key,pair.Value+"（累计经验）",experience.TryGetValue(pair.Key,out int value)?value:0,0,limits.ExperienceCaps[pair.Key],1000,reason.Length==0,"填写累计经验，不是等级。");
            Add("reserve", "丹田灵气（储备）",reserveValue,0,limits.Reserve,1000,reason.Length==0);
        }
        catch (InvalidOperationException ex)
        {
            foreach (var pair in Interact) rows.Add(new ScalarRow("interact:"+pair.Key,pair.Value+"（累计经验）",0,0,0,0,false,ex.Message,token));
            rows.Add(new ScalarRow("reserve","丹田灵气（储备）",0,0,0,0,false,ex.Message,token));
        }
        foreach (var resource in Resources)
        {
            try
            {
                Il2CppApi.Check(reason.Length==0, reason);
                float current=context.Combat.Class.FindMethod("GetCurrent"+resource.Suffix,Il2CppKind.R4).Invoke(context.Combat).AsFloat();
                float maximum=context.Combat.Class.FindMethod("GetMax"+resource.Suffix,Il2CppKind.R4).Invoke(context.Combat).AsFloat();
                Il2CppApi.Check(float.IsFinite(maximum)&&maximum>0&&maximum<=1000000,"当前资源最大值异常。");
                Add(resource.Key,resource.Label,current,resource.Minimum,maximum,1000,true);
            }
            catch (InvalidOperationException ex) { rows.Add(new ScalarRow(resource.Key,resource.Label,0,0,0,0,false,ex.Message,token)); }
        }
        try
        {
            Il2CppApi.Check(reason.Length==0,reason); RequireLifespan(context);
            int age=context.Player.Class.FindMethod("get_CurrentAge",Il2CppKind.I4).Invoke(context.Player).AsInt();
            int maximum=context.Player.Class.FindMethod("get_MaxLifespan",Il2CppKind.I4).Invoke(context.Player).AsInt();
            Il2CppApi.Check(age>=0&&age<=maximum&&maximum>0,"年龄或寿元状态异常。");
            Add("lifespan","寿元上限（只增不减）",maximum,maximum,Math.Min((long)int.MaxValue,maximum+1000L),1000,true,"当前年龄 "+age+"；填写新的寿元上限。");
        }
        catch(InvalidOperationException ex) { rows.Add(new ScalarRow("lifespan","寿元上限（只增不减）",0,0,0,0,false,ex.Message,token)); }
        try
        {
            var speed=Il2CppApi.FindClass("Game","GameTimeScaleController");
            float value=speed.FindMethod("get_BaseScale",Il2CppKind.R4).Invoke(default).AsFloat();
            Add("speed","游戏速度",value,0.5,2,1.5,reason.Length==0,"修改基础速度；游戏的暂停状态继续生效。","倍");
        }
        catch(InvalidOperationException ex) { rows.Add(new ScalarRow("speed","游戏速度",0,0.5,2,1.5,false,ex.Message,token)); }
        context.RequireSame(PlayerContext.Resolve());
        Il2CppApi.Check(Identity(context,scene)==token,"读取期间属性集合、境界或配置发生变化，请重新读取。");
        if(scene.Length>0) Il2CppApi.Check(PlayerContext.RequireOrdinaryScene(allowIndoor: true)==scene,"读取期间场景发生变化，请重新读取。");
        return rows;
    }
    private static void RequireLifespan(PlayerContext c)
    {
        c.RequireNoCultivationTransition();
        Il2CppApi.Check(!c.Player.Bool("m_HandlingLifespanExhaustion") && c.Player.NullableInt("<LifespanExhaustionHandledAge>k__BackingField","System.Int32") == null && c.Player.NullableInt("<LifespanExhaustionHandledMax>k__BackingField","System.Int32") == null,"角色处于寿尽处理状态，不能通过此功能复活。");
        var bases=c.Combat.Object("<BaseAttrs>k__BackingField").ListFloatValues(256); var growth=c.Combat.Object("<GrowthAttrs>k__BackingField").ListFloatValues(256);
        Il2CppApi.Check(bases.TryGetValue(1,out float health)&&float.IsFinite(health)&&health>0,"生命状态不支持增加寿元。");
        float lifespanGrowth=growth.TryGetValue(8,out float value)?value:0;
        Il2CppApi.Check(float.IsFinite(lifespanGrowth)&&Math.Abs(lifespanGrowth)<=1000000,"寿元成长值超出工具范围。");
    }
    public void SetScalar(string key, double value, double expectedValue, string? snapshotToken = null)
    {
        Il2CppApi.AssertMainThread();
        Il2CppApi.Check(_shown.TryGetValue(key,out var shown) && shown.Enabled,"请先刷新并选择可修改的项目。");
        Il2CppApi.Check(snapshotToken != null && snapshotToken==shown!.SnapshotToken && shown.Value==expectedValue,"读取凭证已变化，请刷新。");
        var current=ReadRows().SingleOrDefault(x=>x.Key==key);
        Il2CppApi.Check(current!=null && current.Enabled && current.SnapshotToken==shown.SnapshotToken && current.Value==shown.Value && current.Max==shown.Max && current.Min==shown.Min,"角色、场景、原值或上限已变化，请刷新。");
        Il2CppApi.Check(double.IsFinite(value)&&value>=current!.Min&&value<=current.Max&&value!=current.Value&&Math.Abs(value-current.Value)<=current.MaxDelta+Math.Max(Math.Abs(current.Value),Math.Abs(value))*Math.Pow(2,-23),"目标值或单次变化量超出显示范围。");
        bool integer=key is "spirit" or "path" or "reserve" or "lifespan" || key.StartsWith("interact:",StringComparison.Ordinal);
        Il2CppApi.Check(!integer||value==Math.Truncate(value),"该项仅接受整数。");
        var context=PlayerContext.Resolve(); string scene=key is "spirit" or "path"?"":PlayerContext.RequireOrdinaryScene(allowIndoor: true);
        var tables=GameData.Tables(); int layer=context.Combat.Int("<CurrentLayerId>k__BackingField");
        if (scene.Length>0) context.RequireNoCultivationTransition();
        Action mutate;
        if(key=="spirit"||key=="path") mutate=()=>context.TalentPath.SetInt(key=="spirit"?"<SpiritPointRemain>k__BackingField":"<PathPoints>k__BackingField",checked((int)value));
        else if(key=="reserve") mutate=()=>context.Combat.SetInt("<CultivateReserveExp>k__BackingField",checked((int)value));
        else if(key.StartsWith("growth:",StringComparison.Ordinal))
        {
            int id=int.Parse(key.Substring(7)); float target=(float)(Percent(id)?value/100:value);
            var method=context.Combat.Class.FindMethodExact("SetGrowthAttr",Il2CppKind.Void,"Game.Model.Player.Components.CombatAttrId","System.Single");
            mutate=()=>method.Invoke(context.Combat,Il2CppArg.Enum(id,"Game.Model.Player.Components.CombatAttrId"),Il2CppArg.Float(target));
        }
        else if(key.StartsWith("interact:",StringComparison.Ordinal))
        {
            int id=int.Parse(key.Substring(9)); var method=context.Player.Class.FindMethodExact("SetInteractAttributeValue",Il2CppKind.Void,"LubanDatas.TbInteractAttributeId","System.Int32");
            mutate=()=>method.Invoke(context.Player,Il2CppArg.IntStruct(id,"LubanDatas.TbInteractAttributeId"),Il2CppArg.Int(checked((int)value)));
        }
        else if(key=="lifespan")
        {
            RequireLifespan(context); float delta=(float)(value-current.Value);
            Il2CppApi.Check(delta>=1&&delta<=1000,"每次只增加1–1000年寿元。");
            var growth=context.Combat.Object("<GrowthAttrs>k__BackingField").ListFloatValues(256);
            float oldGrowth=growth.TryGetValue(8,out float prior)?prior:0;
            Il2CppApi.Check(Math.Abs(oldGrowth+delta)<=1000000,"增加后寿元成长值将超出工具范围。");
            var method=context.Player.Class.FindMethod("ModifyMaxLifespan",Il2CppKind.R4,Il2CppKind.R4);
            mutate=()=>method.Invoke(context.Player,Il2CppArg.Float(delta));
        }
        else if(key=="speed")
        {
            var method=Il2CppApi.FindClass("Game","GameTimeScaleController").FindMethod("SetBaseScale",Il2CppKind.Void,Il2CppKind.R4);
            mutate=()=>method.Invoke(default,Il2CppArg.Float((float)value));
        }
        else
        {
            var resource=Resources.Single(x=>x.Key==key); float delta=(float)value-(float)current.Value;
            Il2CppApi.Check((float)((float)current.Value+delta)==(float)value,"该输入不能以游戏浮点精度精确表示。");
            var method=context.Combat.Class.FindMethod("Modify"+resource.Suffix,Il2CppKind.Boolean,Il2CppKind.R4);
            mutate=()=>Il2CppApi.Check(method.Invoke(context.Combat,Il2CppArg.Float(delta)).AsBool(),"游戏方法未确认资源修改成功。");
        }
        context.RequireSame(PlayerContext.Resolve());
        if(scene.Length>0) Il2CppApi.Check(PlayerContext.RequireOrdinaryScene(allowIndoor: true)==scene,"场景已切换。");
        MutationSafety.Execute("scalar:"+key,mutate,()=>
        {
            context.RequireSame(PlayerContext.Resolve()); var after=ReadRows().Single(x=>x.Key==key);
            VerifyScalarReadback(after,value,integer);
            Il2CppApi.Check(GameData.Tables().Pointer==tables.Pointer && context.Combat.Int("<CurrentLayerId>k__BackingField")==layer,
                "调用后配置或境界已变化，结果未确认。");
            if(scene.Length>0) Il2CppApi.Check(PlayerContext.RequireOrdinaryScene(allowIndoor: true)==scene,"调用后场景变化，结果未确认。");
        });
        _shown.Remove(key);
    }

    internal static void VerifyScalarReadback(ScalarRow after,double target,bool integer)
    {
        Il2CppApi.Check(after.Enabled && double.IsFinite(after.Value) && double.IsFinite(target),
            "调用后未取得可验证读数："+after.Reason);
        double tolerance=integer?0:Math.Max(1,Math.Abs(target))*Math.Pow(2,-22);
        Il2CppApi.Check(Math.Abs(after.Value-target)<=tolerance,"调用后读回未确认；停止再次修改，请检查游戏。");
    }

    private sealed record Config(int Id, Il2CppObject Object, string Name, string Category,
        int Type, int Stack, bool Hidden, bool AutoUse, bool CanDiscard);
    private sealed record BagEntry(Il2CppObject Object, string ClassName, long Uid, int Id, int Count, bool Equipped);
    private static readonly HashSet<string> BagClasses = new(StringComparer.Ordinal) { "Game.Model.Components.BagItem", "Game.Model.Components.PillBagItem", "Game.Model.Components.ArtifactBagItem", "Game.Model.Components.GambleStoneBagItem", "Game.Model.Components.GongfaBagItem", "Game.Model.Components.NpcBagItem" };
    private static Dictionary<int, Config> ReadConfig()
    {
        var types=GameData.TableRows("ItemType"); var result=new Dictionary<int,Config>();
        foreach(var pair in GameData.TableRows("Item"))
        {
            var item=pair.Value; int kind=item.Int("<itemType>k__BackingField");
            Il2CppApi.Check(types.TryGetValue(kind,out var type),"物品分类配置缺失。");
            result.Add(pair.Key,new Config(pair.Key,item,GameData.Localized(item,"<itemName>k__BackingField"),GameData.Localized(type,"<typeName>k__BackingField"),kind,item.Int("<maxCntPerGrid>k__BackingField"),type.Bool("<hideInBag>k__BackingField"),item.NullableBool("<autoUse>k__BackingField")==true,item.Bool("<canDiscard>k__BackingField")));
        }
        return result;
    }
    private static (List<BagEntry> Entries, int Slots, bool Complete, string Signature) RawInventory(PlayerContext context)
    {
        var entries=new List<BagEntry>(); var uids=new HashSet<long>(); bool complete=true;
        var list=context.Bag.Object("<Items>k__BackingField"); var objects=list.ListObjects(4096);
        var signatures=new List<string>{context.Token,list.Pointer.ToInt64().ToString("x"),list.Int("_version").ToString()};
        foreach(var item in objects)
        {
            if(item.IsNull){signatures.Add("null");continue;}
            string kind=item.Class.FullName;
            if(!BagClasses.Contains(kind)){complete=false;signatures.Add("unknown:"+item.Pointer.ToInt64().ToString("x"));continue;}
            int id=item.IntValue("ItemId","LubanDatas.TbItemId"),count=item.Int("Count"); long uid=item.Long("Uid"); bool equipped=item.Bool("IsEquipped");
            bool unique=uids.Add(uid);
            if(!unique) entries.RemoveAll(previous=>previous.Uid==uid);
            if(id<=0||uid<=0||count<0||!unique){complete=false;signatures.Add("invalid:"+item.Pointer.ToInt64().ToString("x"));continue;}
            entries.Add(new BagEntry(item,kind,uid,id,count,equipped));
            signatures.Add(item.Pointer.ToInt64().ToString("x")+":"+uid+":"+id+":"+count+":"+equipped);
        }
        context.RequireSame(PlayerContext.Resolve());
        return(entries,objects.Count,complete,string.Join("|",signatures));
    }
    private static bool IsLargeCurrency(Config config)=>config.Type==5&&config.Id is 50000 or 50001 or 50002;
    private static int AddMaximum(Config config)=>IsLargeCurrency(config)?Math.Min(config.Stack,config.Id==50000?100000000:1000000):config.Type is 3 or 16 or 93 or 95?256:999;
    private static string AddReason(Config config)
    {
        if(config.Stack<1)return "物品配置上限无效。";
        if(config.AutoUse)return "获得时自动使用，暂未验证其效果。";
        if(config.Hidden&&config.Type!=5)return "隐藏系统或剧情计数，不作为可获取物品。";
        if(new[]{"未知功法","Unknown Art","未知的物品","未知物品","Unknown Item","未知法宝器胚","未知法宝","未知的丹药"}.Contains(config.Name))return "配置占位物品，不提供获取。";
        return "";
    }
    private static string ConfigToken(PlayerContext c,Config config)=>c.Token+"|"+GameData.Tables().Pointer.ToInt64().ToString("x")+"|"+config.Object.Pointer.ToInt64().ToString("x")+"|"+config.Id+"|"+config.Type+"|"+config.Stack+"|"+config.AutoUse+"|"+config.Hidden+"|"+config.CanDiscard;
    /// <summary>Items left out of the last catalog read, grouped by reason (user asked to list only addable items).</summary>
    public IReadOnlyDictionary<string,int> HiddenCatalogReasons { get; private set; } = new Dictionary<string,int>();
    public IReadOnlyList<ItemCatalogRow> ReadItemCatalog()
    {
        _shownCatalog.Clear();var context=PlayerContext.Resolve(); var result=new List<ItemCatalogRow>();
        var hidden=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var config in ReadConfig().Values.OrderBy(x=>x.Type).ThenBy(x=>x.Id))
        {
            string reason=string.IsNullOrWhiteSpace(config.Name)?"没有可显示的名称。":AddReason(config);
            // Rows that can never be added are not listed; only their count per reason is kept.
            if(reason.Length>0){hidden[reason]=hidden.GetValueOrDefault(reason)+1;continue;}
            if(MutationSafety.Blocked)reason="先前操作结果未确认，修改已停用。";
            var row=new ItemCatalogRow(config.Id,config.Name,config.Category,config.Stack,AddMaximum(config),reason.Length==0,reason,ConfigToken(context,config));
            result.Add(row);_shownCatalog.Add(config.Id,row);
        }
        context.RequireSame(PlayerContext.Resolve()); HiddenCatalogReasons=hidden; return result;
    }
    public IReadOnlyList<ItemCatalogRow> ReadCatalog()=>ReadItemCatalog();
    public IReadOnlyList<InventoryRow> ReadInventory()
    {
        _shownInventory.Clear();var result=ReadInventoryRows();foreach(var row in result)_shownInventory.Add(row.Uid,row);return result;
    }
    private static List<InventoryRow> ReadInventoryRows()
    {
        var context=PlayerContext.Resolve();var raw=RawInventory(context);var config=ReadConfig();var result=new List<InventoryRow>();
        foreach(var item in raw.Entries)
        {
            if(!config.TryGetValue(item.Id,out var definition))continue;
            bool currency=definition.Type==5,stone=currency&&item.Id==50000;
            int minimum=currency?0:1,maximum=Math.Min(definition.Stack,currency?(stone?999999999:1000000):int.MaxValue),delta=stone?100000000:1000;
            string reason="";
            if(item.Equipped||item.ClassName is not ("Game.Model.Components.BagItem" or "Game.Model.Components.PillBagItem"))reason="特殊类型或已装备物品，仅供查看。";
            else if(!currency&&(definition.Hidden||definition.AutoUse||!definition.CanDiscard))reason="隐藏、自动使用或不可丢弃物品暂不编辑数量。";
            else if(definition.Stack<=1||item.Count<minimum||item.Count>maximum)reason="当前数量或堆叠上限不支持编辑。";
            else if(stone&&(!raw.Complete||raw.Entries.Count(x=>x.Id==item.Id)>1))reason="无法核对单堆灵石总余额，暂不修改。";
            if(MutationSafety.Blocked)reason="先前操作结果未确认，修改已停用。";
            result.Add(new InventoryRow(item.Uid,item.Id,definition.Name,definition.Category,item.Count,maximum,delta,reason.Length==0,reason,raw.Signature+"|"+ConfigToken(context,definition),minimum));
        }
        return result;
    }
    public void SetInventoryCount(long uid,int newCount,int expectedCount,string snapshotToken)
    {
        Il2CppApi.Check(_shownInventory.TryGetValue(uid,out var shown)&&shown.Enabled&&shown.SnapshotToken==snapshotToken&&shown.Count==expectedCount,"背包读取凭证失效，请刷新。");
        var current=ReadInventoryRows().SingleOrDefault(x=>x.Uid==uid);
        Il2CppApi.Check(current!=null&&current==shown,"背包、物品或角色已变化，请刷新。");
        Il2CppApi.Check(newCount>=current!.Minimum&&newCount<=current.Maximum&&newCount!=current.Count&&Math.Abs((long)newCount-current.Count)<=current.MaxDelta,"数量或单次变化量超出允许范围。");
        var context=PlayerContext.Resolve();var raw=RawInventory(context);var target=raw.Entries.Single(x=>x.Uid==uid);
        // Changing an existing stack preserves its derived pill/quality identity.
        MutationSafety.Execute("inventory:"+uid,()=>target.Object.SetInt("Count",newCount),()=>
        {
            context.RequireSame(PlayerContext.Resolve());var after=RawInventory(context).Entries.Single(x=>x.Uid==uid);
            Il2CppApi.Check(after.Object.Pointer==target.Object.Pointer&&after.Id==target.Id&&after.Count==newCount,"数量读回不一致，请勿重试。");
        });
        _shownInventory.Remove(uid);
    }
    public void AddItem(int itemId,int quantity,string snapshotToken)
    {
        Il2CppApi.Check(_shownCatalog.TryGetValue(itemId,out var shown)&&shown.Enabled&&shown.SnapshotToken==snapshotToken,"物品清单凭证已失效，请刷新。");
        var context=PlayerContext.Resolve();string scene=PlayerContext.RequireScene(ScenePolicy.ItemAdding);
        var configs=ReadConfig();Il2CppApi.Check(configs.TryGetValue(itemId,out var config),"物品不在当前配置清单。");
        Il2CppApi.Check(ConfigToken(context,config!)==snapshotToken&&AddReason(config).Length==0&&quantity>=1&&quantity<=AddMaximum(config),"物品配置、数量或当前角色已变化。");
        var before=RawInventory(context);Il2CppApi.Check(before.Complete,"背包含未支持或无效条目，暂不新增物品。");
        long total=before.Entries.Where(x=>x.Id==itemId).Sum(x=>(long)x.Count); bool currency=IsLargeCurrency(config);
        var matches=before.Entries.Where(x=>x.Id==itemId).ToArray();
        if(currency)
        {
            Il2CppApi.Check(matches.Length<=1&&matches.All(x=>x.ClassName=="Game.Model.Components.BagItem"&&!x.Equipped),"货币实例不符合已审核的单堆形式。");
            int maximum=Math.Min(config.Stack,999999999);Il2CppApi.Check(total>=0&&total<=maximum&&total+quantity<=maximum,"当前余额 "+total+"，总上限 "+maximum+"，本次最多可增加 "+Math.Max(0,Math.Min(AddMaximum(config),maximum-total))+"。");
            var stack=context.Bag.Class.FindMethodExact("ResolveItemStackMax",Il2CppKind.I4,"LubanDatas.data.Item","LubanDatas.TbItemId");
            Il2CppApi.Check(stack.Invoke(default,Il2CppArg.Reference(config.Object),Il2CppArg.IntStruct(itemId,"LubanDatas.TbItemId")).AsInt()==config.Stack,"游戏实际货币堆叠上限与配置不同，未添加。");
        }
        int extra=currency?(matches.Length==0?1:0):quantity;
        Il2CppApi.Check(before.Slots<=4000&&before.Slots+extra<=4000,"背包格数接近本工具支持范围。");
        var add=context.Bag.Class.FindMethodExact("AddItem",Il2CppKind.Class,"LubanDatas.TbItemId","System.Int32","Game.Model.ItemSourceType","System.Nullable`1","System.Action");
        context.RequireSame(PlayerContext.Resolve());Il2CppApi.Check(PlayerContext.RequireScene(ScenePolicy.ItemAdding)==scene&&RawInventory(context).Signature==before.Signature,"调用前背包或场景变化，请刷新。");
        MutationSafety.Execute("add-item:"+itemId,()=>
        {
            add.Invoke(context.Bag,Il2CppArg.IntStruct(itemId,"LubanDatas.TbItemId"),Il2CppArg.Int(quantity),Il2CppArg.Enum(0,"Game.Model.ItemSourceType"),Il2CppArg.ZeroNullable("Game.Model.Components.AddItemContext"),Il2CppArg.Null());
        },()=>
        {
            context.RequireSame(PlayerContext.Resolve());var after=RawInventory(context);
            Il2CppApi.Check(after.Complete&&after.Entries.Where(x=>x.Id==itemId).Sum(x=>(long)x.Count)==total+quantity,"游戏方法已调用，但新增数量未确认，请勿重试。");
            if(currency)Il2CppApi.Check(after.Entries.Count(x=>x.Id==itemId)==1,"添加后货币出现多个堆叠，请勿重试。");
        });
        _shownCatalog.Remove(itemId);_shownInventory.Clear();
    }
}
