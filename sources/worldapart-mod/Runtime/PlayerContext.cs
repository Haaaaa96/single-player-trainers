using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldApartMod;

/// <summary>Fresh canonical save chain. Tokens are session/object identity, not just values.</summary>
public sealed class PlayerContext
{
    public Il2CppObject Manager { get; }
    public Il2CppObject Store { get; }
    public Il2CppObject World { get; }
    public Il2CppObject Player { get; }
    public Il2CppObject Bag { get; }
    public Il2CppObject Combat { get; }
    public Il2CppObject TalentPath { get; }
    public string Token { get; }

    private PlayerContext(Il2CppObject manager, Il2CppObject store, Il2CppObject world, Il2CppObject player, Il2CppObject bag, Il2CppObject combat, Il2CppObject talent)
    {
        Manager = manager; Store = store; World = world; Player = player;
        Bag = bag; Combat = combat; TalentPath = talent;
        Token = string.Join(":", new[] { manager, store, world, player, bag, combat, talent }.Select(x => x.Pointer.ToInt64().ToString("x")));
    }
    public static PlayerContext Resolve()
    {
        Il2CppApi.AssertMainThread();
        var manager = Il2CppApi.ExistingSingleton("Game.Model", "GameStoreManager");
        // Null before a save is loaded (title screen, loading); say so instead of reporting a type mismatch.
        var store = manager.Object("_gameStore"); Il2CppApi.Check(!store.IsNull, "尚未进入存档，请读档进入游戏后再读取。"); store.RequireClass("Game.Model.GameStore");
        var world = store.Object("_gameWorld"); Il2CppApi.Check(!world.IsNull, "存档尚未加载完成，请稍后再读取。"); world.RequireClass("Game.Model.GameWorldModel");
        var player = world.Object("<PlayerModel>k__BackingField"); Il2CppApi.Check(!player.IsNull, "存档尚未加载完成，请稍后再读取。"); player.RequireClass("Game.Model.PlayerModel");
        var bag = player.Object("bag"); bag.RequireClass("Game.Model.Components.BagModel");
        var combat = player.Object("combat"); combat.RequireClass("Game.Model.Player.Components.CombatModel");
        var talent = player.Object("talentPath"); talent.RequireClass("Game.Model.Player.Components.TalentPathModel");
        // Component owner is inherited and named by runtime metadata, never offset +0x10 by assumption.
        RequireOwner(bag, player); RequireOwner(combat, player); RequireOwner(talent, player);
        return new PlayerContext(manager, store, world, player, bag, combat, talent);
    }
    private static void RequireOwner(Il2CppObject component, Il2CppObject player)
    {
        // StoredEntityComponent exposes entity as a property with this backing field.
        Il2CppApi.Check(component.Object("<entity>k__BackingField").Pointer == player.Pointer, "组件不属于当前角色，未修改。");
    }
    public void RequireSame(PlayerContext fresh) => Il2CppApi.Check(Token == fresh.Token, "存档或角色对象已变化，请刷新后重试。");
    public void RequireNoCultivationTransition()
    {
        Il2CppApi.Check(Combat.Object("<PendingRealmBreakthrough>k__BackingField").IsNull && Combat.Int("_cultivateInjectBatchDepth") == 0, "正在注入修为或突破，暂不修改。");
    }

    /// <summary>Legacy policy kept for photostone: big map only.</summary>
    public static string RequireOrdinaryScene() => RequireScene(ScenePolicy.Outdoor);
    /// <summary>Attribute policy: big map, ordinary interiors and single-NPC scenes.</summary>
    public static string RequireOrdinaryScene(bool allowIndoor) => RequireScene(allowIndoor ? ScenePolicy.Ordinary : ScenePolicy.Outdoor);

    /// <summary>Shared scene gate: game initialized, no transition, no active wave combat, scene allowed by policy.
    /// Do not use for minigame-specific scenes.</summary>
    public static string RequireScene(ScenePolicy policy)
    {
        var main = Il2CppApi.FindClass("Game", "A1Main").StaticObject("_instance");
        main.RequireClass("Game.A1Main");
        Il2CppApi.Check(main.PointerField("m_CachedPtr") != IntPtr.Zero && main.Bool("<IsInitialized>k__BackingField"), "游戏主对象尚未初始化。");
        foreach (string field in new[] { "_isDestroying", "m_IsStarting", "m_QuitRequested", "m_QuitAllowed", "m_ManagersDestroyed" })
            Il2CppApi.Check(!main.Bool(field), "游戏正在初始化或退出，暂不修改。");
        var managers = main.Object("_managers").ListObjects(128);
        Il2CppObject Find(string type)
        {
            var matches = managers.Where(x => !x.IsNull && x.Class.FullName == type).ToArray();
            Il2CppApi.Check(matches.Length == 1, "无法唯一确认管理器：" + type);
            return matches[0];
        }
        var lifecycle = Find("Game.GameLifecycleManager"); var space = Find("Game.SpaceManager");
        foreach (string field in new[] { "m_IsLeaving", "m_ShuttingDown" }) Il2CppApi.Check(!lifecycle.Bool(field), "游戏世界正在退出。");
        foreach (string field in new[] { "_isTransitioning", "m_IsUnloadingWorld" }) Il2CppApi.Check(!space.Bool(field), "正在切换场景。");
        foreach (string field in new[] { "_pendingChangeSpaceRequest", "m_TransitionPreparation" }) Il2CppApi.Check(space.Object(field).IsNull, "场景切换尚未结束。");
        var handler = space.Object("_currentSpaceHandler");
        Il2CppApi.Check(!handler.IsNull, "当前没有场景，暂不修改。");
        var ancestry = new List<string>();
        for (var current = handler.Class; current != null && ancestry.Count < 16; current = current.Parent) ancestry.Add(current.FullName);
        string? refusal = SceneRules.Refusal(policy, ancestry);
        Il2CppApi.Check(refusal == null, refusal ?? "");
        var wave = Il2CppApi.FindClass("Game.Logic.Combat", "WaveCombatManager").StaticObject("<Instance>k__BackingField");
        Il2CppApi.Check(wave.IsNull, "战斗或战斗结算尚未结束，暂不修改。");
        return main.Pointer.ToInt64().ToString("x") + ":" + lifecycle.Pointer.ToInt64().ToString("x") + ":" + space.Pointer.ToInt64().ToString("x") + ":" + handler.Pointer.ToInt64().ToString("x");
    }
}
