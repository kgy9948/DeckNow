using PcLink.UI;

namespace PcLink;

/// <summary>
/// 'UPnP 로 공유기 포트 자동 열기' 화면 조각: 켜기 (켤 때 경고 창) · 상태 (공유기 · 바깥 주소 · 열린 포트 · 마지막 확인 · 오류) · 확인 버튼.
/// 설정 › 기능 · 권한 과 초기 설정 › 원격 · 네트워크 가 같이 쓴다.
/// </summary>
public static class UpnpUi
{
    /// <summary>켜기 전 경고 (무엇이 열리는지 · 위험 · 되돌리는 법) → '이해했고 켭니다'</summary>
    public static bool Confirm(IWin32Window owner)
    {
        int port = Program.Cfg.Port;
        return LabWarnForm.Confirm(owner, "UPnP 로 공유기 포트 열기 (인터넷에 공개)",
            new[]
            {
                $"공유기(UPnP)에 TCP {port} 를 이 PC 로 여는 매핑을 추가합니다 (설명 'DeckNow' · 기한 1시간 · 20분마다 다시 열기)",
                "인터넷의 누구나 이 PC 의 DeckNow 포트에 접속을 시도할 수 있게 됩니다",
            },
            new[]
            {
                "DeckNow 포트가 인터넷에 공개됩니다. 연결은 암호화되지 않아(HTTP) 같은 경로의 누군가가 화면 · 입력 · 파일 내용을 볼 수 있습니다",
                "페어링(PIN)과 기기 토큰은 그대로 필요합니다. 켜 둔 동안 인터넷에서 오는 페어링은 거절합니다 (페어링은 같은 Wi-Fi 에서)",
                "믿을 수 있는 네트워크(내 집 공유기)에서만 쓰세요. 공용 · 회사 · 학교 네트워크에서는 켜지 마세요",
                "더 안전한 방법: Tailscale 같은 VPN (포트를 열지 않음)",
            },
            new[]
            {
                "여기서 끄거나 DeckNow 를 끝내면 매핑을 지웁니다 · 제거할 때도 지웁니다",
                "DeckNow 가 강제로 끝나도 1시간 뒤 공유기가 스스로 닫고, 다음 시작 때 지웁니다",
                "다른 기기 · 다른 프로그램의 매핑은 건드리지 않습니다",
            },
            "인터넷에서 연결 · 공유기 포트 열기");
    }

    /// <summary>상태 글 (한국어 · 줄마다 번역됨)</summary>
    public static string StatusText()
    {
        var s = Upnp.Now;
        bool on = Upnp.Enabled;
        var lines = new List<string>();
        if (s.Busy) lines.Add("공유기 확인 중…");
        if (s.RouterFound == null && !s.Busy) lines.Add(on ? "곧 공유기를 확인합니다…" : "꺼져 있음 · 공유기에 아무것도 열지 않았습니다");
        else if (s.RouterFound == true)
        {
            lines.Add($"공유기: {s.Router} ({s.LocalIp} 에서 찾음)");
            if (!string.IsNullOrEmpty(s.ExternalIp))
                lines.Add(UpnpMapper.IsPrivate(s.ExternalIp)
                    ? $"바깥 주소: {s.ExternalIp} — 사설 주소입니다 (이중 공유기 · 통신사 공유 IP): 인터넷에서 닿지 않을 수 있습니다"
                    : $"바깥 주소: {s.ExternalIp}");
            lines.Add(s.Mapped.Count > 0 ? "열린 포트: " + string.Join(" · ", s.Mapped) + (s.Permanent ? " (기한 없음 — 공유기가 기한 있는 매핑을 받지 않음)" : $" (기한 {Upnp.LeaseSeconds / 60}분 · {Upnp.RefreshEvery.TotalMinutes:0}분마다 다시 열기)")
                                     : on ? "열린 포트: 없음" : "열린 포트: 없음 (꺼져 있음)");
        }
        if (!string.IsNullOrEmpty(s.Error)) lines.AddRange(s.Error.Split('\n').Select(e => "⚠ " + I18n.T(e)));
        if (s.LastRefresh != null) lines.Add($"마지막 확인: {s.LastRefresh:yyyy-MM-dd HH:mm:ss}");
        if (on && Upnp.ActiveExternalIp is { } wan)
            lines.Add($"밖에서: 폰/태블릿을 같은 Wi-Fi 에서 한 번 연결해 두면 밖에서는 {wan} 로 자동 전환합니다 · 또는 앱 '주소로 연결' 에 {wan} · 포트 {Program.Cfg.Port}");
        return string.Join("\n", lines);
    }

    /// <summary>켜기 · 상태 · 버튼 묶음 (카드에 Span 으로 넣음)</summary>
    public static Control Build(IWin32Window owner, int width)
    {
        var on = new TCheck("UPnP 로 공유기 포트 자동 열기") { Checked = Upnp.Enabled };
        var status = L.Text("", true, width); status.Tag = "sub";
        var refresh = new TButton("공유기 확인", BtnKind.Normal, "\uE72C");
        var note = L.Text(I18n.T($"열리는 포트: TCP {Program.Cfg.Port} (화면 · 입력 · 덱 · 파일이 모두 이 포트 하나) · 검색용 UDP {Program.Cfg.DiscoveryPort} 는 같은 네트워크용이라 열지 않습니다. 켜면 경고 창이 먼저 뜹니다."), true, width);
        note.Tag = "sub";
        void Show()
        {
            if (status.IsDisposed) return;
            status.Text = I18n.T(StatusText());
            refresh.Text = I18n.T(Upnp.Enabled ? "지금 다시 열기" : "공유기 확인 (읽기만)");
            refresh.Enabled = !Upnp.Now.Busy;
            if (on.Checked != Upnp.Enabled) on.Checked = Upnp.Enabled;
        }
        on.CheckedChanged += (s, e) =>
        {
            if (on.Checked == Upnp.Enabled) return;
            if (on.Checked && !Confirm(owner)) { on.Checked = false; return; }
            Upnp.SetEnabled(on.Checked);
            Show();
        };
        refresh.Click += (s, e) => { refresh.Enabled = false; Task.Run(() => { try { Upnp.Refresh(); } catch (Exception ex) { Log.Write("UPnP 확인 오류: " + ex.Message); } }); };
        Action changed = () => { try { if (!status.IsDisposed && status.IsHandleCreated) status.BeginInvoke(new Action(Show)); } catch { } };
        Upnp.Changed += changed;
        status.Disposed += (s, e) => Upnp.Changed -= changed;
        Show();
        var box = L.Stack(on, status, refresh, note);
        refresh.Margin = new Padding(0, T.Dpi(4), 0, T.Dpi(4));
        return box;
    }
}
