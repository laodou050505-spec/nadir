// 故事线自检：Play 里（机器人在玩）按时刻拍照——开场病历、记忆胶片升起、被拿走飞到眼前、过裂隙时浮现的记忆文字。
// 机器人不会去拿胶片：胶片升起 4 秒后这里替它“拿”一下（发同样的事件），后面的流程和真的拿到一样。
// 用法：DLD.EditorTools.StoryCheck.Run("/tmp/dld_story", 240)
using System.IO;
using System.Text;
using DLD.Logic;
using DLD.Play;
using UnityEditor;
using UnityEngine;

namespace DLD.EditorTools
{
    public static class StoryCheck
    {
        static string dir; static float t0, dur, memT, riftT, introT, nextLog; static int n; static StringBuilder log; static bool took; static int riftShots, introShots;
        public static bool TakeMemory = true;
        public static void Run(string outDir, float seconds)
        {
            dir = outDir; Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
            log = new StringBuilder(); t0 = Time.realtimeSinceStartup; dur = seconds; memT = riftT = introT = -1; nextLog = 0; n = 0; took = false; riftShots = introShots = 0;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        static void Tick()
        {
            float t = Time.realtimeSinceStartup - t0;
            if (!EditorApplication.isPlaying || t > dur) { EditorApplication.update -= Tick; File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString()); File.WriteAllText(Path.Combine(dir, "done.txt"), "ok"); return; }
            var root = Object.FindAnyObjectByType<GameRoot>(); if (!root) return;
            var g = root.game; var cam = root.cam;
            if (t >= nextLog) { nextLog = t + 2; log.AppendLine($"t={t:0.0} flow={root.Flow} game={(g == null ? "null" : $"L{g.layerIdx}_{g.state} 灯{g.collected}/{g.L?.shards} 胶片={(g.memory != null ? "在" : g.memoryGot ? "已拿" : "无")}")} 已找回={GameRoot.MemoriesFound}"); }
            // 开场
            if (root.Flow == "intro") { if (introT < 0) introT = t; float e = t - introT; if (introShots < 4 && e > 1.2f + introShots * 1.9f) { Shot(root, $"intro_{introShots}", root.story.transform.position); introShots++; } }
            if (g == null) return;
            // 胶片
            if (g.memory != null)
            {
                if (memT < 0) { memT = t; took = false; }
                float e = t - memT; var p = InputSource.ToU(g.memory.pos);
                if (e > .6f && n < 900 && (int)((e - .6f) / .8f) != (int)((e - .6f - Time.unscaledDeltaTime) / .8f) && e < 3.4f) Shot(root, $"mem_rise_{e:0.0}", root.memView.transform.position);
                if (TakeMemory && e > 4.2f && !took)
                {
                    took = true; var s = g.memory; g.memoryGot = true; g.memory = null;
                    g.Emit(new GameEvent("memory") { shard = s, idx = g.layerIdx, side = 1 });
                    log.AppendLine($"    [代拿] 第 {g.layerIdx + 1} 层的胶片");
                    EditorApplication.delayCall += () => ShotLater(root, "mem_take_0.3", .3f);
                    EditorApplication.delayCall += () => ShotLater(root, "mem_take_0.8", .8f);
                }
            }
            else memT = -1;
            // 过裂隙：记忆文字
            if (root.rift && root.rift.view.enabled && root.Flow != "intro")
            {
                if (riftT < 0) { riftT = t; riftShots = 0; }
                float e = t - riftT;
                if (riftShots < 4 && e > .8f + riftShots * 1.4f) { Shot(root, $"rift_L{g.layerIdx}_{riftShots}", root.story.transform.position); riftShots++; }
            }
            else riftT = -1;
        }
        static float shotAt; static string shotName;
        static void ShotLater(GameRoot root, string name, float delay) { shotAt = Time.realtimeSinceStartup + delay; shotName = name; EditorApplication.update -= Later; EditorApplication.update += Later; }
        static void Later() { if (Time.realtimeSinceStartup < shotAt) return; EditorApplication.update -= Later; var r = Object.FindAnyObjectByType<GameRoot>(); if (r) Shot(r, shotName, r.memView.transform.position); }
        static void Shot(GameRoot root, string name, Vector3 lookAt)
        {
            var cam = root.cam; var keep = cam.transform.rotation;
            var d = lookAt - cam.transform.position; if (d.sqrMagnitude > 1e-4f) cam.transform.rotation = Quaternion.LookRotation(d);
            PlayAudit.Shot(cam, Path.Combine(dir, $"{n++:000}_{name}.png"), 70, 1200, 800);
            cam.transform.rotation = keep; log.AppendLine("    [shot] " + name);
        }
    }
}
