using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldApartMod;

public enum ScenePolicy
{
    /// <summary>Big map only (photostone).</summary>
    Outdoor,
    /// <summary>Big map, ordinary interiors and single-NPC scenes (attribute edits).</summary>
    Ordinary,
    /// <summary>Any scene except fights and minigames (item adding).</summary>
    ItemAdding,
}

/// <summary>
/// Pure scene decision, kept free of IL2CPP calls so it can be tested offline. Class names and the
/// inheritance facts behind them were checked against the build's interop with tools/interop-audit.
/// </summary>
public static class SceneRules
{
    public const string BaseHandler = "Game.SpaceHandlers.BaseSpaceHandler";
    private const string Prefix = "Game.SpaceHandlers.";

    // Exact classes only: SubSpaceHandler/SingleSpaceHandler have dungeon, puzzle, auction and
    // carrier subclasses that the attribute policy must not accept.
    private static readonly string[] OutdoorScenes = { Prefix + "MainSpaceHandler" };
    private static readonly string[] OrdinaryScenes = { Prefix + "MainSpaceHandler", Prefix + "SubSpaceHandler", Prefix + "SingleSpaceHandler" };

    // Matched against the whole ancestor chain, so NormalDungeon/RogueDungeon puzzle rooms are refused
    // through PuzzleSpaceHandler. Active wave combat is refused separately by the caller.
    private static readonly string[] ItemRefusedScenes = {
        Prefix + "BattleSpaceHandler", Prefix + "WorldBossSpaceHandler", Prefix + "TournamentArenaSpaceHandler",
        Prefix + "PuzzleSpaceHandler", Prefix + "AlchemySpaceHandler", Prefix + "RefiningPillsSpaceHandler" };

    /// <summary>Returns null when allowed, otherwise the message shown to the user.</summary>
    /// <param name="ancestry">The handler's own class first, then each parent class.</param>
    public static string? Refusal(ScenePolicy policy, IReadOnlyList<string> ancestry)
    {
        if (ancestry.Count == 0 || !ancestry.Contains(BaseHandler))
            return "当前场景不是游戏的普通场景类型，暂不修改。";
        string sceneName = ancestry[0].StartsWith(Prefix, StringComparison.Ordinal) ? ancestry[0].Substring(Prefix.Length) : ancestry[0];
        if (policy == ScenePolicy.ItemAdding)
            return ancestry.Any(name => Array.IndexOf(ItemRefusedScenes, name) >= 0)
                ? $"当前场景（{sceneName}）是战斗或小游戏场景，结束后再添加物品。"
                : null;
        var allowed = policy == ScenePolicy.Ordinary ? OrdinaryScenes : OutdoorScenes;
        return Array.IndexOf(allowed, ancestry[0]) >= 0
            ? null
            : $"当前场景（{sceneName}）不支持此修改，请回到大地图{(policy == ScenePolicy.Ordinary ? "或普通室内" : "")}后重试。";
    }
}
