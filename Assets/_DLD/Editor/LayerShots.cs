// 每层换装自查：编辑模式下切到第 L 层（LayerDresser.Apply），在井口边玩家站位（1.6 米高）朝四个角各拍一张。不保存场景，拍完调 Apply(0) 切回
using UnityEngine;

namespace DLD.EditorTools
{
    public static class LayerShots
    {
        public static void Run(int L, string dir = "/tmp/dld_layers", float pitch = 14, float fov = 80)
        {
            System.IO.Directory.CreateDirectory(dir);
            var d = Object.FindFirstObjectByType<DLD.Play.LayerDresser>(FindObjectsInactive.Include);
            d.Apply(L);
            var views = new[] { (new Vector3(-1.2f, 1.6f, -1.2f), 45f), (new Vector3(1.2f, 1.6f, 1.2f), 225f), (new Vector3(1.2f, 1.6f, -1.2f), -45f), (new Vector3(-1.2f, 1.6f, 1.2f), 135f) };
            var hid = Hide();     // 玩家装置（头上的淡入淡出球、封面板、界面）不入镜
            try { for (int i = 0; i < views.Length; i++) Capture.Shot($"{dir}/L{L}_{i}.png", views[i].Item1, new Vector3(pitch, views[i].Item2, 0), fov, 900, 560); }
            finally { foreach (var g in hid) g.SetActive(true); }
        }

        static System.Collections.Generic.List<GameObject> Hide()
        {
            var l = new System.Collections.Generic.List<GameObject>();
            foreach (var n in new[] { "XR Origin", "World/UI", "World/Play" })
            { var g = GameObject.Find(n); if (g && g.activeSelf) { g.SetActive(false); l.Add(g); } }
            return l;
        }

        /// <summary>任意机位拍一张（近看单件布景用）</summary>
        public static void At(int L, string path, Vector3 pos, Vector3 euler, float fov = 50)
        {
            var d = Object.FindFirstObjectByType<DLD.Play.LayerDresser>(FindObjectsInactive.Include);
            d.Apply(L);
            var hid = Hide();
            try { Capture.Shot(path, pos, euler, fov, 900, 600); } finally { foreach (var g in hid) g.SetActive(true); }
        }

        /// <summary>第 L 层布景逐件近拍：每种模型（按网格名去重）取第一件，按包围盒从斜前方和斜后方各拍一张</summary>
        public static void Close(int L, string dir = "/tmp/dld_close")
        {
            System.IO.Directory.CreateDirectory(dir);
            var d = Object.FindFirstObjectByType<DLD.Play.LayerDresser>(FindObjectsInactive.Include);
            d.Apply(L);
            var set = d.themes[L].set; if (!set) return;
            var seen = new System.Collections.Generic.HashSet<string>();
            var hid = Hide();
            try
            {
                foreach (Transform c in set.transform)
                {
                    var key = c.name; if (!seen.Add(key)) continue;
                    var rs = c.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
                    Bounds b = default; bool any = false;
                    foreach (var r in rs) { if (r.sharedMaterial && r.sharedMaterial.name == "K_contact") continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    if (!any) continue;
                    float rad = Mathf.Max(b.extents.magnitude, .25f), dist = rad / Mathf.Tan(22f * Mathf.Deg2Rad) * 1.05f;
                    // 朝房间中心的方向是“正面”（玩家看过去的那面），另一张从侧后方
                    var toC = new Vector3(-b.center.x, 0, -b.center.z); if (toC.sqrMagnitude < .01f) toC = Vector3.forward; toC.Normalize();
                    var dirs = new[] { Quaternion.Euler(0, 35, 0) * toC, Quaternion.Euler(0, -35, 0) * toC };
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        var pos = b.center + dirs[i] * dist + Vector3.up * (rad * .55f + .15f);
                        var rot = Quaternion.LookRotation(b.center - pos).eulerAngles;
                        Capture.Shot($"{dir}/L{L}_{seen.Count:00}_{key}_{i}.png", pos, rot, 44, 640, 480);
                    }
                }
            }
            finally { foreach (var g in hid) g.SetActive(true); }
        }

        /// <summary>布景占地巡检：同层两件（LODGroup）的地面投影是否叠在一起、是否压进井口方块（|x|,|z| 都 < 2.9）、是否挡住大厅里通往走廊口的十字通道</summary>
        public static string Audit()
        {
            var d = Object.FindFirstObjectByType<DLD.Play.LayerDresser>(FindObjectsInactive.Include);
            var sb = new System.Text.StringBuilder(); int bad = 0;
            for (int L = 0; L < d.themes.Length; L++)
            {
                var set = d.themes[L].set; if (!set) continue;
                var items = new System.Collections.Generic.List<(string n, Rect r)>();
                foreach (var lg in set.GetComponentsInChildren<LODGroup>(true))
                {
                    Bounds b = default; bool any = false;
                    foreach (var r in lg.GetComponentsInChildren<Renderer>(true)) { if (r.sharedMaterial && r.sharedMaterial.name == "K_contact") continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    if (!any || b.min.y > 1.2f) continue;      // 挂墙 / 吊顶的不占地
                    items.Add((lg.name, Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z)));
                }
                for (int i = 0; i < items.Count; i++)
                {
                    var r = items[i].r; var c = r.center;
                    bool hall = Mathf.Abs(c.x) < 6.5f && Mathf.Abs(c.y) < 6.5f;
                    if (hall && r.xMax > -2.9f && r.xMin < 2.9f && r.yMax > -2.9f && r.yMin < 2.9f) { sb.AppendLine($"L{L} 压井口 {items[i].n} {r}"); bad++; }
                    if (hall && ((r.xMax > -1.75f && r.xMin < 1.75f && (r.yMin > 2.6f || r.yMax < -2.6f)) || (r.yMax > -1.75f && r.yMin < 1.75f && (r.xMin > 2.6f || r.xMax < -2.6f)))) { sb.AppendLine($"L{L} 挡通道 {items[i].n} {r}"); bad++; }
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        var q = items[j].r; var o = Rect.MinMaxRect(Mathf.Max(r.xMin, q.xMin), Mathf.Max(r.yMin, q.yMin), Mathf.Min(r.xMax, q.xMax), Mathf.Min(r.yMax, q.yMax));
                        if (o.width > .03f && o.height > .03f) { sb.AppendLine($"L{L} 重叠 {items[i].n} × {items[j].n} {o.width:0.00}×{o.height:0.00}"); bad++; }
                    }
                }
            }
            sb.Insert(0, $"问题 {bad}\n"); System.IO.File.WriteAllText("/tmp/dld_setaudit.txt", sb.ToString()); return sb.ToString();
        }
    }
}
