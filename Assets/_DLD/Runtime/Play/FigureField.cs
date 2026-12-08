using System.Collections.Generic;
using DLD.Logic;
using UnityEngine;

namespace DLD.Play
{
    /// <summary>无脸黑影：完全跟随规则层的位置。盯久了慢慢歪头；看着时一动不动。
    /// 12-08 起每个黑影带 FigureFx（黑烟、脚下暗影、出现 / 离开的过程），这里另外管两件全局的事：
    /// 走过留下的脚印；最近那个黑影离玩家多近（Dread）——视野四周压暗、附近的灯变暗闪烁都看它</summary>
    public class FigureField : MonoBehaviour
    {
        public GameObject prefab; public Material printMat; public MeshRenderer dreadView;
        public static float Dread { get; private set; }
        public static Vector3 DreadPos { get; private set; }
        readonly List<Transform> pool = new();
        readonly List<FigureFx> fx = new();
        readonly List<Rect> blocks = new();

        class Print { public MeshRenderer r; public float age = 99; }
        readonly List<Print> prints = new(); int printNext;
        readonly List<Vector3> lastStep = new(); readonly List<int> stepSide = new();
        MaterialPropertyBlock mpb; float dreadShown;
        static readonly int K = Shader.PropertyToID("_K"), Seed = Shader.PropertyToID("_Seed"), Foot = Shader.PropertyToID("_Foot");
        const float PrintLife = 9f, StepLen = .62f;

        public void Bind(List<Effigy> list)
        {
            while (pool.Count < list.Count)
            {
                var t = Instantiate(prefab, transform).transform; pool.Add(t); fx.Add(t.GetComponent<FigureFx>());
                lastStep.Add(Vector3.zero); stepSide.Add(0);
            }
            for (int i = 0; i < pool.Count; i++) { if (fx[i]) fx[i].Hide(); else pool[i].gameObject.SetActive(false); }
            foreach (var p in prints) { p.age = 99; if (p.r) p.r.enabled = false; }
            Dread = 0; dreadShown = 0; ApplyDread();
            blocks.Clear(); CollectBlocks();
        }

        /// <summary>大厅道具的占地（外扩一个身位）：规则层只知道半径，黑影不能穿过药柜和担架</summary>
        void CollectBlocks()
        {
            foreach (var l in FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
            {
                if (l.transform.IsChildOf(transform)) continue;
                var rs = l.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                blocks.Add(Rect.MinMaxRect(b.min.x - .32f, b.min.z - .32f, b.max.x + .32f, b.max.z + .32f));
            }
        }

        Vector3 Clear(Vector3 p)
        {
            // 推得再远也不进墙：只有走廊口的方向可以退进去
            const float wall = 6.15f, mouth = 1.3f;
            if (Mathf.Abs(p.z) > mouth) p.x = Mathf.Clamp(p.x, -wall, wall);
            if (Mathf.Abs(p.x) > mouth) p.z = Mathf.Clamp(p.z, -wall, wall);
            foreach (var r in blocks)
                if (r.Contains(new Vector2(p.x, p.z)))
                {
                    // 推到最近的边，优先往大厅中央：不贴墙
                    float dl = p.x - r.xMin, dr = r.xMax - p.x, db = p.z - r.yMin, dt = r.yMax - p.z;
                    float m = Mathf.Min(dl, dr, db, dt);
                    if (m == dl) p.x = r.xMin; else if (m == dr) p.x = r.xMax; else if (m == db) p.z = r.yMin; else p.z = r.yMax;
                }
            return p;
        }

        public void Tick(List<Effigy> list, Vector3 head)
        {
            float dt = Time.deltaTime, best = 0; Vector3 bestPos = Vector3.zero;
            for (int i = 0; i < pool.Count; i++)
            {
                var f = i < list.Count ? list[i] : null; var e = fx[i];
                if (f != null && f.placed)
                {
                    var p = Clear(new Vector3((float)f.x, 0, (float)f.z));
                    var to = head - p; to.y = 0;
                    var rot = Quaternion.LookRotation(to.sqrMagnitude > .01f ? to.normalized : Vector3.forward) * Quaternion.Euler(-(float)f.pushV * 7f, 0, 0) * Quaternion.Euler(0, 0, (float)f.tilt * Mathf.Rad2Deg * .3f * (f.variant == 0 ? 1 : -1));
                    if (e && !e.Visible) { pool[i].SetPositionAndRotation(p, rot); lastStep[i] = p; e.Begin(); }
                    else if (!e) pool[i].gameObject.SetActive(true);
                    pool[i].SetPositionAndRotation(p, rot);
                    // 脚印：每走一步留一个，左右交替，朝着走的方向
                    var step = p - lastStep[i]; step.y = 0;
                    if (step.magnitude > StepLen)
                    {
                        stepSide[i] = 1 - stepSide[i];
                        var dir = step.normalized; var side = Vector3.Cross(Vector3.up, dir) * (stepSide[i] == 0 ? .085f : -.085f);
                        AddPrint(p + side, dir); lastStep[i] = p;
                    }
                }
                else if (e && e.Visible) e.End();
                else if (!e) pool[i].gameObject.SetActive(false);
                if (e && e.Visible) { e.Tick(f, head, dt); if (e.Near > best) { best = e.Near; bestPos = pool[i].position; } }
            }
            Dread = best; if (best > 0) DreadPos = bestPos;
            dreadShown = Mathf.Lerp(dreadShown, Dread, 1 - Mathf.Exp(-dt * 1.4f));      // 压暗是慢慢围过来的，转身躲开也是慢慢散
            ApplyDread();
            TickPrints(dt);
        }

        void ApplyDread()
        {
            if (!dreadView) return;
            mpb ??= new MaterialPropertyBlock();
            dreadView.enabled = dreadShown > .01f;
            if (!dreadView.enabled) return;
            dreadView.GetPropertyBlock(mpb); mpb.SetFloat(K, dreadShown); dreadView.SetPropertyBlock(mpb);
        }

        void AddPrint(Vector3 at, Vector3 dir)
        {
            if (!printMat) return;
            if (prints.Count < 28)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(tmp.GetComponent<Collider>()); tmp.name = "Print";
                tmp.transform.SetParent(transform, false); var r = tmp.GetComponent<MeshRenderer>(); r.sharedMaterial = printMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                prints.Add(new Print { r = r });
            }
            var pr = prints[printNext++ % prints.Count]; pr.age = 0;
            pr.r.transform.SetPositionAndRotation(at + Vector3.up * .007f, Quaternion.LookRotation(Vector3.down, dir));
            pr.r.transform.localScale = new Vector3(.17f, .32f, 1);
            mpb ??= new MaterialPropertyBlock(); pr.r.GetPropertyBlock(mpb); mpb.SetFloat(Foot, 1); mpb.SetFloat(Seed, Random.value * 7); pr.r.SetPropertyBlock(mpb);
        }

        void TickPrints(float dt)
        {
            foreach (var p in prints)
            {
                if (p.age > PrintLife) { if (p.r.enabled) p.r.enabled = false; continue; }
                p.age += dt; p.r.enabled = true;
                float a = Mathf.Clamp01(p.age / .4f) * (1 - Mathf.SmoothStep(0, 1, p.age / PrintLife));      // 踩下去时慢慢显出来，几秒后褪掉
                p.r.GetPropertyBlock(mpb); mpb.SetFloat(K, a); p.r.SetPropertyBlock(mpb);
            }
        }
    }
}
