using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PcLink.UI;

namespace PcLink;

/// <summary>PC 창 › 마이크 · 사운드보드: 가상 케이블 'DeckNow' · 모드 · 마이크 여러 개 · 같이 듣기 · 사운드보드 · 음성 변조</summary>
public sealed partial class HostWindow
{
    // 설정 바꾸기는 오디오 엔진을 다시 만들 수 있어(장치에 따라 오래 걸림) UI 스레드 밖에서, 누른 순서대로 하나씩
    static Task _voiceQ = Task.CompletedTask;
    static Task ApplyVoice(JsonObject o)
    {
        var t = _voiceQ.ContinueWith(_ => { VoiceMix.Apply(o); }, TaskScheduler.Default);
        _voiceQ = t;
        return t;
    }

    void BuildVoice(FlowLayoutPanel f)
    {
        var t = T.Cur;
        PageHeader(f, "마이크 · 사운드보드", "내 마이크와 사운드보드를 섞어 가상 마이크 'TapDeck' 으로 보냅니다. Discord · 게임 · OBS 의 마이크(입력 장치)로 'TapDeck' 을 고르세요. 폰/태블릿 앱 › 믹서 · 설정에서도 똑같이 바꿀 수 있습니다.");
        var st = JsonSerializer.SerializeToNode(VoiceMix.Status());
        var cable = st["cable"];
        bool installed = (bool)cable["installed"], renamed = (bool)cable["renamed"];
        string mode = (string)st["mode"];
        void Reload() { if (!IsDisposed && _page == "voice") ShowPage("voice"); }

        // ── 1. 가상 케이블 ──
        var cc = Card(f, "가상 케이블 'TapDeck'", "VB-CABLE (VB-Audio 의 기부형 무료 드라이버 · vb-cable.com) 을 받아 씁니다");
        var state = L.Text("");
        void SetState()
        {
            if (state.IsDisposed) return;
            string busy = VoiceMix.Busy ? (string)JsonSerializer.SerializeToNode(VoiceMix.Status())["busy"] : null;
            state.Text = I18n.T(busy ?? (installed ? (renamed ? "설치됨 · 이름 TapDeck ✓" : "설치됨 · 이름이 아직 CABLE Output") : "설치되어 있지 않음"));
            state.ForeColor = busy != null ? T.Cur.Accent : installed ? T.Cur.Good : T.Cur.Warn;
        }
        SetState();
        Row(cc, "상태", state);
        var btns = new List<Control>();
        if (!installed)
        {
            var inst = new TButton("설치 (VB-CABLE)", BtnKind.Primary);
            inst.Click += async (s, e) =>
            {
                if (I18n.Box(this, "VB-CABLE 을 설치합니다.\n\n1. vb-audio.com 의 공식 파일(약 1.3MB)을 받아 변조되지 않았는지 확인합니다.\n2. VB-Audio 의 설치 창이 열립니다 (관리자 확인). 그 창에서 'Install Driver' 를 누르세요.\n3. 설치가 끝나면 장치 이름을 'TapDeck' 으로 바꾸고 'Discord 마이크' 모드를 켭니다.\n\nVB-CABLE 은 VB-Audio 의 기부형(donationware) 제품입니다: www.vb-cable.com",
                        Program.AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
                inst.Enabled = false;
                try { string m = await VoiceMix.Install(); I18n.Box(this, m, Program.AppName); }
                catch (Exception ex) { I18n.Box(this, "가상 케이블 설치: " + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                Reload();
            };
            btns.Add(inst);
        }
        else
        {
            var ren = new TButton(renamed ? "원래 이름으로" : "이름을 TapDeck 으로", renamed ? BtnKind.Normal : BtnKind.Primary);
            ren.Click += (s, e) => { try { VoiceMix.Rename(renamed); } catch (Exception ex) { I18n.Box(this, ex.Message, Program.AppName); } Reload(); };
            var un = new TButton("제거…");
            un.Click += async (s, e) =>
            {
                if (I18n.Box(this, "VB-CABLE 을 제거합니다. TapDeck 이 바꾼 기본 장치를 먼저 되돌린 뒤, VB-Audio 창이 열리면 'Remove Driver' 를 누르세요.\n(다른 프로그램도 VB-CABLE 을 쓰고 있다면 같이 사라집니다)",
                        Program.AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                try { I18n.Box(this, await VoiceMix.Uninstall(), Program.AppName); } catch (Exception ex) { I18n.Box(this, ex.Message, Program.AppName); }
                Reload();
            };
            btns.Add(ren); btns.Add(un);
        }
        var site = new TButton("VB-Audio 사이트 (기부)");
        site.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(VoiceMix.CableSite) { UseShellExecute = true }); } catch { } };
        btns.Add(site);
        Row(cc, "", L.Row(btns.ToArray()));
        Span(cc, Sub(installed
            ? $"마이크: {(string)cable["captureName"]} · 스피커 쪽: {(string)cable["renderName"]}"
            : "설치를 누르면 공식 파일을 받아 확인한 뒤 VB-Audio 설치 창을 엽니다 ('Install Driver'). 끝나면 이름을 'TapDeck' 으로 바꿉니다 (Windows 소리 설정의 이름 바꾸기와 같음, 언제든 되돌릴 수 있음). 장치가 바로 안 보이면 PC 를 다시 시작하세요."));

        // ── 2. 모드 + Windows 기본 장치 ──
        var mc = Card(f, "모드", "가상 케이블이 하나라서 두 모드 중 하나만 쓸 수 있습니다");
        var seg = new TSegment("끔", "Discord 마이크", "폰/태블릿을 PC 스피커로") { SelectedIndex = mode == "mic" ? 1 : mode == "speaker" ? 2 : 0, Enabled = installed };
        seg.SelectedIndexChanged += async (s, e) =>
        {
            string m = seg.SelectedIndex switch { 1 => "mic", 2 => "speaker", _ => "off" };
            if (m == mode) return;
            seg.Enabled = false;
            try { await ApplyVoice(new JsonObject { ["mode"] = m }); } catch (Exception ex) { I18n.Box(this, ex.GetBaseException().Message, Program.AppName); }
            Reload();
        };
        Row(mc, "모드", seg);
        string desc = mode switch
        {
            "mic" => "고른 마이크 + 사운드보드(+음성 변조) → 'TapDeck' 마이크. Discord 설정 › 음성 및 비디오 › 입력 장치에서 'TapDeck' 을 고르세요. 출력 장치는 평소 쓰던 스피커/헤드셋 그대로 두면 됩니다.",
            "speaker" => "Windows 기본 재생 장치를 TapDeck 케이블로 바꿉니다. PC 의 모든 소리가 케이블로 모여 폰/태블릿 앱(믹서 › PC 소리 듣기)에서 나옵니다. PC 스피커에서는 소리가 나지 않습니다 (아래 '같이 듣기' 로 고른 장치 제외). 모드를 바꾸거나 TapDeck 을 끄면 원래 장치로 되돌립니다.",
            _ => installed ? "TapDeck 마이크를 쓰지 않습니다. 사운드보드는 고른 출력 장치에서만 재생됩니다." : "먼저 위에서 가상 케이블을 설치하세요.",
        };
        Span(mc, Sub(desc));
        var defs = st["defaults"];
        Row(mc, "Windows 기본", Sub($"재생: {(string)defs["playback"] ?? "-"} · 녹음: {(string)defs["recording"] ?? "-"}"));
        if (mode == "mic")
        {
            var defRec = new TCheck("Windows 기본 녹음 장치를 TapDeck 으로") { Checked = (bool)st["defaultRecording"] };
            defRec.CheckedChanged += async (s, e) =>
            {
                defRec.Enabled = false;
                try { await ApplyVoice(new JsonObject { ["defaultRecording"] = defRec.Checked }); } catch (Exception ex) { I18n.Box(this, ex.GetBaseException().Message, Program.AppName); }
                Reload();
            };
            Span(mc, defRec);
            Span(mc, Sub("마이크를 고를 수 없는 앱(브라우저 · 일부 게임)도 TapDeck 을 쓰게 합니다. 끄면 원래 마이크로 되돌립니다. 기본 '재생' 장치는 절대 TapDeck 케이블로 두지 마세요 — PC 소리가 전부 마이크로 들어갑니다."));
        }
        var warns = (st["warnings"] as JsonArray)?.Select(x => (string)x).ToList() ?? new();
        foreach (var w in warns) { var wl = L.Color_(I18n.T(w), t.Warn); wl.MaximumSize = new Size(T.Dpi(720), 0); Span(mc, wl); }
        if (warns.Count > 0 || (bool)defs["saved"])
        {
            var rb = new TButton("기본 장치 되돌리기");
            rb.Click += async (s, e) => { rb.Enabled = false; try { await Task.Run(VoiceMix.RestoreDefaults); } catch { } Reload(); };
            Span(mc, rb);
        }

        // ── 3. 마이크 (여러 개) ──
        var ins = (st["inputs"] as JsonArray).Select(x => (id: (string)x["id"], gain: (int)x["gain"], muted: (bool)x["muted"])).ToList();
        var mics = (st["mics"] as JsonArray).Select(x => (id: (string)x["id"], name: (string)x["name"], def: (bool)x["default"])).ToList();
        var ic = Card(f, "마이크 (여러 개 고를 수 있음)", "고른 마이크를 모두 섞어 TapDeck 마이크로 보냅니다 · 음량 0~200%");
        var meters = new List<(string id, TProgress bar)>();
        var micRows = new List<(string id, TCheck cb, TSlider sl)>();
        void SendInputs() => _ = ApplyVoice(new JsonObject
        {
            ["inputs"] = JsonSerializer.SerializeToNode(micRows.Where(r => r.cb.Checked)
                .Select(r => new { id = r.id, gain = r.sl.Value, muted = ins.FirstOrDefault(x => x.id == r.id).muted }).ToList())
        });
        foreach (var m in mics)
        {
            var cur = ins.FirstOrDefault(x => x.id == m.id);
            bool on = cur.id != null;
            var cb = new TCheck(m.name + (m.def ? I18n.T(" (기본)") : "")) { Checked = on };
            var sl = new TSlider(0, 200, 180) { Value = on ? cur.gain : 100, Enabled = on };
            var bar = new TProgress(110) { Value = 0 };
            meters.Add((m.id, bar));
            micRows.Add((m.id, cb, sl));
            cb.CheckedChanged += (s, e) => { sl.Enabled = cb.Checked; SendInputs(); };
            sl.ValueChanged += (s, e) => VoiceMix.Tune(o => { var x = o.Inputs.FirstOrDefault(i => i.Id == m.id); if (x != null) x.Gain = sl.Value; });
            cb.Width = T.Dpi(300);
            Span(ic, L.Row(cb, sl, bar));
        }
        if (mics.Count == 0) Span(ic, Sub("마이크가 없습니다"));
        var mv = new TSlider(0, 200, 220) { Value = (int)st["micVolume"] };
        mv.ValueChanged += (s, e) => VoiceMix.Tune(o => o.MicVolume = mv.Value);
        Row(ic, "마이크 전체", mv);
        var outBar = new TProgress(220) { Value = 0 };
        Row(ic, "나가는 소리", outBar);

        // ── 4. 같이 듣기 (출력 여러 개) ──
        var mons = (st["monitors"] as JsonArray).Select(x => (string)x).ToHashSet();
        var outs = (st["outputs"] as JsonArray).Select(x => (id: (string)x["id"], name: (string)x["name"], def: (bool)x["default"])).ToList();
        var oc = Card(f, "같이 듣기 (출력 장치, 여러 개)", mode == "speaker" ? "폰/태블릿 스피커 모드에서 PC 소리를 이 장치에서도 듣기" : "사운드보드 소리를 이 장치에서도 듣기 (나도 들을 수 있게)");
        if (mode != "speaker")
        {
            var follow = new TCheck("지금 쓰는 출력 장치로도 듣기 (Windows 기본 재생 장치 · 바꾸면 따라감)") { Checked = (bool)st["monitorDefault"] };
            follow.CheckedChanged += (s, e) => _ = ApplyVoice(new JsonObject { ["monitorDefault"] = follow.Checked });
            Span(oc, follow);
            Span(oc, Sub("아래에서 고른 장치에서도 함께 들립니다."));
        }
        var outChecks = new List<Control>();
        var outRows = new List<(string id, TCheck cb)>();
        foreach (var o in outs)
        {
            var cb = new TCheck(o.name + (o.def ? I18n.T(" (기본)") : "")) { Checked = mons.Contains(o.id) };
            outRows.Add((o.id, cb));
            cb.CheckedChanged += (s, e) => _ = ApplyVoice(new JsonObject { ["monitors"] = JsonSerializer.SerializeToNode(outRows.Where(r => r.cb.Checked).Select(r => r.id).ToList()) });
            outChecks.Add(cb);
        }
        // 이름이 긴 장치가 있으면 (예: '4 - BOE105HDR(AMD High Definition Audio Device) (기본)') 두 칸에 넣으면 잘리므로 한 칸
        int widest = outChecks.Count == 0 ? 0 : outChecks.Max(c => TextRenderer.MeasureText(c.Text, T.Cur.Font).Width) + T.Dpi(60);
        if (widest > T.Dpi(380))
            Span(oc, L.Stack(outChecks.ToArray()));
        else
        {
            int half = (outChecks.Count + 1) / 2;
            oc.Body.Controls.Add(L.Stack(outChecks.Take(half).ToArray()), 0, 0); oc.Body.Controls.Add(L.Stack(outChecks.Skip(half).ToArray()), 1, 0);
            oc.Body.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 50); oc.Body.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 50);
        }
        if (mode != "speaker")
        {
            var self = new TCheck("내 목소리도 듣기 (변조 확인용 · 지연이 있음)") { Checked = (bool)st["monitorSelf"] };
            self.CheckedChanged += (s, e) => _ = ApplyVoice(new JsonObject { ["monitorSelf"] = self.Checked });
            Span(oc, self);
            Span(oc, L.Text("내 목소리는 위에서 고른 장치로만 들립니다. Windows 기본 재생 장치로는 보내지 않습니다 — OBS 데스크톱 오디오 · Discord 화면 공유가 그 소리를 다시 잡아 목소리가 두 번(울려) 들리기 때문입니다.", true));
        }

        // ── 울림 검사: Windows '이 장치로 듣기'가 켜진 마이크는 목소리를 스피커로도 내보내 방송 · 녹화에서 두 번 들림 ──
        var listen = NamuLabs.SupportCore.ListeningMics(I18n.En);
        if (listen.Count > 0)
        {
            var ec = Card(f, "⚠ 목소리 울림 원인 발견", "Windows 소리 설정에서 '이 장치로 듣기'가 켜진 마이크가 있습니다. 목소리가 스피커로도 나가서 OBS 데스크톱 오디오 · Discord 화면 공유에 한 번 더 들어갑니다.");
            Span(ec, L.Text(string.Join("\n", listen), true));
            var fix = new TButton("녹음 장치 설정 열기"); fix.Click += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("control.exe", "mmsys.cpl,,1") { UseShellExecute = true }); } catch { } };
            Span(ec, L.Row(fix, L.Text("마이크 › 속성 › 듣기 › '이 장치로 듣기' 끄기", true)));
        }

        // ── 5. 사운드보드 ──
        var bc = Card(f, "사운드보드", "폰/태블릿 › 믹서 › 사운드보드와 덱의 '소리 재생' 버튼 · 문서\\TapDeck\\사운드 폴더");
        var toCable = new TCheck("사운드보드를 TapDeck 마이크로 보내기") { Checked = (bool)st["boardToCable"] };
        toCable.CheckedChanged += (s, e) => VoiceMix.Tune(o => o.BoardToCable = toCable.Checked);
        var bv = new TSlider(0, 200, 220) { Value = (int)st["boardVolume"] };
        bv.ValueChanged += (s, e) => VoiceMix.Tune(o => o.BoardVolume = bv.Value);
        var folder = new TButton("사운드 폴더"); folder.Click += (s, e) => Extras.OpenFolder("sounds");
        var tone = new TButton("시험 소리 보내기");
        tone.Click += (s, e) => { if (!VoiceMix.TestTone()) I18n.Box(this, "'Discord 마이크' 모드에서만 됩니다.", Program.AppName); };
        Span(bc, toCable);
        Row(bc, "음량 (마이크로)", bv);
        Row(bc, "", L.Row(folder, tone));

        // ── 6. 음성 변조 ──
        var fc = Card(f, "음성 변조", "기본은 끔 · 마이크 목소리에만 적용 (사운드보드는 그대로)");
        var presets = (st["presets"] as JsonArray).Select(x => (key: (string)x["key"], name: (string)x["name"])).ToList();
        var keys = new List<string> { "off" }; keys.AddRange(presets.Select(p => p.key)); keys.Add("custom");
        var names = new List<object> { "끔 (기본)" }; names.AddRange(presets.Select(p => (object)p.name)); names.Add("사용자 지정");
        string fx = (string)st["fx"];
        var combo = new TCombo(T.Dpi(260), names.ToArray()) { SelectedIndex = Math.Max(0, keys.IndexOf(fx)) };
        combo.SelectedIndexChanged += async (s, e) => { try { await ApplyVoice(new JsonObject { ["fx"] = keys[combo.SelectedIndex] }); } catch { } Reload(); };
        Row(fc, "효과", combo);
        if (fx == "custom")
        {
            var c = st["custom"];
            void Sl(string label, string key, int min, int max, Func<int, string> fmt, Action<VoiceFxParams, int> set)
            {
                var sl = new TSlider(min, max, 260) { Value = (int)c[key], Format = fmt };
                sl.ValueChanged += (s, e) => VoiceMix.Tune(o => set(o.Custom ??= new VoiceFxParams(), sl.Value));
                Row(fc, label, sl);
            }
            Sl("음높이", "pitch", -12, 12, v => (v > 0 ? "+" : "") + v + I18n.T(" 반음"), (p, v) => p.Pitch = v);
            Sl("로봇", "robot", 0, 100, v => v + "%", (p, v) => p.Robot = v);
            Sl("로봇 주파수", "robotHz", 20, 600, v => v + " Hz", (p, v) => p.RobotHz = v);
            Sl("메아리", "echo", 0, 100, v => v + "%", (p, v) => p.Echo = v);
            Sl("메아리 간격", "echoMs", 60, 900, v => v + " ms", (p, v) => p.EchoMs = v);
            Sl("메아리 되울림", "echoFeedback", 0, 90, v => v + "%", (p, v) => p.EchoFeedback = v);
            Sl("울림 (잔향)", "reverb", 0, 100, v => v + "%", (p, v) => p.Reverb = v);
            Sl("찌그러짐", "drive", 0, 100, v => v + "%", (p, v) => p.Drive = v);
            Sl("저음 자르기", "lowCut", 0, 2000, v => v == 0 ? I18n.T("안 함") : v + " Hz", (p, v) => p.LowCut = v);
            Sl("고음 자르기", "highCut", 0, 16000, v => v == 0 ? I18n.T("안 함") : v + " Hz", (p, v) => p.HighCut = v);
            Sl("음량", "gain", 0, 200, v => v + "%", (p, v) => p.Gain = v);
        }
        Span(fc, Sub("모든 효과는 실시간 소리 처리라 음성 합성(TTS)이 필요하지 않습니다. 다른 사람 목소리처럼 바꾸는 AI 음성 변환은 음성 합성 모델이 필요해서 넣지 않았습니다. 음높이를 바꾸면 소리가 약 20ms 늦어집니다."));

        // 레벨 · 진행 상태 (이 페이지가 보이는 동안만)
        var timer = new System.Windows.Forms.Timer { Interval = 120 };
        int tick = 0;
        timer.Tick += (s, e) =>
        {
            if (outBar.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
            var lv = VoiceMix.Levels();
            foreach (var (id, bar) in meters) bar.Value = lv.GetValueOrDefault(id);
            outBar.Value = lv.GetValueOrDefault("out");
            if (++tick % 8 == 0) SetState();
        };
        f.Disposed += (s, e) => { timer.Stop(); timer.Dispose(); };
        timer.Start();
    }
}
