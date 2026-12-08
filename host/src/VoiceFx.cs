namespace PcLink;

/// <summary>음성 변조 값 (사용자 지정 · 프리셋이 채움)</summary>
public sealed class VoiceFxParams
{
    /// <summary>음높이 반음 -12 ~ +12</summary>
    public int Pitch { get; set; }
    /// <summary>로봇 (링 변조) 세기 0~100 · 주파수 20~600 Hz</summary>
    public int Robot { get; set; }
    public int RobotHz { get; set; } = 60;
    /// <summary>메아리: 지연 ms (60~900) · 되울림 0~90 · 섞기 0~100</summary>
    public int EchoMs { get; set; } = 300;
    public int EchoFeedback { get; set; } = 35;
    public int Echo { get; set; }
    /// <summary>울림 (잔향) 0~100</summary>
    public int Reverb { get; set; }
    /// <summary>찌그러짐 0~100</summary>
    public int Drive { get; set; }
    /// <summary>저음 자르기 / 고음 자르기 (Hz, 0 = 안 함)</summary>
    public int LowCut { get; set; }
    public int HighCut { get; set; }
    /// <summary>출력 음량 0~200 (%)</summary>
    public int Gain { get; set; } = 100;

    public VoiceFxParams Clone() => (VoiceFxParams)MemberwiseClone();
}

/// <summary>
/// 음성 변조 (48 kHz 스테레오 float · 목소리는 모노로 합쳐 처리 후 두 채널에 같게).
/// 순서: 저음/고음 자르기 → 음높이(지연선 두 개 교차) → 로봇(링 변조) → 찌그러짐 → 메아리 → 울림 → 음량.
/// 음성 합성(TTS) 이 필요한 효과는 없다.
/// </summary>
public sealed class VoiceFx
{
    readonly int _rate;
    volatile VoiceFxParams _p = new();
    bool _active;
    // 음높이
    readonly float[] _pb = new float[8192]; int _pw; double _phase; const int Win = 2048;
    // 메아리
    readonly float[] _eb; int _ew;
    // 울림 (Freeverb 축소판)
    readonly float[][] _comb; readonly int[] _ci; readonly float[] _cs; readonly float[][] _ap; readonly int[] _ai;
    // 필터
    NAudio.Dsp.BiQuadFilter _hp, _lp; int _hpHz, _lpHz;
    double _ring;

    public VoiceFx(int rate)
    {
        _rate = rate;
        _eb = new float[rate];
        int[] cl = { 1557, 1617, 1491, 1422 }, al = { 556, 441 };
        _comb = cl.Select(l => new float[l * rate / 44100]).ToArray(); _ci = new int[4]; _cs = new float[4];
        _ap = al.Select(l => new float[l * rate / 44100]).ToArray(); _ai = new int[2];
    }

    public void Set(VoiceFxParams p)
    {
        p = p?.Clone() ?? new VoiceFxParams();
        _active = p.Pitch != 0 || p.Robot > 0 || p.Echo > 0 || p.Reverb > 0 || p.Drive > 0 || p.LowCut > 0 || p.HighCut > 0 || p.Gain != 100;
        if (p.LowCut != _hpHz) { _hpHz = p.LowCut; _hp = p.LowCut > 0 ? NAudio.Dsp.BiQuadFilter.HighPassFilter(_rate, p.LowCut, 0.707f) : null; }
        if (p.HighCut != _lpHz) { _lpHz = p.HighCut; _lp = p.HighCut > 0 ? NAudio.Dsp.BiQuadFilter.LowPassFilter(_rate, Math.Min(p.HighCut, _rate / 2 - 500), 0.707f) : null; }
        _p = p;
    }

    public void Process(float[] buf, int off, int n)
    {
        if (!_active) return;
        var p = _p;
        double ratio = Math.Pow(2, p.Pitch / 12.0);
        // 찌그러짐: 작은 소리는 거의 그대로 크기를 두고 큰 소리만 눌림 (tanh(kx)/k × 보정)
        float drive = 1 + p.Drive * 0.15f, dmake = (1 + p.Drive / 50f) / drive;
        float robot = p.Robot / 100f; double ringStep = 2 * Math.PI * p.RobotHz / _rate;
        int ed = Math.Clamp(p.EchoMs * _rate / 1000, 1, _eb.Length - 1); float efb = p.EchoFeedback / 100f, emix = p.Echo / 100f;
        float rv = p.Reverb / 100f, gain = p.Gain / 100f;
        for (int i = off; i + 1 < off + n; i += 2)
        {
            float x = (buf[i] + buf[i + 1]) * 0.5f;
            if (_hp != null) x = _hp.Transform(x);
            if (_lp != null) x = _lp.Transform(x);
            if (p.Pitch != 0)
            {
                _pb[_pw] = x;
                _phase += 1 - ratio;
                if (_phase < 0) _phase += Win; else if (_phase >= Win) _phase -= Win;
                double d1 = _phase, d2 = (_phase + Win / 2) % Win;
                float g1 = (float)Math.Sin(Math.PI * d1 / Win), g2 = (float)Math.Sin(Math.PI * d2 / Win);
                x = (Tap(d1) * g1 + Tap(d2) * g2) * 1.3f;   // 두 갈래 교차로 줄어드는 만큼 보정
                _pw = (_pw + 1) & (_pb.Length - 1);
            }
            if (robot > 0) { x *= (1 - robot) + robot * (float)Math.Sin(_ring); _ring += ringStep; if (_ring > 2 * Math.PI) _ring -= 2 * Math.PI; }
            if (p.Drive > 0) x = (float)Math.Tanh(x * drive) * dmake;
            if (emix > 0)
            {
                int r = _ew - ed; if (r < 0) r += _eb.Length;
                float e = _eb[r];
                _eb[_ew] = x + e * efb;
                _ew = (_ew + 1) % _eb.Length;
                x += e * emix;
            }
            if (rv > 0) x = x * (1 - rv * 0.3f) + Reverb(x) * rv * 2.2f;
            x = Math.Clamp(x * gain, -1f, 1f);
            buf[i] = buf[i + 1] = x;
        }
    }

    float Tap(double delay)
    {
        double pos = _pw - delay - 1;
        while (pos < 0) pos += _pb.Length;
        int a = (int)pos; float f = (float)(pos - a);
        int b = (a + 1) & (_pb.Length - 1); a &= _pb.Length - 1;
        return _pb[a] * (1 - f) + _pb[b] * f;
    }

    float Reverb(float x)
    {
        float input = x * 0.2f, sum = 0;
        for (int c = 0; c < 4; c++)
        {
            var cb = _comb[c]; float y = cb[_ci[c]];
            _cs[c] = y * 0.6f + _cs[c] * 0.4f;   // 고음 감쇠
            cb[_ci[c]] = input + _cs[c] * 0.84f;
            _ci[c] = (_ci[c] + 1) % cb.Length;
            sum += y;
        }
        for (int a = 0; a < 2; a++)
        {
            var ab = _ap[a]; float bo = ab[_ai[a]];
            float y = -sum + bo; ab[_ai[a]] = sum + bo * 0.5f; _ai[a] = (_ai[a] + 1) % ab.Length; sum = y;
        }
        return sum;
    }
}
