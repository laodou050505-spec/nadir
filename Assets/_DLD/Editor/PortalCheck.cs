// 裂隙自检：Play 里让这一层的灯直接收齐，裂隙出现后把撕开程度依次设成几档，每档从正面、斜 35°、贴近三个机位拍。
// 用法：DLD.EditorTools.PortalCheck.Run("/tmp/dld_portal")
using System.IO;
using DLD.Play;
using UnityEditor;
using UnityEngine;

namespace DLD.EditorTools
{
    public static class PortalCheck
    {
        static readonly float[] Opens = { 0f, .12f, .3f, .55f, .8f, .95f };      // 1.0 会被判定为已经撕开、直接进裂隙
        static string dir; static int step; static float waitUntil; static bool asked;
        public static void Run(string outDir)
        {
            dir = outDir; Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
            step = -1; asked = false; waitUntil = 0;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            var root = Object.FindAnyObjectByType<GameRoot>(); var g = root ? root.game : null; if (g == null) return;
            if (!asked) { g.collected = g.L.shards; asked = true; return; }
            if (g.door == null || !root.portal.gameObject.activeInHierarchy) return;
            if (Time.realtimeSinceStartup < waitUntil) return;
            if (step >= 0) Shoot(root, Opens[step]);
            step++;
            if (step >= Opens.Length) { File.WriteAllText(Path.Combine(dir, "done.txt"), "ok"); EditorApplication.update -= Tick; return; }
            g.door.open = Opens[step]; g.door.ready = Opens[step] >= .5f;
            waitUntil = Time.realtimeSinceStartup + 1.6f;
        }
        static void Shoot(GameRoot root, float open)
        {
            var cam = root.cam; var t = cam.transform; var keepP = t.position; var keepR = t.rotation;
            var p = root.portal.transform; var center = p.position + Vector3.up * 1.22f;
            void At(string tag, float yaw, float dist)
            {
                var dir = Quaternion.Euler(0, yaw, 0) * p.forward; var eye = p.position + dir * dist; eye.y = 1.6f;
                t.SetPositionAndRotation(eye, Quaternion.LookRotation(center - eye));
                PlayAudit.Shot(cam, Path.Combine(PortalCheck.dir, $"open{open:0.00}_{tag}.png"), 70, 1200, 800);
            }
            At("front", 0, 2.4f); At("side", 38, 2.2f); At("near", 8, 1.05f);
            t.SetPositionAndRotation(keepP, keepR);
        }
    }
}
