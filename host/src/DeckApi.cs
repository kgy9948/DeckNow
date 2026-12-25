using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace PcLink;

/// <summary>
/// 1.9 의 덱 API: 버튼 상태 · 흐름 시험 · 화면 조각 · 되돌리기와 비교.
/// 모두 새 주소라서 예전 폰 앱은 부르지 않고, 새 폰 앱은 예전 PC 가 404 를 주면 그 기능만 쉰다.
/// 화면 조각은 /api/screen/ 아래에 두어 PC 에서 '화면 보기' 를 끄면 함께 막힌다
/// </summary>
static class DeckApi
{
    static string By(HttpContext c) { string d = ((string)c.Request.Query["device"] ?? "").Trim(); return d.Length > 60 ? d[..60] : d.Length > 0 ? d : (c.Items["device"] as PairedDevice)?.Name ?? ""; }
    static Task<JsonNode> Body(HttpContext c) => JsonNode.ParseAsync(c.Request.Body);
    static object Changes(List<DeckDiff.Change> l) => l.Select(x => new { key = x.Key, what = x.What, page = x.Page, label = x.Label, detail = x.Detail });

    public static void Map(WebApplication app, Func<HttpContext, Deck> deckOf)
    {
        // ── 버튼 상태: { items:[{ id, from }], own:true(이 기기에만 저장한 덱) } → { states:{ id:{ s, t } }, running:[id] } ──
        app.MapPost("/api/deck/states", async (HttpContext c) =>
        {
            var items = ((await Body(c))?["items"] as JsonArray)?.Where(x => x is JsonObject).Take(100).ToList() ?? new();
            var deck = deckOf(c); bool own = c.Request.Query["own"] == "1"; string me = By(c);
            string Key(string id) => own ? LocalKey(me, id) : deck.Key(id);
            var got = await Task.WhenAll(items.Select(async x => (id: (string)x["id"] ?? "", st: await StateWatch.Check(x["from"], Key((string)x["id"])))));
            var o = new JsonObject();
            foreach (var (id, st) in got) o[id] = new JsonObject { ["s"] = st.S, ["t"] = st.T };
            return Results.Json(new { states = o, running = items.Select(x => (string)x["id"]).Where(id => FlowRuns.Running(Key(id))) });
        });
        app.MapPost("/api/deck/stopflows", () => { FlowRuns.StopAll(); return Results.Json(new { ok = true }); });

        // ── 흐름을 한 단계씩 시험 ──
        app.MapPost("/api/action/flow", async (HttpContext c) =>
        {
            var steps = (await Body(c))?["steps"] as JsonArray ?? throw new ArgumentException("단계가 없습니다");
            return Results.Json(FlowRuns.Test(steps, (a, ct) => Program.Deck.Run(a, 0, ct)).View());
        });
        app.MapGet("/api/action/flow/{id}", (string id) => Results.Json(FlowRuns.Get(id).View()));
        app.MapPost("/api/action/flow/{id}/{op}", async (string id, string op) =>
        {
            var f = FlowRuns.Get(id);
            switch (op) { case "next": f.Next(); break; case "go": f.Go(); break; case "stop": f.Stop(); break; default: throw new ArgumentException("op: next · go · stop"); }
            // 금방 끝나는 단계는 결과까지 담아서
            for (int i = 0; i < 15; i++) { await Task.Delay(40); if (f.State != "running") break; }
            return Results.Json(f.View());
        });

        // ── 화면 조각 ──
        app.MapPost("/api/screen/piece", async (HttpContext c, int? side, string have) =>
        {
            var p = await Body(c);
            byte[] jpg;
            try { using var b = DeckPiece.Crop(p, side ?? 320); jpg = DeckPiece.Jpeg(b, 72); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { return Results.Json(new { error = ex.Message }, statusCode: 409); }
            string h = DeckPiece.Hash(jpg); c.Response.Headers["X-Piece"] = h;
            return h == have ? Results.StatusCode(204) : Results.File(jpg, "image/jpeg");
        });
        app.MapGet("/api/screen/window", (HttpContext c, long hwnd, int? side) =>
        {
            var (jpg, w, h) = DeckPiece.Whole(hwnd, side ?? 1280);
            c.Response.Headers["X-Size"] = w + "x" + h;
            return Results.File(jpg, "image/jpeg");
        });

        // ── 되돌리기 · 비교 ──
        app.MapGet("/api/deck/history", (HttpContext c) =>
        {
            var h = deckOf(c).History;
            return Results.Json(new { items = h.List().Select(x => new { id = x.Id, at = new DateTimeOffset(x.At).ToUnixTimeMilliseconds(), by = x.By, text = x.Text }), redo = h.NextRedo()?.Text });
        });
        app.MapGet("/api/deck/history/{id}", (HttpContext c, string id) =>
        {
            var d = deckOf(c); return Results.Json(new { changes = Changes(DeckDiff.Compare(d.History.Deck(id), JsonNode.Parse(d.Json))) });
        });
        app.MapPost("/api/deck/undo", (HttpContext c, bool? redo) =>
        {
            var d = deckOf(c); string t = d.Undo(redo == true);
            return Results.Json(new { ok = t != null, text = t, rev = d.Rev });
        });
        app.MapPost("/api/deck/restore", (HttpContext c, string id, string from, string key) =>
        {
            var d = deckOf(c); d.Restore(id != null ? d.History.Deck(id) : JsonNode.Parse(DeckStore.Get(from).Json), key, By(c));
            return Results.Json(new { ok = true, rev = d.Rev });
        });
        // 다른 프리셋과 비교 (a = 그 프리셋, 지금 덱과의 차이)
        app.MapGet("/api/deck/compare", (HttpContext c, string with) => Results.Json(new { changes = Changes(DeckDiff.Compare(JsonNode.Parse(DeckStore.Get(with).Json), JsonNode.Parse(deckOf(c).Json))) }));
        // 이 기기에만 저장한 덱: 덱 두 개를 보내 비교 · 하나만 되돌리기 (아무것도 저장하지 않음)
        app.MapPost("/api/deck/compare", async (HttpContext c) =>
        {
            var b = await Body(c); if (b?["a"]?["pages"] is not JsonArray || b["b"]?["pages"] is not JsonArray) throw new ArgumentException("pages 배열이 필요합니다 (페이지 1개 이상)");
            if ((string)b["take"] is { Length: > 0 } key) return Results.Json(new { deck = DeckDiff.Take(b["a"], b["b"], key) });
            var ch = DeckDiff.Compare(b["a"], b["b"]);
            return Results.Json(new { changes = Changes(ch), text = DeckDiff.Line(ch) });
        });
        if (Program.Dev) app.MapPost("/api/dev/state", (string key, bool on) => { DevDry.SetState(key, on); StateWatch.Forget(); return Results.Json(new { ok = true }); });
    }

    public static string LocalKey(string device, string id) => "local:" + device + "|" + id;
}
