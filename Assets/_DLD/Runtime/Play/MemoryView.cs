using DLD.Logic;
using UnityEngine;

namespace DLD.Play
{
    /// <summary>
    /// 记忆胶片（12-08 故事线）：每层一张 X 光片，片子上是这一层记忆里的东西（没系好的登山鞋、指在四点的闹钟……）。
    /// 过程：从砖面上慢慢升起来、观片灯一样的冷光亮起 → 浮着、轻轻转向玩家 → 被盯住时边缘亮起一圈 → 拿到时飞到眼前、慢慢淡掉。
    /// 位置完全跟规则层（被捏住时规则层把它往手里拉）；这里只管看得见的部分。冷色，和全场唯一暖色的灯分开
    /// </summary>
    public class MemoryView : MonoBehaviour
    {
        public MeshRenderer film, glow, edge; public Texture2D[] films; public Texture2D glowTex, edgeTex; public Camera cam;
        public const float Rise = 2.2f, TakeDur = 1.3f;
        Shard shard; Vector3 shown, flyFrom; float t, takeT = -1, lockK, k; int layer;
        MaterialPropertyBlock mpb;
        static readonly int Map = Shader.PropertyToID("_BaseMap"), Reveal = Shader.PropertyToID("_Reveal"), Tint = Shader.PropertyToID("_Tint"), UseRgb = Shader.PropertyToID("_UseRgb"), Glow = Shader.PropertyToID("_Glow"), Sweep = Shader.PropertyToID("_Sweep");

        public bool Active => shard != null || takeT >= 0;

        void Awake() { Init(); Hide(); }

        /// <summary>用到时才初始化：不依赖 Awake 的先后（场景重建、域不重载进 Play 时 Awake 可能晚于第一次 Spawn）</summary>
        void Init()
        {
            if (mpb != null) return;
            mpb = new MaterialPropertyBlock();
            glow.GetPropertyBlock(mpb); mpb.SetTexture(Map, glowTex); glow.SetPropertyBlock(mpb);
            edge.GetPropertyBlock(mpb); mpb.SetTexture(Map, edgeTex); edge.SetPropertyBlock(mpb);
        }

        public void Hide() { shard = null; takeT = -1; SetOn(false); }
        void SetOn(bool v) { if (film) film.enabled = v; if (glow) glow.enabled = v; if (edge) edge.enabled = v; }

        public void Spawn(Shard s, int idx)
        {
            Init(); shard = s; layer = idx; t = 0; takeT = -1; lockK = 0; k = 0;
            shown = InputSource.ToU(s.pos); shown.y = .04f;
            if (films != null && idx >= 0 && idx < films.Length && films[idx]) { film.GetPropertyBlock(mpb); mpb.SetTexture(Map, films[idx]); film.SetPropertyBlock(mpb); }
            transform.position = shown; SetOn(true); Apply(0, 0);
        }

        /// <summary>拿到了：从当前位置飞到眼前 0.45 米，慢慢淡掉</summary>
        public void Take(Shard s) { if (shard == null) return; flyFrom = transform.position; shard = null; takeT = 0; }

        public void Tick(float dt, Vector3 head)
        {
            if (!Active) return;
            if (shard != null)
            {
                t += dt;
                var target = InputSource.ToU(shard.pos);
                float rise = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Rise));
                // 刚出现时从砖面慢慢升上来；之后跟着规则层的位置（被捏住时会被拉向手）
                var p = new Vector3(target.x, Mathf.Lerp(.04f, target.y, rise), target.z);
                shown = Vector3.Lerp(shown, p, 1 - Mathf.Exp(-dt * (shard.pulled >= 0 ? 14 : 6)));
                transform.position = shown + Vector3.up * (Mathf.Sin(t * 1.3f) * .012f * rise);
                Face(head, Mathf.Sin(t * .6f) * 7f);
                k = Mathf.Clamp01(t / (Rise * .8f));
                lockK = Mathf.MoveTowards(lockK, shard.locked || shard.pulled >= 0 ? 1 : 0, dt * 5);
                Apply(k, lockK);
                return;
            }
            takeT += dt; float e = Mathf.Clamp01(takeT / TakeDur);
            var to = head + cam.transform.forward * .45f + Vector3.down * .05f;
            transform.position = Vector3.Lerp(flyFrom, to, Mathf.SmoothStep(0, 1, Mathf.Clamp01(e / .55f)));
            Face(head, 0);
            Apply(1 - Mathf.SmoothStep(.55f, 1, e), 1);
            if (e >= 1) Hide();
        }

        void Face(Vector3 head, float sway)
        {
            var d = head - transform.position; d.y *= .4f;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(-d.normalized) * Quaternion.Euler(0, sway, 0);
        }

        void Apply(float reveal, float locked)
        {
            Init();
            film.GetPropertyBlock(mpb); mpb.SetFloat(Reveal, reveal); mpb.SetFloat(UseRgb, 2); mpb.SetColor(Tint, Color.white); mpb.SetFloat(Sweep, 3); film.SetPropertyBlock(mpb);
            glow.GetPropertyBlock(mpb); mpb.SetFloat(Reveal, 1); mpb.SetColor(Tint, new Color(.42f, .55f, .62f, .55f) * reveal * (.75f + .25f * locked)); mpb.SetFloat(UseRgb, 0); glow.SetPropertyBlock(mpb);
            edge.GetPropertyBlock(mpb); mpb.SetFloat(Reveal, 1); mpb.SetColor(Tint, new Color(.85f, .95f, 1f, 1) * reveal * locked); mpb.SetFloat(UseRgb, 0); edge.SetPropertyBlock(mpb);
        }
    }
}
