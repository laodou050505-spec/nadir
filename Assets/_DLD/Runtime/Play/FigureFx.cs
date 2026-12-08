using DLD.Logic;
using UnityEngine;

namespace DLD.Play
{
    /// <summary>
    /// 一个黑影身上的表现（12-08 PICO 评审：“黑色角色如果加一些特效会更有压迫感”）。规则不变，只加看得见的东西：
    ///  - 身上一直往上散黑烟：离玩家越近越浓，走动时更多；被盯住时烟停在半空（“看着它，它就不动”）；被推开时往后吹散一大团
    ///  - 脚下一片慢慢往外爬的暗影，越近越大；被盯住时也停住
    ///  - 出现：先是地上的影子和一团烟，再从脚往上长出来；离开：从头往下散掉、沉回影子里
    /// 没有贴脸、没有红闪、没有液体感
    /// </summary>
    public class FigureFx : MonoBehaviour
    {
        public ParticleSystem smoke; public MeshRenderer stain; public Renderer[] body;
        public const float AppearDur = 2.4f, VanishDur = 1.8f;

        public float Near { get; private set; }        // 0..1：离玩家多近（4.8 米外为 0，1.4 米内为 1）
        public bool Visible => phase != 0;
        public int Phase => phase; public bool Frozen => frozen; public float DissolveNow { get; private set; }
        int phase;                                     // 0 不在场 1 出现中 2 在场 3 离开中
        float k, crawl, seed, lastPushV; bool frozen;
        MaterialPropertyBlock mpb;
        static readonly int Dissolve = Shader.PropertyToID("_Dissolve"), K = Shader.PropertyToID("_K"), R = Shader.PropertyToID("_R"), T = Shader.PropertyToID("_T"), Seed = Shader.PropertyToID("_Seed");

        void Awake() { mpb = new MaterialPropertyBlock(); seed = Random.value * 10; }

        public void Begin() { phase = 1; k = 0; crawl = Random.value * 50; gameObject.SetActive(true); if (smoke) { smoke.Clear(); smoke.Play(); Burst(Vector3.up, 36, .35f); } Apply(1, 0); }
        public void End() { if (phase == 1 || phase == 2) { phase = 3; k = 0; } }
        public void Hide() { phase = 0; gameObject.SetActive(false); }

        /// <summary>f：规则层的黑影；head：玩家头的位置</summary>
        public void Tick(Effigy f, Vector3 head, float dt)
        {
            if (phase == 0) return;
            var d = head - transform.position; d.y = 0;
            Near = Mathf.Lerp(Near, Mathf.Clamp01((4.8f - d.magnitude) / 3.4f), 1 - Mathf.Exp(-dt * 3));
            // 被盯住（规则层的 look 在被看着时累加）且没在被推：烟和暗影都停住
            bool pushed = f != null && (f.pushV > .01 || f.hold > 0);
            bool seen = f != null && f.look > 0 && !pushed;
            if (seen != frozen && smoke) { if (seen) smoke.Pause(); else smoke.Play(); }
            frozen = seen;
            if (!frozen) crawl += dt * (1 + Near * 2.5f);

            if (smoke && !frozen)
            {
                var em = smoke.emission; bool moving = f != null && f.moved;
                em.rateOverTime = phase == 3 ? 0 : 14 + Near * 34 + (moving ? 12 : 0);
            }
            // 被推的那一下：烟往远离玩家的方向吹散
            if (f != null && f.pushV > lastPushV + .15 && smoke) { var away = -d.normalized; Burst(away + Vector3.up * .3f, 28, 1.1f); }
            lastPushV = f != null ? (float)f.pushV : 0;

            float dis = 0, stainK = .78f + Near * .22f;
            if (phase == 1)
            {
                k += dt / AppearDur; float e = Mathf.Clamp01(k);
                // 前 30% 只有影子在地上漫开，后面身体从脚往上长出来
                dis = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.3f, 1, e)); stainK *= Mathf.SmoothStep(0, 1, e / .35f);
                if (k >= 1) phase = 2;
            }
            else if (phase == 3)
            {
                k += dt / VanishDur; float e = Mathf.Clamp01(k);
                dis = Mathf.SmoothStep(0, 1, Mathf.Clamp01(e / .75f)); stainK *= 1 - Mathf.SmoothStep(.5f, 1, e);
                if (k >= 1) { Hide(); return; }
            }
            Apply(dis, stainK);
        }

        void Apply(float dis, float stainK)
        {
            DissolveNow = dis;
            if (body != null)
                foreach (var r in body) { if (!r) continue; r.GetPropertyBlock(mpb); mpb.SetFloat(Dissolve, dis); r.SetPropertyBlock(mpb); }
            if (stain)
            {
                stain.GetPropertyBlock(mpb);
                mpb.SetFloat(K, stainK); mpb.SetFloat(R, .36f + Near * .42f + .03f * Mathf.Sin(crawl * .4f)); mpb.SetFloat(T, crawl); mpb.SetFloat(Seed, seed);
                stain.SetPropertyBlock(mpb);
            }
        }

        void Burst(Vector3 dir, int n, float speed)
        {
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < n; i++)
            {
                ep.position = transform.position + new Vector3(Random.Range(-.18f, .18f), Random.Range(.2f, 2.1f), Random.Range(-.1f, .1f));
                ep.velocity = (dir.normalized + Random.insideUnitSphere * .45f) * speed * Random.Range(.5f, 1.2f);
                ep.startLifetime = Random.Range(2.2f, 3.6f); ep.startSize = Random.Range(.3f, .7f);
                smoke.Emit(ep, 1);
            }
        }

        /// <summary>搭建场景时给黑影预制体装上烟（参数集中写在这里，表现和代码在一处）</summary>
        public static ParticleSystem MakeSmoke(Transform parent, Material mat)
        {
            var g = new GameObject("Smoke"); g.transform.SetParent(parent, false);
            var ps = g.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.loop = true; m.playOnAwake = false; m.duration = 5; m.maxParticles = 220;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 4f); m.startSpeed = new ParticleSystem.MinMaxCurve(.02f, .09f);
            m.startSize = new ParticleSystem.MinMaxCurve(.26f, .58f); m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(.02f, .02f, .026f, .85f), new Color(.1f, .108f, .13f, .55f));      // 深黑和冷灰两种：暗处靠灰的那些看出烟的形状
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.gravityModifier = -.005f; m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(.36f, 1.8f, .18f); sh.position = new Vector3(0, 1.0f, 0);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-.08f, .08f); vel.y = new ParticleSystem.MinMaxCurve(.04f, .12f); vel.z = new ParticleSystem.MinMaxCurve(-.08f, .08f);      // 烟围着身体慢慢散开，不往天上堆成烟柱
            var nz = ps.noise; nz.enabled = true; nz.strength = .2f; nz.frequency = .55f; nz.scrollSpeed = .18f; nz.damping = true;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .6f), new Keyframe(1, 1.55f)));
            var col = ps.colorOverLifetime; col.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .12f), new GradientAlphaKey(.85f, .5f), new GradientAlphaKey(0, 1) });
            col.color = gr;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-.3f, .3f);
            var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.sortingFudge = 2;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }
    }
}
