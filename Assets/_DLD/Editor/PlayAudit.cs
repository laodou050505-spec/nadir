// 实测巡检：Play 里（通常让机器人自己玩）每隔一会儿把主相机看到的画面存成带透明度的 PNG，
// 同时记下这一刻画面里每一段文字：离眼多远、字在眼里多高（度）、在屏幕上的位置、是不是正好叠在玩区地砖前面。
// 用法：DLD.EditorTools.PlayAudit.Run("/tmp/dld_pa", 90, 1.5f)；结束后 dir/log.txt 和一组 PNG。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DLD.Play;
using UnityEditor;
using UnityEngine;

namespace DLD.EditorTools
{
    public static class PlayAudit
    {
        static string dir; static float t0, dur, every, nextShot, nextLog; static int shots; static StringBuilder log;
        public static bool Busy { get; private set; }
        public static float Pitch = float.NaN;      // 不是 NaN 时：每次记录前把视线压到这个俯角（模拟玩家低头看地砖）

        // 不是文字的形状贴图（暗底、线、圈、灯、胶片底、选中圈、图标、箭头、封面）
        static readonly string[] NotText = { "veil", "line", "ring", "lamp_", "pip", "f_", "mk_", "ic_", "arrow", "cover_", "title_tex", "mfilm", "mem_edge", "mem_dot" };
        public static bool IsText(Texture t) => t && !NotText.Any(p => t.name.StartsWith(p));

        public static void Run(string outDir, float seconds, float interval = 1.5f)
        {
            dir = outDir; Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
            log = new StringBuilder(); t0 = Time.realtimeSinceStartup; dur = seconds; every = interval; nextShot = 0; nextLog = 0; shots = 0; Busy = true;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { Finish(); return; }
            float t = Time.realtimeSinceStartup - t0;
            if (t > dur) { Finish(); return; }
            if (t < nextLog) return;
            nextLog = t + every;
            var root = Object.FindAnyObjectByType<GameRoot>(); if (!root) return;
            var cam = root.cam;
            if (!float.IsNaN(Pitch)) { var e = cam.transform.eulerAngles; cam.transform.rotation = Quaternion.Euler(Pitch, e.y, 0); }
            var items = Entries(cam);
            var g = root.game;
            string state = g == null ? "menu" : $"L{g.layerIdx}_{g.state}{(g.tut != null ? "_tut" : "")}";
            float pitch = -Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1, 1)) * Mathf.Rad2Deg;
            log.AppendLine($"t={t:0.0}\t{state}\tpitch={pitch:0}\tui={Object.FindAnyObjectByType<UIFlow>().DebugState.Replace(' ', '_')}\ttexts={items.Count}");
            foreach (var s in items) log.AppendLine("    " + s.line);
            if (items.Count > 0 && t >= nextShot)
            {
                nextShot = t + every * 2;
                string name = $"s{shots++:000}_{t:000.0}_{state}";
                Shot(cam, System.IO.Path.Combine(dir, name + ".png"));
                log.AppendLine("    [shot] " + name);
            }
        }

        public struct Entry { public string line; public bool overFloor; public float angH; }

        /// <summary>这一刻主相机能看到的每一段文字</summary>
        public static List<Entry> Entries(Camera cam)
        {
            var list = new List<Entry>();
            foreach (var l in Object.FindObjectsByType<UILang>(FindObjectsInactive.Exclude))
            {
                var r = l.GetComponent<MeshRenderer>(); if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var tex = UILang.Chinese || !l.en ? l.zh : l.en; if (!IsText(tex)) continue;
                var tr = l.transform; Vector3 c = tr.position; float h = tr.lossyScale.y, w = tr.lossyScale.x;
                var vp = cam.WorldToViewportPoint(c);
                if (vp.z <= 0 || vp.x < -.05f || vp.x > 1.05f || vp.y < -.05f || vp.y > 1.05f) continue;
                float d = Vector3.Distance(cam.transform.position, c), angH = Mathf.Atan2(h * .45f, d) * Mathf.Rad2Deg;   // 贴图上下各留约 27% 透明边，字身约占 0.45
                var dirc = (c - cam.transform.position).normalized; bool over = false; Vector3 hit = Vector3.zero;
                if (dirc.y < -.02f) { float k = -cam.transform.position.y / dirc.y; hit = cam.transform.position + dirc * k; over = new Vector2(hit.x - cam.transform.position.x, hit.z - cam.transform.position.z).magnitude < 10f; }      // 视线穿过这段字后 10 米内就碰到地面 = 字叠在地面前
                var it = l.GetComponent<UIItem>();
                list.Add(new Entry
                {
                    overFloor = over, angH = angH,
                    line = $"{tex.name,-22} d={d:0.00}m 字高≈{angH:0.00}° 屏幕=({vp.x:0.00},{vp.y:0.00}) 尺寸={w:0.000}×{h:0.000} 叠在地砖前={(over ? "是 落点(" + hit.x.ToString("0.0") + "," + hit.z.ToString("0.0") + ")" : "否")} 显影={(it ? it.Shown.ToString() : "-")} 路径={PathOf(tr)}"
                });
            }
            return list;
        }

        static string PathOf(Transform t) { var s = t.name; while (t.parent && t.parent.parent) { t = t.parent; s = t.name + "/" + s; } return s; }

        public static void Shot(Camera cam, string path, float fov = 0, int W = 1600, int H = 1000)
        {
            var bg = cam.backgroundColor; var clear = cam.clearFlags; var tgt = cam.targetTexture; float f0 = cam.fieldOfView;
            if (fov > 0) cam.fieldOfView = fov;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0); cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = tgt; cam.backgroundColor = bg; cam.clearFlags = clear; cam.fieldOfView = f0;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
        }

        static void Finish()
        {
            EditorApplication.update -= Tick; Busy = false;
            if (dir == null || log == null) return;
            File.WriteAllText(System.IO.Path.Combine(dir, "log.txt"), log.ToString());
            File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"), "ok");
        }
    }
}
