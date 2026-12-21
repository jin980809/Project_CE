using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace ProjectCE.Editor.Performance
{
    /// <summary>
    /// Play 중 메인 스레드가 시간을 어디에 쓰는지 Profiler 기록에서 읽어 표로 만드는 메뉴.
    /// 게임 CPU 시간에는 GPU·다른 스레드를 기다린 시간도 들어 있어서, 기다림과 실제로 일한 시간을 나눠 보여 준다.
    /// Profiler를 켜면 아주 짧은 함수가 많이 불리는 곳은 실제보다 크게 나온다. 서로 비교하는 용도로만 쓴다.
    /// </summary>
    public static class CpuCostReport
    {
        private const string MenuPath = "ProjectCE/Test/게임 CPU 측정";
        // 메뉴를 누른 직후의 흔들림을 버리는 프레임, 재는 프레임, 그중 실제로 읽는 간격(다 읽으면 에디터가 오래 멈춘다).
        private const int SkipFrames = 60, RecordFrames = 150, ReadEvery = 3;
        private const double TimeoutSeconds = 30;
        private const int TopRows = 25, TreeDepth = 6;
        private const float TreeMinimum = .1f, RowMinimum = .01f;

        private sealed class Cost
        {
            public float Self, Total, Worst, Calls, Garbage;
        }

        private sealed class Node
        {
            public string Name;
            public int Depth;
            public float Total;
            public readonly Dictionary<string, Node> Children = new Dictionary<string, Node>();
        }

        private static int _startFrame;
        private static double _startTime;
        private static bool _running, _wasEnabled, _wasEditor;

        [MenuItem(MenuPath)]
        private static void Begin()
        {
            if (ProfilerDriver.deepProfiling)
            {
                Debug.LogWarning("[CpuCost] Deep Profile이 켜져 있으면 값이 크게 틀어집니다. Profiler 창에서 끄고 다시 눌러 주세요.");
                return;
            }
            _wasEnabled = ProfilerDriver.enabled;
            _wasEditor = ProfilerDriver.profileEditor;
            ProfilerDriver.profileEditor = false;
            ProfilerDriver.enabled = true;
            _startFrame = ProfilerDriver.lastFrameIndex;
            _startTime = EditorApplication.timeSinceStartup;
            _running = true;
            EditorApplication.update += Tick;
            Debug.Log("[CpuCost] 게임 CPU를 재는 중입니다. 몇 초 동안 시점을 움직이지 마세요.");
        }

        [MenuItem(MenuPath, true)]
        private static bool CanBegin() => EditorApplication.isPlaying && !EditorApplication.isPaused && !_running;

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                End();
                Debug.LogWarning("[CpuCost] Play가 끝나 측정을 그만뒀습니다.");
                return;
            }
            int last = ProfilerDriver.lastFrameIndex;
            bool enough = last - _startFrame >= SkipFrames + RecordFrames;
            if (!enough && EditorApplication.timeSinceStartup - _startTime < TimeoutSeconds) return;
            End();
            // 맨 끝 프레임은 아직 다 적히지 않았을 수 있어 뺀다.
            int from = Mathf.Max(ProfilerDriver.firstFrameIndex, Mathf.Max(_startFrame + SkipFrames, last - RecordFrames));
            try { Write(from, last - 1); }
            catch (Exception e) { Debug.LogException(e); }
        }

        private static void End()
        {
            EditorApplication.update -= Tick;
            _running = false;
            ProfilerDriver.enabled = _wasEnabled;
            ProfilerDriver.profileEditor = _wasEditor;
        }

        private static void Write(int from, int to)
        {
            var costs = new Dictionary<string, Cost>();
            var tree = new Node { Name = "PlayerLoop" };
            var loops = new List<float>();
            for (int frame = from; frame <= to; frame += ReadEvery)
            {
                using (var view = ProfilerDriver.GetHierarchyFrameDataView(frame, 0,
                    HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnDontSort, false))
                {
                    if (view == null || !view.valid) continue;
                    var inFrame = new Dictionary<string, float>();
                    var top = new List<int>();
                    view.GetItemChildren(view.GetRootItemID(), top);
                    foreach (int item in top)
                    {
                        if (view.GetItemName(item) != "PlayerLoop") continue;
                        loops.Add(view.GetItemColumnDataAsFloat(item, HierarchyFrameDataView.columnTotalTime));
                        Read(view, item, tree, costs, inFrame, new HashSet<string>());
                    }
                    foreach (var pair in inFrame) costs[pair.Key].Worst = Mathf.Max(costs[pair.Key].Worst, pair.Value);
                }
            }
            if (loops.Count == 0)
            {
                Debug.LogError("[CpuCost] Profiler 기록을 읽지 못했습니다. Profiler 창을 한 번 열었다가 다시 눌러 주세요.");
                return;
            }

            string report = Report(costs, tree, loops);
            // Logs/는 git에서 제외된 폴더라 측정 기록이 커밋에 섞이지 않는다.
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/CpuCost"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".md");
            File.WriteAllText(path, report, new UTF8Encoding(false));
            EditorGUIUtility.systemCopyBuffer = report;
            Debug.Log("[CpuCost] 측정이 끝나 결과를 클립보드에 복사했습니다. " + path);
        }

        private static void Read(HierarchyFrameDataView view, int item, Node node, Dictionary<string, Cost> costs, Dictionary<string, float> inFrame, HashSet<string> above)
        {
            string name = view.GetItemName(item);
            float total = view.GetItemColumnDataAsFloat(item, HierarchyFrameDataView.columnTotalTime);
            node.Total += total;
            if (!costs.TryGetValue(name, out var cost)) costs.Add(name, cost = new Cost());
            cost.Self += view.GetItemColumnDataAsFloat(item, HierarchyFrameDataView.columnSelfTime);
            // 같은 이름이 안쪽에 또 있으면 바깥 값에 이미 들어 있으므로 두 번 더하지 않는다.
            bool outer = above.Add(name);
            if (outer)
            {
                cost.Total += total;
                cost.Calls += view.GetItemColumnDataAsFloat(item, HierarchyFrameDataView.columnCalls);
                cost.Garbage += view.GetItemColumnDataAsFloat(item, HierarchyFrameDataView.columnGcMemory);
                inFrame.TryGetValue(name, out float before);
                inFrame[name] = before + total;
            }
            if (view.HasItemChildren(item))
            {
                var children = new List<int>();
                view.GetItemChildren(item, children);
                foreach (int child in children)
                {
                    string childName = view.GetItemName(child);
                    if (!node.Children.TryGetValue(childName, out var next))
                        node.Children.Add(childName, next = new Node { Name = childName, Depth = node.Depth + 1 });
                    Read(view, child, next, costs, inFrame, above);
                }
            }
            if (outer) above.Remove(name);
        }

        private static bool IsWait(string name) => name.Contains("WaitFor") || name.StartsWith("Semaphore", StringComparison.Ordinal);

        // 우리 스크립트의 함수는 "클래스.함수() [Invoke]"처럼 괄호가 붙어 나온다.
        private static bool IsScript(string name) => name.Contains("()");

        private static string Report(Dictionary<string, Cost> costs, Node tree, List<float> loops)
        {
            int n = loops.Count;
            float loop = loops.Average(), wait = costs.Where(c => IsWait(c.Key)).Sum(c => c.Value.Self) / n;
            var text = new StringBuilder();
            text.AppendLine("# 게임 CPU 측정").AppendLine();
            text.AppendLine($"- 읽은 프레임 {n}개, 평균 {Ms(loop)}ms, 가장 느린 프레임 {Ms(loops.Max())}ms");
            text.AppendLine($"- 기다린 시간 {Ms(wait)}ms, 실제로 일한 시간 {Ms(loop - wait)}ms");
            text.AppendLine($"- 프레임당 메모리 할당 {Kb(costs.TryGetValue("PlayerLoop", out var root) ? root.Garbage / n : 0f)}KB");
            var camera = Camera.main;
            if (camera != null)
                text.AppendLine("- 카메라 위치: " + camera.transform.position.ToString("F0", CultureInfo.InvariantCulture) + ", 방향: " + camera.transform.eulerAngles.ToString("F0", CultureInfo.InvariantCulture));

            Table(text, "스크립트 함수 (안쪽 포함)", costs.Where(c => IsScript(c.Key)).OrderByDescending(c => c.Value.Total), n);
            Table(text, "직접 쓴 시간이 큰 것", costs.OrderByDescending(c => c.Value.Self), n);
            Table(text, "메모리를 많이 할당하는 스크립트", costs.Where(c => IsScript(c.Key) && c.Value.Garbage > 0f).OrderByDescending(c => c.Value.Garbage), n);

            text.AppendLine().AppendLine($"## 흐름 ({TreeMinimum}ms 이상)").AppendLine();
            Tree(text, tree, n);
            return text.ToString();
        }

        private static void Table(StringBuilder text, string title, IEnumerable<KeyValuePair<string, Cost>> rows, int n)
        {
            text.AppendLine().AppendLine("## " + title).AppendLine();
            text.AppendLine("| 이름 | 전체 ms | 직접 ms | 최악 ms | 호출 | 할당 KB |").AppendLine("| --- | --- | --- | --- | --- | --- |");
            foreach (var row in rows.Where(r => r.Value.Total / n >= RowMinimum || r.Value.Garbage / n >= 100f).Take(TopRows))
            {
                var c = row.Value;
                text.AppendLine($"| {row.Key.Replace("|", "/")} | {Ms(c.Total / n)} | {Ms(c.Self / n)} | {Ms(c.Worst)} | {(c.Calls / n).ToString("0", CultureInfo.InvariantCulture)} | {Kb(c.Garbage / n)} |");
            }
        }

        private static void Tree(StringBuilder text, Node node, int n)
        {
            if (node.Total / n < TreeMinimum || node.Depth > TreeDepth) return;
            text.Append(' ', node.Depth * 2).Append("- ").Append(node.Name).Append(' ').AppendLine(Ms(node.Total / n));
            foreach (var child in node.Children.Values.OrderByDescending(c => c.Total)) Tree(text, child, n);
        }

        private static string Ms(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
        private static string Kb(float bytes) => (bytes / 1024f).ToString("0.0", CultureInfo.InvariantCulture);
    }
}
