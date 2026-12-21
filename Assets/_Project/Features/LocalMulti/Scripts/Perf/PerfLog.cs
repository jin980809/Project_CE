using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// PC 한 대의 성능 기록과, 그것을 표로 바꾸는 계산. 측정 방법(Unity·Mirror)은 모르고 숫자만 받는다(<see cref="PerfRecorder"/>가 넣음).
    /// 표만 보고 원인을 가릴 수 있게 "평균"보다 "느린 5%·1%"와 "인원별 차이"를 앞에 둔다.
    /// </summary>
    public sealed class PerfLog
    {
        public const float SpikeMs = 50f;
        private const int MaxSpikes = 2000, MaxEvents = 80;
        private const int TimelineRows = 30, SpikeRows = 12, MessageRows = 15, MarkerRows = 20;
        private const string Split = "\n<<<DETAIL>>>\n";

        /// <summary>1초 동안의 값.</summary>
        public sealed class Second
        {
            public float Time;
            public int Players, Animals, NetObjects, Collections;
            public bool Loading, Focused = true;
            public long SentBytes, ReceivedBytes;
            public float MemoryMb, GraphicsMb, AllocatedKb, NetworkMs;
            public float DrawCalls, Triangles;
            /// <summary>참가자 = 방장까지 왕복 ms, 방장 = 가장 느린 참가자. 모르면 음수.</summary>
            public float RttMs = -1f;
            public string Place = "";
            public int Frames;
            public float SumMs, WorstMs;
            public int TimingFrames;
            public float MainMs, WaitMs, RenderMs, GpuMs;
        }

        private struct Spike
        {
            public float Time, Ms;
            public int Players;
            public bool Collected, Loading, Focused;
            public string Place;
        }

        private sealed class Traffic
        {
            public long Out, OutBytes, In, InBytes;
        }

        private sealed class Tally
        {
            public double Sum;
            public float Worst;
            public int Count;

            public float Average => Count > 0 ? (float)(Sum / Count) : 0f;

            public void Add(float value)
            {
                Sum += value;
                Count++;
                Worst = Math.Max(Worst, value);
            }
        }

        /// <summary>표의 이름. 방장 / 참가자 1 …</summary>
        public string Who = "이 PC";
        public bool IsHost;
        /// <summary>PC 사양·빌드 종류 같은 설명 줄.</summary>
        public readonly List<string> Facts = new List<string>();
        /// <summary>그래픽카드 이름(한눈에 보기 표).</summary>
        public string Gpu = "";
        /// <summary>방장이 먼저 시작한 만큼의 시간.</summary>
        public float Offset;
        /// <summary>이 PC에서 섬을 만드는 데 걸린 시간(초). 모르면 음수.</summary>
        public float IslandSeconds = -1f;

        private readonly List<float> _frames = new List<float>();
        private readonly List<int> _frameSeconds = new List<int>();
        private readonly List<Second> _seconds = new List<Second>();
        private readonly List<Spike> _spikes = new List<Spike>();
        private readonly List<string> _events = new List<string>();
        private readonly Dictionary<string, Traffic> _traffic = new Dictionary<string, Traffic>();
        private readonly Dictionary<string, Tally> _markers = new Dictionary<string, Tally>();
        private readonly SortedDictionary<string, Tally> _pings = new SortedDictionary<string, Tally>(StringComparer.Ordinal);

        public Second Now { get; private set; } = new Second();

        // ---- 넣기 ----

        public void Frame(float ms, bool collected)
        {
            Now.Frames++;
            Now.SumMs += ms;
            Now.WorstMs = Math.Max(Now.WorstMs, ms);
            _frames.Add(ms);
            _frameSeconds.Add(_seconds.Count);
            if (ms >= SpikeMs && _spikes.Count < MaxSpikes)
                _spikes.Add(new Spike { Time = Now.Time, Ms = ms, Players = Now.Players, Collected = collected, Loading = Now.Loading, Focused = Now.Focused, Place = Now.Place });
        }

        public void Timing(float main, float wait, float render, float gpu)
        {
            Now.TimingFrames++;
            Now.MainMs += main;
            Now.WaitMs += wait;
            Now.RenderMs += render;
            Now.GpuMs += gpu;
        }

        /// <summary>지금 초를 닫고 다음 초를 연다. 상태(인원·위치 등)는 다음 초로 이어진다.</summary>
        public void NextSecond(float time)
        {
            var last = Now;
            if (last.Frames > 0) _seconds.Add(last);
            Now = new Second { Time = time, Players = last.Players, Loading = last.Loading, Focused = last.Focused, Place = last.Place };
        }

        public void Event(float time, string text)
        {
            if (_events.Count < MaxEvents) _events.Add(Clock(time) + " " + text);
        }

        public void Message(string name, int bytes, int count, bool sent)
        {
            if (!_traffic.TryGetValue(name, out var t)) _traffic.Add(name, t = new Traffic());
            if (sent)
            {
                t.Out += count;
                t.OutBytes += (long)bytes * count;
            }
            else
            {
                t.In += count;
                t.InBytes += (long)bytes * count;
            }
        }

        public void Mark(string name, float ms) => Add(_markers, name, ms);

        public void Rtt(string who, float ms) => Add(_pings, who, ms);

        private static void Add(IDictionary<string, Tally> to, string name, float value)
        {
            if (!to.TryGetValue(name, out var tally)) to.Add(name, tally = new Tally());
            tally.Add(value);
        }

        // ---- 계산 ----

        private struct Stats
        {
            public int Count;
            public float Average, Median, P95, P99, Worst;
            public int Over33, Over50, Over100;
            public float Fps => Average > 0f ? 1000f / Average : 0f;
        }

        private static Stats StatsOf(List<float> ms)
        {
            var s = new Stats { Count = ms.Count };
            if (ms.Count == 0) return s;
            var sorted = new List<float>(ms);
            sorted.Sort();
            double sum = 0;
            foreach (float v in sorted)
            {
                sum += v;
                if (v > 33.4f) s.Over33++;
                if (v >= SpikeMs) s.Over50++;
                if (v >= 100f) s.Over100++;
            }
            s.Average = (float)(sum / sorted.Count);
            s.Median = At(sorted, .5f);
            s.P95 = At(sorted, .95f);
            s.P99 = At(sorted, .99f);
            s.Worst = sorted[sorted.Count - 1];
            return s;
        }

        private static float At(List<float> sorted, float part) => sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * part))];

        private List<float> FramesWhere(Func<Second, bool> use)
        {
            var picked = _seconds.Select(use).ToArray();
            var list = new List<float>();
            for (int i = 0; i < _frames.Count; i++)
                if (_frameSeconds[i] < picked.Length && picked[_frameSeconds[i]]) list.Add(_frames[i]);
            return list;
        }

        // 섬을 만드는 중이거나 창이 뒤에 있던 시간은 플레이 성능이 아니라서 뺀다.
        // 거의 내내 창이 뒤에 있었으면(한 PC에서 창 여러 개) 뺄 수 없어 넣고, 그렇다고 적는다.
        private Func<Second, bool> Usable(out bool background)
        {
            int playing = _seconds.Count(s => !s.Loading), focused = _seconds.Count(s => !s.Loading && s.Focused);
            bool any = background = playing > 0 && focused < playing * .3f;
            return s => !s.Loading && (any || s.Focused);
        }

        private static float PerFrame(IEnumerable<Second> seconds, Func<Second, float> sum)
        {
            float total = 0f;
            int frames = 0;
            foreach (var s in seconds)
            {
                total += sum(s);
                frames += s.TimingFrames;
            }
            return frames > 0 ? total / frames : 0f;
        }

        private static float Duration(IEnumerable<Second> seconds) => (float)(seconds.Sum(s => (double)s.SumMs) / 1000.0);

        private static float KbPerSecond(List<Second> seconds, Func<Second, long> bytes)
        {
            float time = Duration(seconds);
            return time > 0f ? (float)(seconds.Sum(s => (double)bytes(s)) / 1024.0 / time) : 0f;
        }

        private static float Mean(IEnumerable<float> values)
        {
            var known = values.Where(v => v > 0f).ToList();
            return known.Count > 0 ? known.Average() : 0f;
        }

        /// <summary>
        /// 무엇이 프레임을 붙잡는지. 인원·장소가 바뀐 기록을 통째로 평균 내면 병목이 묻히므로, 1초마다 가려 가장 많은 것을 고른다.
        /// </summary>
        private static string Bottleneck(List<Second> seconds)
        {
            var known = seconds.Where(s => s.TimingFrames > 0 && s.Frames > 0).ToList();
            if (known.Count == 0) return "모름";
            var most = known.GroupBy(BottleneckOf).OrderByDescending(g => g.Count()).First();
            return most.Key + " " + (most.Count() * 100 / known.Count).ToString(CultureInfo.InvariantCulture) + "%";
        }

        // GPU가 밀리면 메인 스레드 시간에 GPU를 기다린 시간이 섞이므로 GPU를 먼저 본다.
        private static string BottleneckOf(Second s)
        {
            float near = s.SumMs / s.Frames * .85f * s.TimingFrames;
            if (s.GpuMs >= near) return "GPU";
            if (s.MainMs >= near) return s.GpuMs <= 0f ? "CPU 또는 GPU(GPU 값 없음)" : "CPU";
            return s.RenderMs >= near ? "렌더 스레드" : "없음(대기)";
        }

        // 앞쪽 3분의 1은 처음 불러오는 에셋이 섞여 뺀다. 1분에 늘어난 MB(최소제곱).
        private static float MemoryGrowth(List<Second> seconds)
        {
            var known = seconds.Skip(seconds.Count / 3).Where(s => s.MemoryMb > 0f).ToList();
            if (known.Count < 60) return 0f;
            double mx = known.Average(s => (double)s.Time), my = known.Average(s => (double)s.MemoryMb), up = 0, down = 0;
            foreach (var s in known)
            {
                up += (s.Time - mx) * (s.MemoryMb - my);
                down += (s.Time - mx) * (s.Time - mx);
            }
            return down > 0 ? (float)(up / down * 60.0) : 0f;
        }

        private static IEnumerable<IGrouping<int, Second>> ByPlayers(IEnumerable<Second> seconds) => seconds.GroupBy(s => s.Players).OrderBy(g => g.Key);

        private static float FrameOf(IEnumerable<Second> seconds)
        {
            float ms = 0f;
            int n = 0;
            foreach (var s in seconds)
            {
                ms += s.SumMs;
                n += s.Frames;
            }
            return n > 0 ? ms / n : 0f;
        }

        // ---- 글로 ----

        /// <summary>이 PC의 결과. 앞은 한눈에 보기 표의 한 줄과 판정, 뒤는 자세한 표(<see cref="Merge"/>가 나눠 붙임).</summary>
        public string Build()
        {
            var use = Usable(out bool background);
            var seconds = _seconds.Where(use).ToList();
            var stats = StatsOf(FramesWhere(use));
            return Row(seconds, stats) + "\n" + Verdict(seconds, stats, background) + Split + Detail(seconds, stats, background, use);
        }

        private static float Minutes(List<Second> seconds) => Math.Max(1f / 60f, Duration(seconds) / 60f);

        private string Row(List<Second> seconds, Stats s)
        {
            float rtt = _pings.Count > 0 ? _pings.Values.Max(p => p.Average) : -1f;
            return "| " + string.Join(" | ", Cell(Who), Cell(Gpu), N(s.Fps, 0), N(s.Average), N(s.P95), N(s.P99), N(s.Worst, 0), N(s.Over50 / Minutes(seconds), 1),
                Known(PerFrame(seconds, x => x.MainMs)), Known(PerFrame(seconds, x => x.GpuMs)), Bottleneck(seconds),
                rtt >= 0f ? N(rtt, 0) : "-", N(KbPerSecond(seconds, x => x.SentBytes), 1), N(KbPerSecond(seconds, x => x.ReceivedBytes), 1),
                Known(seconds.Count > 0 ? seconds.Max(x => x.MemoryMb) : 0f, 0), IslandSeconds >= 0f ? N(IslandSeconds, 1) : "-") + " |";
        }

        private string Verdict(List<Second> seconds, Stats s, bool background)
        {
            if (s.Count == 0) return "- **" + Who + "**: 플레이 중 기록이 없음";
            var lines = new List<string>();
            float minutes = Minutes(seconds);
            string grade = s.P95 <= 16.7f ? "좋음" : s.P95 <= 33.4f ? "보통" : "나쁨";
            lines.Add($"프레임 {grade} (느린 5% 경계 {N(s.P95)}ms, 평균 {N(s.Fps, 0)}fps), 병목 {Bottleneck(seconds)}");
            if (s.Over50 / minutes > 1f) lines.Add($"끊김 잦음: {N(SpikeMs, 0)}ms 넘는 프레임이 1분에 {N(s.Over50 / minutes, 1)}번");
            var groups = ByPlayers(seconds).Where(g => g.Count() >= 20).ToList();
            if (groups.Count >= 2)
            {
                var few = groups[0];
                var many = groups[groups.Count - 1];
                float a = FrameOf(few), b = FrameOf(many);
                string much = b - a > Math.Max(2f, a * .25f) ? " → 인원이 늘면 느려짐" : " → 인원 영향 작음";
                lines.Add($"인원 {few.Key}명 {N(a)}ms → {many.Key}명 {N(b)}ms{much} (있던 장소도 다를 수 있음)");
            }
            else lines.Add("인원별 비교 불가(20초 넘게 있던 인원 수가 한 가지뿐)");
            foreach (var p in _pings.Where(p => p.Value.Average > 150f)) lines.Add($"지연 큼: {p.Key} 평균 {N(p.Value.Average, 0)}ms");
            float growth = MemoryGrowth(seconds);
            if (growth > 20f) lines.Add($"메모리가 계속 늘어남: 1분에 {N(growth, 0)}MB");
            if (background) lines.Add("주의: 창이 거의 뒤에 있었음. 프레임 값은 참고만");
            if (minutes < 2f) lines.Add("주의: 플레이 기록이 2분보다 짧음");
            return "- **" + Who + "**\n" + string.Join("\n", lines.Select(l => "  - " + l));
        }

        private string Detail(List<Second> seconds, Stats all, bool background, Func<Second, bool> use)
        {
            var t = new StringBuilder();
            t.AppendLine("## " + Who).AppendLine();
            foreach (string fact in Facts) t.AppendLine("- " + fact);
            t.AppendLine($"- 기록 {Clock(Duration(_seconds))}, 그중 표에 쓴 플레이 {Clock(Duration(seconds))} (섬 만드는 중 {_seconds.Count(s => s.Loading)}초 뺌, 창이 뒤에 있던 {_seconds.Count(s => !s.Loading && !s.Focused)}초 {(background ? "는 거의 내내라 넣음" : "뺌")})");
            t.AppendLine($"- 프레임 {all.Count}개: 가운데 {N(all.Median)}ms, 33ms 넘음 {all.Over33}개, 50ms 넘음 {all.Over50}개, 100ms 넘음 {all.Over100}개");

            AddPlayers(t, seconds, use);
            AddTimeline(t);
            AddSpikes(t);
            if (_events.Count > 0)
            {
                t.AppendLine().AppendLine("### 있었던 일").AppendLine();
                foreach (string e in _events) t.AppendLine("- " + e);
            }
            AddMarkers(t);
            AddTraffic(t);
            if (_pings.Count > 0)
            {
                Head(t, "### 지연(왕복)", "누구", "평균 ms", "최악 ms");
                foreach (var p in _pings) Line(t, Cell(p.Key), N(p.Value.Average, 0), N(p.Value.Worst, 0));
            }
            if (seconds.Count > 0)
                t.AppendLine().AppendLine($"메모리: 시작 {N(seconds[0].MemoryMb, 0)}MB, 가장 많을 때 {N(seconds.Max(s => s.MemoryMb), 0)}MB, 끝 {N(seconds[seconds.Count - 1].MemoryMb, 0)}MB, 그래픽 {Known(seconds.Max(s => s.GraphicsMb), 0)}MB, 뒷부분 증가 1분에 {N(MemoryGrowth(seconds), 1)}MB");
            return t.ToString();
        }

        private void AddPlayers(StringBuilder t, List<Second> seconds, Func<Second, bool> use)
        {
            Head(t, "### 인원별", "인원", "시간", "fps", "평균 ms", "느린 5%", "느린 1%", "CPU 메인", "화면 내보내기 대기", "렌더", "GPU", "병목", "서버 통신 ms", "보냄 KB/s", "받음 KB/s", "동물");
            foreach (var group in ByPlayers(seconds))
            {
                var list = group.ToList();
                var s = StatsOf(FramesWhere(x => use(x) && x.Players == group.Key));
                Line(t, group.Key.ToString(), Clock(Duration(list)), N(s.Fps, 0), N(s.Average), N(s.P95), N(s.P99),
                    Known(PerFrame(list, x => x.MainMs)), Known(PerFrame(list, x => x.WaitMs)), Known(PerFrame(list, x => x.RenderMs)), Known(PerFrame(list, x => x.GpuMs)), Bottleneck(list),
                    Known(Mean(list.Select(x => x.NetworkMs))), N(KbPerSecond(list, x => x.SentBytes), 1), N(KbPerSecond(list, x => x.ReceivedBytes), 1), N((float)list.Average(x => x.Animals), 0));
            }
        }

        // 모든 PC가 같은 시각을 쓴다. 섬 만드는 중·창이 뒤에 있던 때도 넣어 흐름이 끊기지 않게 한다.
        private void AddTimeline(StringBuilder t)
        {
            int step = 10;
            float end = _seconds.Count > 0 ? _seconds[_seconds.Count - 1].Time : 0f;
            while ((end - Offset) / step > TimelineRows) step += 10;
            Head(t, $"### 시간 흐름 ({step}초마다)", "시각", "인원", "평균 ms", "최악 ms", "CPU 메인", "GPU", "지연 ms", "보냄 KB/s", "받음 KB/s", "메모리 MB", "GC 횟수", "할당 KB/프레임", "드로우콜", "삼각형 만", "동물", "네트워크 물체", "위치", "비고");
            foreach (var group in _seconds.GroupBy(s => (int)(s.Time / step)).OrderBy(g => g.Key))
            {
                var list = group.ToList();
                var last = list[list.Count - 1];
                float rtt = list.Max(s => s.RttMs);
                Line(t, Clock(group.Key * step), last.Players.ToString(), N(FrameOf(list)), N(list.Max(s => s.WorstMs), 0),
                    Known(PerFrame(list, s => s.MainMs)), Known(PerFrame(list, s => s.GpuMs)), rtt >= 0f ? N(rtt, 0) : "-",
                    N(KbPerSecond(list, s => s.SentBytes), 1), N(KbPerSecond(list, s => s.ReceivedBytes), 1), Known(last.MemoryMb, 0),
                    list.Sum(s => s.Collections).ToString(), Known(list.Sum(s => s.AllocatedKb) / Math.Max(1, list.Sum(s => s.Frames)), 1),
                    Known(Mean(list.Select(s => s.DrawCalls)), 0), Known(Mean(list.Select(s => s.Triangles)) / 10000f, 0), last.Animals.ToString(), last.NetObjects.ToString(), last.Place,
                    Note(list.Any(s => s.Loading), list.Any(s => !s.Focused)));
            }
        }

        private void AddSpikes(StringBuilder t)
        {
            Head(t, $"### 끊긴 순간 ({N(SpikeMs, 0)}ms 넘음 모두 {_spikes.Count}번, 그중 큰 것)", "시각", "ms", "인원", "메모리 정리(GC)", "위치", "비고");
            foreach (var s in _spikes.OrderBy(s => s.Loading).ThenByDescending(s => s.Ms).Take(SpikeRows))
                Line(t, Clock(s.Time), N(s.Ms, 0), s.Players.ToString(), s.Collected ? "있음" : "", s.Place, Note(s.Loading, !s.Focused));
        }

        private static string Note(bool loading, bool behind) => ((loading ? "섬 만드는 중 " : "") + (behind ? "창이 뒤에 있음" : "")).Trim();

        private void AddMarkers(StringBuilder t)
        {
            if (_markers.Count == 0) return;
            // 평소에 무거운 것과 가끔 튀는 것을 모두 남긴다.
            var heavy = _markers.OrderByDescending(m => m.Value.Average).Take(MarkerRows);
            var bursts = _markers.OrderByDescending(m => m.Value.Worst).Take(MarkerRows / 2);
            Head(t, "### 어디에 시간을 썼나 (안쪽 포함, 서로 겹침)", "이름", "평균 ms", "최악 ms");
            foreach (var m in heavy.Union(bursts).Where(m => m.Value.Worst >= .05f)) Line(t, Cell(m.Key), N(m.Value.Average, 3), N(m.Value.Worst));
        }

        private void AddTraffic(StringBuilder t)
        {
            if (_traffic.Count == 0) return;
            float time = Math.Max(1f, Duration(_seconds));
            Head(t, "### 메시지 종류별 통신 (큰 순서)", "이름", "보냄 개/s", "보냄 KB/s", "받음 개/s", "받음 KB/s");
            foreach (var m in _traffic.OrderByDescending(m => m.Value.OutBytes + m.Value.InBytes).Take(MessageRows))
                Line(t, Cell(m.Key), N(m.Value.Out / time, 1), N(m.Value.OutBytes / 1024f / time), N(m.Value.In / time, 1), N(m.Value.InBytes / 1024f / time));
            if (IsHost) t.AppendLine().AppendLine("방장의 메시지 표에는 자기 자신과 주고받은 것도 들어 있다. 실제로 밖으로 나간 양은 인원별 표의 보냄·받음을 본다.");
        }

        /// <summary>여러 PC의 결과(<see cref="Build"/>)를 파일 하나로 합친다. 첫 번째가 방장이다.</summary>
        public static string Merge(string title, IEnumerable<string> facts, IEnumerable<string> packages, IEnumerable<string> notes)
        {
            var rows = new List<string>();
            var verdicts = new List<string>();
            var details = new List<string>();
            foreach (string package in packages)
            {
                int cut = package.IndexOf(Split, StringComparison.Ordinal);
                if (cut < 0) continue;
                string head = package.Substring(0, cut);
                int line = head.IndexOf('\n');
                rows.Add(line < 0 ? head : head.Substring(0, line));
                if (line >= 0) verdicts.Add(head.Substring(line + 1));
                details.Add(package.Substring(cut + Split.Length));
            }
            var t = new StringBuilder();
            t.AppendLine("# " + title).AppendLine();
            foreach (string fact in facts) t.AppendLine("- " + fact);
            Head(t, "## 한눈에 보기", "PC", "그래픽카드", "fps", "평균 ms", "느린 5%", "느린 1%", "최악 ms", "끊김/분", "CPU 메인", "GPU", "병목", "지연 ms", "보냄 KB/s", "받음 KB/s", "메모리 MB", "섬 로딩 초");
            foreach (string row in rows) t.AppendLine(row);
            t.AppendLine().AppendLine("## 자동 판정").AppendLine();
            foreach (string v in verdicts) t.AppendLine(v);
            foreach (string note in notes) t.AppendLine("- " + note);
            t.AppendLine().AppendLine("## 읽는 법").AppendLine();
            t.AppendLine("- 느린 5%·1%: 프레임을 느린 순서로 세웠을 때 그 경계의 시간. 16.7ms 이하 = 60fps, 33.3ms 이하 = 30fps");
            t.AppendLine($"- 끊김: {N(SpikeMs, 0)}ms 넘게 걸린 프레임. 1분에 1번 이하가 목표");
            t.AppendLine("- 병목 GPU = 그래픽 품질을 줄여야 함, CPU = 코드·동물 수를 줄여야 함, 없음 = 수직동기 등으로 쉬는 중이라 여유 있음. %는 그 병목이었던 시간의 비율");
            t.AppendLine("- CPU 메인에는 GPU를 기다린 시간이 섞일 수 있다. -는 이 PC에서 값을 주지 않음");
            t.AppendLine("- 방장만 느리면 서버 일(동물·판정·보내기), 모두 느리면 화면이나 물체 수, 한 명만 느리면 그 PC 사양이나 있던 곳을 의심한다");
            t.AppendLine("- 지연 목표 100ms 이하, 150ms 넘으면 문제. 위치는 (x, 높이, z). 시각은 방장이 시작한 때부터라 모든 PC가 같다").AppendLine();
            foreach (string detail in details) t.AppendLine(detail);
            return t.ToString().Replace("\r\n", "\n");
        }

        /// <summary>1:05 꼴.</summary>
        public static string Clock(float seconds)
        {
            int s = Math.Max(0, (int)seconds);
            return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        private static void Head(StringBuilder t, string title, params string[] columns)
        {
            t.AppendLine().AppendLine(title).AppendLine();
            Line(t, columns);
            Line(t, columns.Select(c => "---").ToArray());
        }

        private static void Line(StringBuilder t, params string[] cells) => t.AppendLine("| " + string.Join(" | ", cells) + " |");
        private static string Cell(string text) => (text ?? "").Replace("|", "/").Replace("\n", " ");
        private static string N(float value, int digits = 2) => value.ToString("F" + digits, CultureInfo.InvariantCulture);
        private static string Known(float value, int digits = 2) => value > 0f ? N(value, digits) : "-";
    }
}
