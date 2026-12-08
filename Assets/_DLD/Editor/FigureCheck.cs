// 黑影特效自检：Play 里（机器人在玩）每隔一会儿把镜头临时对准最近的黑影拍一张，记录远近、是否被盯住、出现 / 离开的进度。
// 某个黑影刚开始出现时，按 0.3 秒一张连拍它从影子里长出来的过程。用法：DLD.EditorTools.FigureCheck.Run("/tmp/dld_fig", 120, 2)
using System.IO;
using System.Linq;
using System.Text;
using DLD.Play;
using UnityEditor;
using UnityEngine;

namespace DLD.EditorTools
{
    public static class FigureCheck
    {
        static string dir; static float t0, dur, every, next, burstEnd, burstNext; static int n; static StringBuilder log; static FigureFx burst;
        public static void Run(string outDir, float seconds, float interval)
        {
            dir = outDir; Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
            log = new StringBuilder(); t0 = Time.realtimeSinceStartup; dur = seconds; every = interval; next = 0; n = 0; burst = null;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        static void Tick()
        {
            float t = Time.realtimeSinceStartup - t0;
            if (!EditorApplication.isPlaying || t > dur) { EditorApplication.update -= Tick; File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString()); File.WriteAllText(Path.Combine(dir, "done.txt"), "ok"); return; }
            var root = Object.FindAnyObjectByType<GameRoot>(); if (!root || root.game == null) return;
            var fxs = Object.FindObjectsByType<FigureFx>(FindObjectsInactive.Exclude).Where(f => f.Visible).ToList();
            var cam = root.cam;
            if (burst == null) { var b = fxs.FirstOrDefault(f => f.Phase == 1); if (b) { burst = b; burstEnd = t + FigureFx.AppearDur + .6f; burstNext = t; } }
            if (burst && t >= burstNext && t < burstEnd) { burstNext = t + .3f; Shoot(cam, burst, t, "appear"); }
            if (burst && t >= burstEnd) burst = null;
            if (t < next) return; next = t + every;
            var near = fxs.OrderByDescending(f => f.Near).FirstOrDefault();
            log.AppendLine($"t={t:0.0} L{root.game.layerIdx} 黑影 {fxs.Count} 个 Dread={FigureField.Dread:0.00} " + string.Join(" | ", fxs.Select(f => $"近{f.Near:0.00} 阶段{f.Phase} 盯住{f.Frozen} 溶解{f.DissolveNow:0.00} 距{Vector3.Distance(Flat(f.transform.position), Flat(cam.transform.position)):0.0}m")));
            if (near) Shoot(cam, near, t, "near");
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
        static void Shoot(Camera cam, FigureFx f, float t, string tag)
        {
            var keep = cam.transform.rotation;
            cam.transform.rotation = Quaternion.LookRotation(f.transform.position + Vector3.up * 1.2f - cam.transform.position);
            string name = $"{tag}_{n++:000}_{t:000.0}_near{f.Near:0.00}_ph{f.Phase}{(f.Frozen ? "_frozen" : "")}";
            PlayAudit.Shot(cam, Path.Combine(dir, name + ".png"), 70, 1200, 800);
            cam.transform.rotation = keep;
            log.AppendLine("    [shot] " + name);
        }
    }
}
