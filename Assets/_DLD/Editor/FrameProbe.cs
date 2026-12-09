// 运行模式帧时间探针：录 N 秒，每个新帧记一次 unscaledDeltaTime，输出平均 / P95 / P99 / 最大、超过 2 倍平均的尖峰次数、期间 GC 次数
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DLD.EditorTools
{
    public static class FrameProbe
    {
        static List<float> dts = new(); static System.Text.StringBuilder ev = new(); static string lastState = ""; static int lastFrame, gc0; static double t0, dur; static string path, tag;
        public static void Run(string tagName, float seconds, string outPath = "/tmp/dld_frames.txt")
        {
            dts.Clear(); ev.Clear(); lastState = ""; lastFrame = Time.frameCount; gc0 = System.GC.CollectionCount(0); t0 = EditorApplication.timeSinceStartup; dur = seconds; path = outPath; tag = tagName;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            if (Time.frameCount != lastFrame)
            {
                lastFrame = Time.frameCount; float dt = Time.unscaledDeltaTime * 1000; dts.Add(dt);
                float t = (float)(EditorApplication.timeSinceStartup - t0);
                var r = Object.FindAnyObjectByType<DLD.Play.GameRoot>();
                string st = r == null || r.game == null ? "-" : $"{r.Flow} 灯{r.game.collected} 黑影{r.game.scares.effigies.Count} 胶片{(r.game.memory != null)}";
                if (st != lastState) { ev.AppendLine($"   t={t:0.00} {st}"); lastState = st; }
                if (dt > 60) ev.AppendLine($"   t={t:0.00} 尖峰 {dt:0}ms  前台={UnityEditorInternal.InternalEditorUtility.isApplicationActive} 编译={EditorApplication.isCompiling} 刷新={EditorApplication.isUpdating}");
            }
            if (EditorApplication.timeSinceStartup - t0 < dur) return;
            EditorApplication.update -= Tick;
            var s = new List<float>(dts); s.Sort(); float avg = 0; foreach (var v in s) avg += v; avg /= Mathf.Max(1, s.Count);
            int spikes = 0; foreach (var v in s) if (v > avg * 2) spikes++;
            float P(float q) => s.Count == 0 ? 0 : s[Mathf.Min(s.Count - 1, (int)(s.Count * q))];
            System.IO.File.AppendAllText(path, $"{tag}: 帧 {s.Count} 平均 {avg:0.0}ms P95 {P(.95f):0.0} P99 {P(.99f):0.0} 最大 {(s.Count > 0 ? s[s.Count - 1] : 0):0.0} 尖峰(>2×平均) {spikes} GC {System.GC.CollectionCount(0) - gc0}\n" + ev);
        }
    }
}
