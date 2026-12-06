using WorldApartMod;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

int reads = 0, writes = 0;
bool failRead = false, failWrite = false;
var model = new MenuModel { WritesEnabled = true };
MenuRow MakeRow() => new("points", "点数", "0", "0–1000", "0", true, "设置", input =>
{
    writes++;
    Check(!model.QueueRefresh(), "Nested enqueue during an operation must be refused");
    if (failWrite) throw new Exception("dispatch result unknown");
    return "已完成";
});
model.Sections.Add(new("角色", () =>
{
    reads++;
    if (failRead) throw new Exception("snapshot unavailable");
    return new[] { MakeRow() };
}));

Check(model.QueueRefresh(), "first refresh should queue");
Check(reads == 0 && model.Busy, "OnGUI must not run game calls");
Check(!model.QueueRefresh(), "double clicks must not queue duplicate refresh");
model.Tick();
Check(reads == 1 && model.Rows.Count == 1 && !model.Busy, "first construction path");
var staleRow = model.Rows[0];
model.QueueRefresh(); model.Tick();
Check(!model.QueueOperation(staleRow, "1"), "previous snapshot must be rejected");
var current = model.Rows[0];
Check(model.QueueOperation(current, "1"), "current row queues");
Check(writes == 0, "writes may only execute on Tick");
Check(!model.QueueOperation(current, "1"), "duplicate operation blocked");
failRead = true;
model.Tick();
Check(writes == 1 && reads == 3 && model.Rows.Count == 0, "refresh failure drops all stale targets");
Check(model.Message.Contains("勿重复执行"), "successful dispatch plus refresh failure must explain no retry");
model.Tick(); model.Tick();
Check(writes == 1, "refresh failure must not replay write");
Check(!model.QueueOperation(current, "1"), "failed refresh must not keep old write targets");
failRead = false;
model.QueueRefresh(); model.Tick();
failWrite = true;
model.QueueOperation(model.Rows[0], "1"); model.Tick(); model.Tick();
Check(writes == 2 && model.Rows.Count == 0 && !model.Busy, "exception frees queue but never retries dispatch");
Check(model.Message == "dispatch result unknown", "keep concrete failure reason");
failWrite = false;
model.QueueRefresh(); model.Tick();
var toCancel = model.Rows[0];
model.QueueOperation(toCancel, "1");
model.ClearReadTargets(); model.Tick();
Check(writes == 2 && !model.Busy, "losing input ownership must cancel an undispatched operation");
model.QueueRefresh(); model.Tick();
model.WritesEnabled = false;
Check(!model.QueueOperation(model.Rows[0], "1"), "read-only mode must be enforced below UI controls");
model.WritesEnabled = true;
model.QueueOperation(model.Rows[0], "1");
model.WritesEnabled = false;
model.Tick();
Check(writes == 2, "read-only mode changed before dispatch must also refuse queued writes");
int previewClears = 0;
model.TargetsInvalidated = () => previewClears++;
model.QueueRefresh(); model.Tick();
Check(previewClears == 1, "manual refresh must invalidate transient confirmations");
model.ClearReadTargets();
Check(previewClears == 2, "closing or losing input ownership must invalidate confirmation");
Check(model.Message.EndsWith(MenuModel.ReadAgainHint), "a cleared list must not keep a status that still describes the old rows");
model.ClearReadTargets();
Check(model.Message.IndexOf(MenuModel.ReadAgainHint) == model.Message.LastIndexOf(MenuModel.ReadAgainHint), "the read-again hint is added once");
model.Select(0); model.Tick();
Check(previewClears == 4, "navigation must not restore a confirmation from an older reading");
Console.WriteLine("MenuModel: construction/repeated refresh, stale selection, duplicate dispatch, nested enqueue, refresh-failure and unknown-result checks passed.");
