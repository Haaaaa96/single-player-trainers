using WorldApartMod;

// Ancestor chains copied from tools/interop-audit output for build 27076172.
const string P = "Game.SpaceHandlers.";
string[] Chain(params string[] names) => names.Select(n => P + n).Append(P + "BaseSpaceHandler").ToArray();
var main = Chain("MainSpaceHandler");
var sub = Chain("SubSpaceHandler");
var single = Chain("SingleSpaceHandler");
var auctionInner = Chain("AuctionInnerSpaceHandler", "SingleSpaceHandler");
var dungeonSub = Chain("DungeonSubSpaceHandler", "SubSpaceHandler");
var roguePuzzle = Chain("RogueDungeonPuzzleSpaceHandler", "PuzzleSpaceHandler", "DungeonSubSpaceHandler", "SubSpaceHandler");
var refining = Chain("RefiningPillsSpaceHandler", "SubSpaceHandler");
var arena = Chain("TournamentArenaSpaceHandler", "SubSpaceHandler");
var battle = Chain("BattleSpaceHandler");
var alchemy = Chain("AlchemySpaceHandler");
var monster = Chain("MonsterSpaceHandler");
var notAScene = new[] { "Game.Something" };
int passed = 0;
void Allowed(ScenePolicy policy, string[] chain) { if (SceneRules.Refusal(policy, chain) != null) throw new Exception($"{policy} should allow {chain[0]}"); passed++; }
void Refused(ScenePolicy policy, string[] chain) { if (SceneRules.Refusal(policy, chain) == null) throw new Exception($"{policy} should refuse {chain[0]}"); passed++; }

foreach (var chain in new[] { main, sub, single, auctionInner, dungeonSub, monster }) Allowed(ScenePolicy.ItemAdding, chain);
foreach (var chain in new[] { roguePuzzle, refining, arena, battle, alchemy, notAScene, Array.Empty<string>() }) Refused(ScenePolicy.ItemAdding, chain);
foreach (var chain in new[] { main, sub, single }) Allowed(ScenePolicy.Ordinary, chain);
foreach (var chain in new[] { auctionInner, dungeonSub, roguePuzzle, refining, arena, battle, monster }) Refused(ScenePolicy.Ordinary, chain);
Allowed(ScenePolicy.Outdoor, main);
foreach (var chain in new[] { sub, single, battle }) Refused(ScenePolicy.Outdoor, chain);
if (!SceneRules.Refusal(ScenePolicy.ItemAdding, battle)!.Contains("BattleSpaceHandler")) throw new Exception("refusal should name the scene");
passed++;
Console.WriteLine($"Passed {passed} scene policy checks using linked production source.");
