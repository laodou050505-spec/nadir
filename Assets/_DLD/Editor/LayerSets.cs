using DLD.Play;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DLD.EditorTools
{
    /// <summary>
    /// 每层换装（12-08）：同一座医院往下走，12 层各换一身——地面、灯光冷暖、竖井灯色、雾，加一组这一层自己的布景。
    /// 布景和这一层的记忆暗暗对上（第 2 层的钟停在四点、第 3 层病床边有把陪护椅、第 8 层监护仪上挂着指夹、第 9 层地上一盏灭了的头灯……），不点破。
    /// 布景都不进光照贴图（换层时整组隐藏，烘焙出的阴影会留在别的层），用光照探针 + 脚下一片接触阴影贴住地面。
    /// 摆放规则：贴墙；避开走廊口（沿墙 |t| &lt; 1.6）；避开导向牌（t 1.9~3.0、高 1.35 米以上）；离玩区（|x|,|z| &lt; 2.6）远远的
    /// </summary>
    public static partial class SceneBuilder
    {
        const string SetDir = KitBuilder.Dir + "Sets/";
        const float HS = KitBuilder.HallHalf;
        static Dictionary<string, Material> sm;
        static readonly Dictionary<string, Mesh> setCache = new();
        static Mesh quadMesh;

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        /// <summary>第 w 面墙（0 北 +Z、1 东 +X、2 南、3 西）上，沿墙坐标 t、离墙 d、高 y 的点</summary>
        static Vector3 WP(int w, float t, float d, float y = 0) => Quaternion.Euler(0, 90 * w, 0) * V(t, y, HS - d);
        /// <summary>贴墙物件的朝向：本地 +Z 朝屋里，背靠墙</summary>
        static float WY(int w) => 180 + 90 * w;
        /// <summary>第 i 条走廊里的点（走廊本地：x 横向 ±1.6，z 从大厅墙 6.5 往外）</summary>
        static Vector3 AP(int i, float x, float z) => Quaternion.Euler(0, 90 * i, 0) * V(x, 0, z);
        static float YawTo(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return Quaternion.LookRotation(d).eulerAngles.y; }

        /// <summary>折线的拐角改成圆角（管子在拐角处不会捏扁）</summary>
        static Vector3[] Round(float r, params Vector3[] p)
        {
            var o = new List<Vector3> { p[0] };
            for (int i = 1; i < p.Length - 1; i++)
            {
                var a = p[i] - p[i - 1]; var b = p[i + 1] - p[i];
                float rr = Mathf.Min(r, a.magnitude * .45f, b.magnitude * .45f);
                var s = p[i] - a.normalized * rr; var e = p[i] + b.normalized * rr;
                for (int k = 0; k <= 4; k++) { float t = k / 4f; o.Add(Vector3.Lerp(Vector3.Lerp(s, p[i], t), Vector3.Lerp(p[i], e, t), t)); }
            }
            o.Add(p[^1]); return o.ToArray();
        }

        // ───────────────────────── 材质 ─────────────────────────
        static void SetMats(Dictionary<string, Material> mats)
        {
            void L(string n, string tex, Color c, float gloss, float rough, float tile = 1, float ns = .8f) => mats[n] = Lit("set_" + n, tex, tex == null ? null : tex + "_n", tile, c, gloss, rough, ns);
            void E(string n, Color c) => mats[n] = DLDArt.Mat("K_set_" + n, "DLD/Lit", m =>
            {
                m.SetTexture("_BaseMap", Texture2D.whiteTexture); m.SetTexture("_MaskMap", Texture2D.whiteTexture);
                m.SetColor("_BaseColor", Color.black); m.SetColor("_EmissionColor", c); m.SetFloat("_Gloss", 0); m.SetFloat("_Rough", 1);
                m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            L("frame", "steel", new Color(.5f, .53f, .52f), .35f, .3f, 1.5f, .5f);
            L("steelPlate", "steel", new Color(.74f, .78f, .78f), .5f, .22f, .8f, .4f);
            L("vinyl", "wall_paint", new Color(.27f, .37f, .38f), .32f, .22f, 1.5f, .5f);
            L("vinylOx", "wall_paint", new Color(.34f, .2f, .17f), .25f, .3f, 1.5f, .5f);
            L("plastic", "ceiling", new Color(.7f, .68f, .6f), .22f, .3f, 1.2f, .4f);
            L("linen", "ceiling", new Color(.72f, .74f, .72f), .03f, .75f, 1.5f, .6f);
            L("mattress", "wall_paint", new Color(.34f, .42f, .45f), .25f, .25f, 1, .4f);
            L("blanket", "wall_paint", new Color(.3f, .34f, .4f), .02f, .8f, 2, .9f);
            L("darkwood", "door_wood", new Color(.52f, .37f, .27f), .3f, .25f, 1, .9f);
            L("brass", "steel", new Color(.8f, .6f, .32f), .55f, .2f, 1, .4f);
            L("wax", "ceiling", new Color(.84f, .78f, .64f), .2f, .35f, 1, .2f);
            L("amber", "ceiling", new Color(.42f, .24f, .08f), .6f, .1f, 1, .1f);
            L("green", "steel", new Color(.3f, .38f, .33f), .25f, .35f, .6f, .8f);
            L("rust", "steel", new Color(.42f, .3f, .24f), .12f, .5f, .7f, 1);
            L("boiler", "steel", new Color(.55f, .56f, .52f), .3f, .3f, .8f, .7f);     // 锅炉银灰耐热漆
            L("card", "ceiling", new Color(.66f, .52f, .34f), .03f, .8f, .6f, .35f);      // 牛皮纸箱：低对比灰泥底纹 + 牛皮色（不用木纹，否则读成木箱）
            L("tape", "ceiling", new Color(.6f, .53f, .4f), .3f, .3f);
            L("stone", "concrete", new Color(.5f, .49f, .46f), .04f, .7f, .5f, 1.4f);
            L("rubber", null, new Color(.06f, .06f, .065f), .15f, .5f);
            L("redwheel", "steel", new Color(.42f, .12f, .09f), .3f, .3f);
            L("strap", null, new Color(.07f, .08f, .09f), .05f, .7f);
            L("lampGlass", "ceiling", new Color(.72f, .77f, .77f), .6f, .1f, 1, .1f);
            E("flame", new Color(2.4f, 1.3f, .5f)); E("screen", new Color(.008f, .03f, .026f)); E("ecg", new Color(.25f, 1.15f, .72f)); E("redLamp", new Color(1.5f, .2f, .14f));
            var hz = HazardTex();
            mats["hazard"] = DLDArt.Mat("K_set_hazard", "DLD/Lit", m =>
            {
                m.SetTexture("_BaseMap", hz); m.SetTextureScale("_BaseMap", Vector2.one * 2); m.SetTexture("_MaskMap", Texture2D.whiteTexture);
                m.SetColor("_BaseColor", new Color(.8f, .8f, .78f)); m.SetFloat("_Gloss", .12f); m.SetFloat("_Rough", .5f);
            });
            sm = mats;
        }

        /// <summary>地上的黄黑警示条（斜纹，磨掉了一部分）：地下室把井口围了一圈——“注意脚下”</summary>
        static Texture2D HazardTex()
        {
            const int n = 256; var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Hazard", wrapMode = TextureWrapMode.Repeat };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float s = Mathf.Repeat((x + y) / (float)n * 4, 1);
                    float edge = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.47f, .53f, s)) - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.97f, 1.0f, s));
                    var c = Color.Lerp(new Color(.07f, .07f, .065f), new Color(.72f, .56f, .12f), edge);
                    float wear = Mathf.PerlinNoise(x * .035f, y * .035f) * .7f + Mathf.PerlinNoise(x * .16f, y * .16f) * .3f;
                    c = Color.Lerp(c, new Color(.38f, .38f, .36f), Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.56f, .72f, wear)));
                    px[y * n + x] = c;
                }
            t.SetPixels(px); t.Apply(true);
            var p = SetDir + "Hazard.asset"; System.IO.Directory.CreateDirectory(SetDir); AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(t, p);
            return t;
        }

        // ───────────────────────── 摆放 ─────────────────────────
        static Mesh Kit(string key, System.Action<MeshKit> f)
        {
            if (setCache.TryGetValue(key, out var m) && m) return m;
            var k = new MeshKit(); f(k); m = k.Save(SetDir + key + ".asset", false); setCache[key] = m; return m;
        }

        static void Contact(Transform parent, Vector3 localCenter, Vector2 size, float k, bool local)
        {
            var q = new GameObject("Contact"); q.transform.SetParent(parent, false);
            if (local) { q.transform.localPosition = V(localCenter.x, .004f, localCenter.z); q.transform.localRotation = Quaternion.Euler(90, 0, 0); }
            else { q.transform.position = V(localCenter.x, .004f, localCenter.z); q.transform.rotation = Quaternion.Euler(90, 0, 0); }
            q.transform.localScale = V(size.x, size.y, 1);
            q.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var r = q.AddComponent<MeshRenderer>(); r.sharedMaterial = DLDArt.Mat("K_contact", "DLD/Contact", m => m.SetFloat("_Strength", .75f));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        }

        /// <summary>放一件程序建模的布景。tilt 非零（倒在地上的）时按包围盒落地。block=false 的挂墙件不挡黑影的路</summary>
        static GameObject Add(Transform set, Mesh mesh, Vector3 pos, float yaw, Vector3 tilt = default, bool block = true, float shadow = 1)
        {
            var go = Put(mesh.name, mesh, sm, set, pos, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(tilt), false);
            var r = go.GetComponent<MeshRenderer>(); r.receiveGI = ReceiveGI.LightProbes;
            bool tilted = tilt != Vector3.zero;
            if (tilted) go.transform.position += Vector3.up * -r.bounds.min.y;
            if (block) go.AddComponent<LODGroup>().SetLODs(new[] { new LOD(.005f, new Renderer[] { r }) });
            if (shadow > 0)
            {
                if (tilted) { var b = r.bounds; Contact(set, b.center, new Vector2(b.size.x * 1.1f + .08f, b.size.z * 1.1f + .08f), shadow, false); }
                else { var b = mesh.bounds; Contact(go.transform, b.center, new Vector2(b.size.x * 1.15f + .08f, b.size.z * 1.15f + .08f), shadow, true); }
            }
            return go;
        }

        static GameObject AddP2(Transform set, string name, float h, Vector3 pos, float yaw, float gloss = .15f, Vector3 tilt = default)
        {
            var pf = DLDArt.ImportP2(name, h, gloss);
            if (!pf) { Debug.LogError("道具未就绪 " + name + "：场景里会缺这件道具"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, set);
            go.transform.SetLocalPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(tilt));
            if (name == "ivstand") IvPole(go.transform);
            Bounds bb = default; bool any = false;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveGI = ReceiveGI.LightProbes;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
                if (any) bb.Encapsulate(r.bounds); else { bb = r.bounds; any = true; }
            }
            if (tilt != Vector3.zero && any) { go.transform.position += Vector3.up * -bb.min.y; bb.center += Vector3.up * -bb.min.y; }
            if (!go.GetComponentInChildren<LODGroup>()) go.AddComponent<LODGroup>().SetLODs(new[] { new LOD(.005f, go.GetComponentsInChildren<MeshRenderer>()) });
            if (any) Contact(set, bb.center, new Vector2(bb.size.x * .95f + .1f, bb.size.z * .95f + .1f), 1, false);
            return go;
        }

        // ───────────────────────── 模型 ─────────────────────────
        static void Caster(MeshKit k, float x, float z, float top)
        {
            k.Cyl("frame", V(x, .09f, z), V(x, top, z), .02f, 10);
            k.Box("frame", V(x - .024f, .055f, z - .03f), V(x + .024f, .1f, z + .03f), .004f);
            k.Cyl("rubber", V(x - .017f, .05f, z), V(x + .017f, .05f, z), .05f, 14);
            k.Cyl("frame", V(x - .021f, .05f, z), V(x + .021f, .05f, z), .012f, 8);
        }

        /// <summary>候诊连排椅：方钢横梁 + T 形脚 + 一体成型的坐垫靠背 + 扶手</summary>
        static Mesh ChairRow(int n) => Kit("ChairRow" + n, k =>
        {
            const float w = .52f, y0 = .4f; float L = n * w;
            k.Box("frame", V(-L / 2 + .02f, y0 - .03f, -.05f), V(L / 2 - .02f, y0 + .03f, .03f), .008f);
            foreach (float x in new[] { -L / 2 + .33f, L / 2 - .33f })
            {
                k.Box("frame", V(x - .025f, .03f, -.035f), V(x + .025f, y0 - .02f, .015f), .006f);
                k.Box("frame", V(x - .03f, .01f, -.32f), V(x + .03f, .045f, .28f), .008f);
                k.Box("rubber", V(x - .036f, 0, -.34f), V(x + .036f, .015f, -.29f)); k.Box("rubber", V(x - .036f, 0, .25f), V(x + .036f, .015f, .3f));
            }
            for (int i = 0; i < n; i++)
            {
                float cx = -L / 2 + w * (i + .5f);
                k.Box("frame", V(cx - .03f, y0 + .02f, -.21f), V(cx + .03f, y0 + .06f, .12f), .005f);
                k.xf = Matrix4x4.TRS(V(cx, y0 + .085f, .02f), Quaternion.Euler(-4, 0, 0), Vector3.one);
                k.Box("vinyl", V(-.22f, -.02f, -.22f), V(.22f, .035f, .22f), .028f);
                k.xf = Matrix4x4.TRS(V(cx, y0 + .05f, -.215f), Quaternion.Euler(-14, 0, 0), Vector3.one);
                k.Box("frame", V(-.02f, 0, -.012f), V(.02f, .3f, .012f), .005f);
                k.Box("vinyl", V(-.215f, .17f, -.034f), V(.215f, .5f, .016f), .028f);
                k.xf = Matrix4x4.identity;
            }
            for (int i = 0; i <= n; i++)
            {
                float x = -L / 2 + w * i;
                k.Tube("frame", Round(.05f, V(x, y0, -.02f), V(x, y0 + .2f, -.12f), V(x, y0 + .27f, -.05f), V(x, y0 + .27f, .13f), V(x, y0 + .15f, .17f), V(x, y0 + .01f, .01f)), .013f);
                k.Box("plastic", V(x - .024f, y0 + .28f, -.07f), V(x + .024f, y0 + .305f, .15f), .01f);
            }
        });

        /// <summary>挂钟：时针停在四点（第 2 层的记忆：闹钟四点响过）</summary>
        static Mesh WallClock() => Kit("WallClock", k =>
        {
            k.Ring("frame", V(0, 0, .035f), Vector3.forward, .205f, .02f, 40, 8);
            k.Cyl("linen", V(0, 0, .004f), V(0, 0, .03f), .2f, 40);
            k.Cyl("frame", V(0, 0, .004f), V(0, 0, .02f), .215f, 40, false);
            for (int i = 0; i < 12; i++)
            {
                k.xf = Matrix4x4.TRS(Quaternion.Euler(0, 0, i * 30) * V(0, .165f, .031f), Quaternion.Euler(0, 0, i * 30), Vector3.one);
                k.Box("void", V(-.0045f, -.017f, 0), V(.0045f, i % 3 == 0 ? .02f : .012f, .003f));
            }
            // 看钟的人站在 +Z 往 -Z 看，他的右手边是 -X：四点钟方向绕 Z 转 +120°
            k.xf = Matrix4x4.TRS(V(0, 0, .034f), Quaternion.Euler(0, 0, 120), Vector3.one); k.Box("void", V(-.008f, -.025f, 0), V(.008f, .1f, .003f));
            k.xf = Matrix4x4.TRS(V(0, 0, .038f), Quaternion.identity, Vector3.one); k.Box("void", V(-.005f, -.028f, 0), V(.005f, .15f, .003f));
            k.xf = Matrix4x4.identity; k.Cyl("frame", V(0, 0, .03f), V(0, 0, .045f), .012f, 12);
        });

        /// <summary>病床：脚轮、底架、床板、床垫、床单、叠好的被子、枕头、床头床尾板、两侧护栏、摇把</summary>
        static Mesh Bed() => Kit("Bed", k =>
        {
            const float hw = .45f;
            foreach (var x in new[] { -.38f, .38f }) foreach (var z in new[] { -.86f, .86f }) Caster(k, x, z, .42f);
            foreach (var sx in new[] { -1f, 1f }) k.Box("frame", V(sx * .43f - .03f, .4f, -.98f), V(sx * .43f + .03f, .47f, .98f), .006f);
            foreach (var z in new[] { -.9f, 0f, .9f }) k.Box("frame", V(-.4f, .41f, z - .025f), V(.4f, .45f, z + .025f));
            k.Box("frame", V(-.4f, .47f, -.93f), V(.4f, .49f, .93f));
            k.Box("mattress", V(-.4f, .485f, -.92f), V(.4f, .63f, .92f), .05f);
            k.Box("linen", V(-.42f, .56f, -.3f), V(.42f, .645f, .94f), .03f);
            k.Box("blanket", V(-.43f, .638f, .5f), V(.43f, .69f, .86f), .022f);
            k.Box("linen", V(-.3f, .62f, -.88f), V(.3f, .73f, -.56f), .045f);
            foreach (var (z, top, p0, p1) in new[] { (-.97f, 1.08f, .6f, 1f), (.97f, .9f, .56f, .84f) })
            {
                k.Tube("frame", Round(.06f, V(-.41f, .42f, z), V(-.41f, top, z), V(.41f, top, z), V(.41f, .42f, z)), .018f);
                k.Box("plastic", V(-.39f, p0, z - .015f), V(.39f, p1, z + .015f), .012f);
            }
            foreach (var sx in new[] { -1f, 1f })
            {
                float x = sx * .445f;
                k.Tube("frame", Round(.05f, V(x, .45f, -.72f), V(x, .82f, -.72f), V(x, .82f, .22f), V(x, .45f, .22f)), .013f);
                k.Tube("frame", new[] { V(x, .72f, -.72f), V(x, .72f, .22f) }, .009f);
            }
            k.Tube("frame", Round(.03f, V(.15f, .43f, .95f), V(.15f, .43f, 1.04f), V(.24f, .43f, 1.04f)), .008f);
            k.Cyl("plastic", V(.24f, .43f, 1.04f), V(.24f, .5f, 1.04f), .014f, 10);
        });

        /// <summary>床头柜：抽屉 + 柜门 + 拉手，柜顶一本书</summary>
        static Mesh Locker() => Kit("Locker", k =>
        {
            k.Box("rubber", V(-.2f, 0, -.18f), V(.2f, .06f, .17f));
            k.Box("plastic", V(-.22f, .06f, -.2f), V(.22f, .78f, .2f), .015f);
            k.Box("plastic", V(-.24f, .78f, -.22f), V(.24f, .81f, .22f), .01f);
            k.Box("plastic", V(-.2f, .6f, .198f), V(.2f, .75f, .216f), .006f);
            k.Box("plastic", V(-.2f, .1f, .198f), V(.2f, .57f, .216f), .006f);
            k.Box("chrome", V(-.07f, .665f, .214f), V(.07f, .68f, .235f), .004f);
            k.Box("chrome", V(.135f, .3f, .214f), V(.15f, .42f, .235f), .004f);
            k.xf = Matrix4x4.TRS(V(-.05f, .81f, 0), Quaternion.Euler(0, 17, 0), Vector3.one);
            k.Box("blanket", V(-.08f, 0, -.11f), V(.08f, .03f, .11f), .004f); k.Box("linen", V(-.075f, .003f, -.105f), V(.078f, .027f, .105f));
            k.xf = Matrix4x4.identity;
        });

        /// <summary>木椅：收分的腿、后腿一体向后弯成靠背立柱、横撑、两道靠背横档 + 竖档</summary>
        static Mesh SideChair() => Kit("SideChair", k =>
        {
            foreach (var x in new[] { -.2f, .2f })
            {
                k.Cyl("darkwood", V(x, 0, .19f), V(x, .45f, .19f), .015f, 10, true, .019f);
                k.Tube("darkwood", new[] { V(x, 0, -.19f), V(x, .45f, -.2f), V(x, .92f, -.27f) }, .017f, 10);
                k.Cyl("darkwood", V(x, .16f, -.19f), V(x, .16f, .19f), .009f, 8);
            }
            k.Cyl("darkwood", V(-.2f, .14f, .19f), V(.2f, .14f, .19f), .009f, 8); k.Cyl("darkwood", V(-.2f, .2f, -.19f), V(.2f, .2f, -.19f), .009f, 8);
            k.Box("darkwood", V(-.2f, .39f, -.2f), V(.2f, .45f, -.18f)); k.Box("darkwood", V(-.2f, .39f, .175f), V(.2f, .45f, .195f));
            k.Box("darkwood", V(-.23f, .45f, -.22f), V(.23f, .48f, .23f), .012f);
            k.Box("darkwood", V(-.2f, .78f, -.265f), V(.2f, .88f, -.235f), .01f); k.Box("darkwood", V(-.2f, .6f, -.245f), V(.2f, .66f, -.215f), .006f);
            foreach (var x in new[] { -.08f, 0f, .08f }) k.Box("darkwood", V(x - .018f, .65f, -.25f), V(x + .018f, .79f, -.232f));
        });

        /// <summary>教堂长椅：整木座板、两块靠背板 + 顶档、背后放诗本的搁板、两端立板 + 圆顶、前面的跪凳</summary>
        static Mesh Pew() => Kit("Pew", k =>
        {
            const float hx = 1.1f;
            k.Box("darkwood", V(-hx + .04f, .42f, -.18f), V(hx - .04f, .46f, .24f), .012f);
            k.Box("darkwood", V(-hx + .04f, .36f, .2f), V(hx - .04f, .42f, .23f));
            k.Box("darkwood", V(-hx + .04f, .08f, -.06f), V(hx - .04f, .15f, -.02f));
            k.xf = Matrix4x4.TRS(V(0, .46f, -.2f), Quaternion.Euler(-9, 0, 0), Vector3.one);
            k.Box("darkwood", V(-hx + .04f, .04f, -.03f), V(hx - .04f, .24f, 0), .006f); k.Box("darkwood", V(-hx + .04f, .27f, -.03f), V(hx - .04f, .47f, 0), .006f);
            k.Box("darkwood", V(-hx + .04f, .47f, -.05f), V(hx - .04f, .52f, .02f), .012f);
            k.Box("darkwood", V(-hx + .04f, .16f, -.15f), V(hx - .04f, .18f, -.03f)); k.Box("darkwood", V(-hx + .04f, .18f, -.155f), V(hx - .04f, .24f, -.14f));
            k.xf = Matrix4x4.identity;
            foreach (var sx in new[] { -1f, 1f })
            {
                float x = sx * (hx - .03f);
                k.Box("darkwood", V(x - .03f, 0, -.3f), V(x + .03f, .5f, .28f), .01f);
                k.Box("darkwood", V(x - .03f, .5f, -.4f), V(x + .03f, .95f, -.16f), .01f);
                k.Cyl("darkwood", V(x - .035f, .95f, -.28f), V(x + .035f, .95f, -.28f), .12f, 18);
                k.Box("darkwood", V(sx * (hx - .075f) - .02f, .11f, .26f), V(sx * (hx - .075f) + .02f, .15f, .5f));
            }
            k.Box("vinylOx", V(-hx + .08f, .1f, .42f), V(hx - .08f, .17f, .56f), .015f);
        });

        static void Flame(MeshKit k, Vector3 at, float s = 1)
            => k.Lathe("flame", new[] { (0f, 0f), (.007f * s, .006f * s), (.009f * s, .014f * s), (.006f * s, .026f * s), (0f, .04f * s) }, 8, at);

        /// <summary>许愿蜡烛架：三层阶梯铜盘、一排排小玻璃杯里的蜡烛，有几支还点着</summary>
        static Mesh Votive() => Kit("Votive", k =>
        {
            var R = new System.Random(3);
            for (int i = 0; i < 3; i++)
            {
                float y = .6f + i * .14f, z = .12f - i * .12f;
                k.Box("brass", V(-.5f, y, z - .06f), V(.5f, y + .03f, z + .06f), .006f);
                k.Box("brass", V(-.5f, y + .03f, z + .055f), V(.5f, y + .05f, z + .065f));
                for (int j = 0; j < 8; j++)
                {
                    float x = -.43f + j * .123f; bool lit = R.NextDouble() < .45; float h = .03f + (float)R.NextDouble() * .02f;
                    k.Cyl("amber", V(x, y + .03f, z), V(x, y + .062f, z), .032f, 12, true, .036f);
                    k.Cyl("wax", V(x, y + .03f, z), V(x, y + .03f + h + .012f, z), .022f, 10);
                    k.Cyl("void", V(x, y + .042f + h, z), V(x, y + .05f + h, z), .002f, 4);
                    if (lit) Flame(k, V(x, y + .049f + h, z), .9f);
                }
            }
            foreach (var x in new[] { -.48f, .48f })
            {
                k.Tube("brass", new[] { V(x, 0, .18f), V(x, .6f, .18f) }, .014f);
                k.Tube("brass", new[] { V(x, 0, -.18f), V(x, .88f, -.18f) }, .014f);
                k.Tube("brass", new[] { V(x, .6f, .18f), V(x, .74f, 0), V(x, .88f, -.18f) }, .012f);
                k.Cyl("brass", V(x, 0, .18f), V(x, .012f, .18f), .03f, 10); k.Cyl("brass", V(x, 0, -.18f), V(x, .012f, -.18f), .03f, 10);
            }
            k.Box("brass", V(-.48f, .3f, -.19f), V(.48f, .33f, .19f), .004f);
        });

        static void Candlestick(MeshKit k, Vector3 at, float h, float candle)
        {
            k.Lathe("brass", new[] { (0f, 0f), (.16f * h, 0f), (.16f * h, .03f * h), (.09f * h, .06f * h), (.03f * h, .12f * h), (.024f * h, .55f * h), (.04f * h, .58f * h), (.024f * h, .61f * h), (.022f * h, 1.1f * h), (.06f * h, 1.13f * h), (.07f * h, 1.16f * h), (.035f * h, 1.18f * h), (0f, 1.18f * h) }, 18, at);
            float top = at.y + 1.17f * h;
            k.Cyl("wax", V(at.x, top, at.z), V(at.x, top + candle, at.z), .026f, 12);
            k.Cyl("void", V(at.x, top + candle, at.z), V(at.x, top + candle + .01f, at.z), .002f, 4);
            Flame(k, V(at.x, top + candle + .008f, at.z));
        }

        static Mesh TallCandle() => Kit("TallCandle", k => Candlestick(k, Vector3.zero, 1.1f, .26f));

        /// <summary>祭台：木台 + 盖布垂下来 + 一只铜碗 + 两支短烛台。不放任何宗教符号（面向全球）</summary>
        static Mesh Altar() => Kit("Altar", k =>
        {
            k.Box("darkwood", V(-.85f, 0, -.36f), V(.85f, .08f, .36f), .01f);
            k.Box("darkwood", V(-.78f, .08f, -.3f), V(.78f, .9f, .3f), .012f);
            k.Box("linen", V(-.82f, .9f, -.34f), V(.82f, .935f, .34f), .01f);
            k.Box("linen", V(-.82f, .45f, .325f), V(.82f, .935f, .345f), .006f);
            k.Box("vinylOx", V(-.2f, .5f, .335f), V(.2f, .93f, .352f), .004f);
            k.Lathe("brass", new[] { (0f, 0f), (.06f, 0f), (.065f, .01f), (.05f, .03f), (.13f, .07f), (.16f, .11f), (.15f, .115f), (.12f, .08f), (0f, .06f) }, 24, V(0, .935f, -.05f));
            Candlestick(k, V(-.6f, .935f, -.08f), .3f, .16f); Candlestick(k, V(.6f, .935f, -.08f), .3f, .12f);
        });

        static List<Vector3> Trace(float y0, float z, float amp, bool ecg)
        {
            float G(float f, float c, float w) => Mathf.Exp(-((f - c) / w) * ((f - c) / w));
            var l = new List<Vector3>();
            for (float x = -.15f; x <= .15f; x += .0025f)
            {
                float f = Mathf.Repeat((x + .15f) / .1f, 1);
                float y = ecg ? .12f * G(f, .15f, .04f) - .15f * G(f, .37f, .012f) + G(f, .4f, .012f) - .3f * G(f, .43f, .012f) + .3f * G(f, .65f, .05f)
                              : .5f * (1 - Mathf.Cos(Mathf.Clamp01(f / .35f) * Mathf.PI)) * (1 - Mathf.SmoothStep(.35f, 1, f)) + .12f * G(f, .5f, .05f);
                l.Add(V(x, y0 + y * amp, z));
            }
            return l;
        }

        /// <summary>监护仪：五爪底座 + 立杆 + 仪器，屏上两道波形；侧面垂下一根线，线头是一只指夹（第 8 层：指尖上夹着什么，滴，滴，滴）</summary>
        static Mesh Monitor() => Kit("Monitor", k =>
        {
            for (int i = 0; i < 5; i++)
            {
                k.xf = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0, i * 72 + 18, 0), Vector3.one);
                k.Box("frame", V(-.022f, .05f, 0), V(.022f, .08f, .3f), .008f);
                k.Box("frame", V(-.02f, .03f, .265f), V(.02f, .06f, .295f));
                k.Cyl("rubber", V(-.014f, .034f, .28f), V(.014f, .034f, .28f), .034f, 10);
            }
            k.xf = Matrix4x4.identity;
            k.Cyl("frame", V(0, .04f, 0), V(0, .12f, 0), .05f, 14);
            k.Cyl("frame", V(0, .12f, 0), V(0, 1.22f, 0), .017f, 10);
            k.Box("frame", V(-.05f, 1.2f, -.04f), V(.05f, 1.27f, .01f), .006f);
            k.Box("plastic", V(-.2f, 1.24f, -.02f), V(.2f, 1.54f, .12f), .025f);
            k.Box("void", V(-.178f, 1.262f, .112f), V(.178f, 1.518f, .124f), .004f);
            k.Box("screen", V(-.165f, 1.28f, .118f), V(.165f, 1.5f, .128f));
            k.Tube("ecg", Trace(1.43f, .131f, .055f, true), .0024f, 4);
            k.Tube("ecg", Trace(1.33f, .131f, .04f, false), .0021f, 4);
            k.Cyl("plastic", V(.17f, 1.27f, .118f), V(.17f, 1.27f, .14f), .011f, 10);
            k.Tube("plastic", Round(.03f, V(-.14f, 1.53f, .03f), V(-.14f, 1.6f, .04f), V(.14f, 1.6f, .04f), V(.14f, 1.53f, .03f)), .011f);
            k.Tube("rubber", new[] { V(.18f, 1.33f, .05f), V(.235f, 1.28f, .07f), V(.26f, 1.12f, .09f), V(.24f, .96f, .11f), V(.2f, .87f, .12f) }, .0045f, 5);
            k.Box("plastic", V(.17f, .82f, .1f), V(.215f, .875f, .145f), .01f);
        });

        /// <summary>手术台：底座、立柱、三段台面 + 软垫、两侧导轨、一侧伸出的手臂板</summary>
        static Mesh ORTable() => Kit("ORTable", k =>
        {
            k.Box("steelPlate", V(-.3f, 0, -.45f), V(.3f, .08f, .45f), .02f);
            k.Box("steelPlate", V(-.12f, .08f, -.12f), V(.12f, .74f, .12f), .02f);
            k.Box("steelPlate", V(-.2f, .7f, -.3f), V(.2f, .75f, .3f), .01f);
            foreach (var (z0, z1) in new[] { (-1f, -.74f), (-.72f, .14f), (.16f, 1f) })
            {
                k.Box("frame", V(-.27f, .75f, z0), V(.27f, .79f, z1), .006f);
                k.Box("vinyl", V(-.26f, .788f, z0 + .006f), V(.26f, .86f, z1 - .006f), .03f);
            }
            foreach (var sx in new[] { -1f, 1f }) k.Box("chrome", V(sx * .29f - .012f, .755f, -.95f), V(sx * .29f + .012f, .785f, .95f), .004f);
            k.Box("frame", V(.27f, .8f, -.42f), V(.78f, .82f, -.24f), .006f);
            k.Box("vinyl", V(.3f, .818f, -.415f), V(.77f, .86f, -.245f), .018f);
        });

        /// <summary>吊顶无影灯：顶盘、吊杆、关节、弯臂、灯头（灯罩 + 灯面 + 中间把手）。原点在天花板</summary>
        static Mesh ORLamp() => Kit("ORLamp", k =>
        {
            k.Cyl("plastic", V(0, 0, 0), V(0, -.04f, 0), .16f, 20);
            k.Cyl("frame", V(0, -.04f, 0), V(0, -.62f, 0), .035f, 12);
            k.Cyl("plastic", V(-.05f, -.65f, 0), V(.05f, -.65f, 0), .055f, 14);
            k.Tube("frame", Round(.08f, V(0, -.65f, 0), V(.5f, -.72f, 0), V(.7f, -.9f, 0), V(.7f, -1.05f, 0)), .03f);
            k.Cyl("plastic", V(.7f, -1.03f, 0), V(.7f, -1.1f, 0), .05f, 12);
            k.Lathe("plastic", new[] { (0f, -1.1f), (.12f, -1.11f), (.3f, -1.16f), (.37f, -1.23f), (.375f, -1.28f), (.36f, -1.3f), (0f, -1.3f) }, 32, V(.7f, 0, 0));
            k.Cyl("lampGlass", V(.7f, -1.295f, 0), V(.7f, -1.305f, 0), .33f, 32);
            k.Cyl("frame", V(.7f, -1.3f, 0), V(.7f, -1.42f, 0), .022f, 10);
        });

        /// <summary>器械推车：四根立柱、两层带边的钢盘、推手、盖着布的器械盘</summary>
        static Mesh Trolley() => Kit("Trolley", k =>
        {
            foreach (var x in new[] { -.28f, .28f }) foreach (var z in new[] { -.22f, .22f }) Caster(k, x, z, .9f);
            foreach (var y in new[] { .3f, .82f })
            {
                k.Box("steelPlate", V(-.3f, y, -.24f), V(.3f, y + .02f, .24f), .004f);
                k.Box("steelPlate", V(-.3f, y + .02f, -.24f), V(.3f, y + .05f, -.228f)); k.Box("steelPlate", V(-.3f, y + .02f, .228f), V(.3f, y + .05f, .24f));
                k.Box("steelPlate", V(-.3f, y + .02f, -.228f), V(-.288f, y + .05f, .228f)); k.Box("steelPlate", V(.288f, y + .02f, -.228f), V(.3f, y + .05f, .228f));
            }
            k.Tube("frame", Round(.05f, V(-.28f, .86f, -.2f), V(-.4f, .95f, -.2f), V(-.4f, .95f, .2f), V(-.28f, .86f, .2f)), .012f);
            k.Box("linen", V(-.2f, .84f, -.16f), V(.16f, .885f, .16f), .014f);
            k.Box("steelPlate", V(-.24f, .32f, -.14f), V(.02f, .36f, .1f), .004f);
        });

        /// <summary>氧气瓶架：两只气瓶（车削）、瓶阀、固定环、背板、底座</summary>
        static Mesh O2Rack() => Kit("O2Rack", k =>
        {
            k.Box("frame", V(-.3f, 0, -.15f), V(.3f, .04f, .15f), .006f);
            k.Box("frame", V(-.3f, .04f, -.17f), V(.3f, 1.0f, -.14f), .006f);
            foreach (var x in new[] { -.13f, .13f })
            {
                k.Lathe("green", new[] { (0f, 0f), (.11f, 0f), (.115f, .02f), (.115f, 1.05f), (.1f, 1.12f), (.05f, 1.18f), (.035f, 1.2f), (.035f, 1.28f), (0f, 1.28f) }, 20, V(x, .04f, 0));
                k.Box("brass", V(x - .025f, 1.3f, -.025f), V(x + .025f, 1.37f, .025f), .006f);
                k.Cyl("brass", V(x, 1.34f, .02f), V(x, 1.34f, .07f), .012f, 8);
                k.Ring("frame", V(x, .85f, 0), Vector3.up, .122f, .008f, 24, 6);
            }
        });

        /// <summary>小茶几：木面、钢腿、下层隔板、几本杂志（不印字）</summary>
        static Mesh LowTable() => Kit("LowTable", k =>
        {
            k.Box("darkwood", V(-.32f, .4f, -.32f), V(.32f, .43f, .32f), .01f);
            foreach (var x in new[] { -.27f, .27f }) foreach (var z in new[] { -.27f, .27f }) k.Cyl("frame", V(x, 0, z), V(x, .4f, z), .015f, 10);
            k.Box("frame", V(-.29f, .12f, -.29f), V(.29f, .135f, .29f), .003f);
            var R = new System.Random(5);
            for (int i = 0; i < 4; i++)
            {
                k.xf = Matrix4x4.TRS(V((float)R.NextDouble() * .2f - .1f, .43f + i * .007f, (float)R.NextDouble() * .2f - .1f), Quaternion.Euler(0, (float)R.NextDouble() * 50 - 25, 0), Vector3.one);
                k.Box(i % 2 == 0 ? "linen" : "blanket", V(-.1f, 0, -.14f), V(.1f, .006f, .14f));
            }
            k.xf = Matrix4x4.identity;
        });

        /// <summary>叠摞椅：钢管腿框 + 塑料座面 + 靠背</summary>
        static Mesh StackChair() => Kit("StackChair", k =>
        {
            foreach (var x in new[] { -.2f, .2f })
            {
                k.Tube("frame", Round(.04f, V(x, 0, .21f), V(x, .43f, .2f), V(x, .43f, -.19f), V(x, 0, -.22f)), .011f);
                k.Tube("frame", new[] { V(x, .43f, -.19f), V(x, .9f, -.27f) }, .011f);
            }
            k.Box("plastic", V(-.22f, .44f, -.2f), V(.22f, .47f, .22f), .018f);
            k.xf = Matrix4x4.TRS(V(0, .43f, -.2f), Quaternion.Euler(-10, 0, 0), Vector3.one);
            k.Box("plastic", V(-.215f, .2f, -.02f), V(.215f, .47f, .006f), .015f);
            k.xf = Matrix4x4.identity;
        });

        /// <summary>应急灯：壁挂盒 + 两只朝下斜照的灯头，红色灯片</summary>
        static Mesh EmergencyLight() => Kit("EmergencyLight", k =>
        {
            k.Box("plastic", V(-.2f, -.07f, 0), V(.2f, .07f, .11f), .02f);
            k.Box("rubber", V(-.06f, -.055f, .108f), V(.06f, -.035f, .115f));
            foreach (var sx in new[] { -1f, 1f })
            {
                k.xf = Matrix4x4.TRS(V(sx * .13f, .0f, .09f), Quaternion.Euler(35, sx * 18, 0), Vector3.one);
                k.Cyl("plastic", V(0, 0, 0), V(0, 0, .09f), .05f, 14, true, .055f);
                k.Cyl("redLamp", V(0, 0, .09f), V(0, 0, .096f), .045f, 14);
                k.xf = Matrix4x4.identity;
            }
        });

        /// <summary>掉在地上的头灯：松紧带圈 + 灯头 + 后面的电池盒（第 9 层：头灯灭了）</summary>
        static Mesh Headlamp() => Kit("Headlamp", k =>
        {
            k.xf = Matrix4x4.TRS(V(0, .006f, 0), Quaternion.identity, V(1, 1, .82f));
            k.Ring("strap", Vector3.zero, Vector3.up, .09f, .006f, 32, 6);
            k.xf = Matrix4x4.identity;
            k.Box("plastic", V(-.036f, 0, .062f), V(.036f, .046f, .104f), .009f);
            k.Cyl("lampGlass", V(0, .023f, .104f), V(0, .023f, .111f), .018f, 14);
            k.Box("plastic", V(-.03f, 0, -.105f), V(.03f, .034f, -.064f), .006f);
        });

        /// <summary>冷柜墙：3×3 格门，每扇门有门封、门把、两个铰链、空白标签框</summary>
        static Mesh ColdWall() => Kit("ColdWall", k =>
        {
            const float W = 2.4f, H = 2.1f, D = .85f, b = .12f, hw = W / 2;
            k.Box("rubber", V(-hw + .03f, 0, -D + .03f), V(hw - .03f, b, -.04f));
            k.Box("steelPlate", V(-hw, b, -D), V(hw, H, 0), .01f);
            k.Box("steelPlate", V(-hw - .02f, H, -D), V(hw + .02f, H + .07f, .03f), .01f);
            float cw = W / 3, ch = (H - b) / 3;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    float x0 = -hw + c * cw, y0 = b + r * ch, hx = x0 + cw - .13f, yc = y0 + ch * .5f;
                    k.Box("rubber", V(x0 + .025f, y0 + .025f, -.004f), V(x0 + cw - .025f, y0 + ch - .025f, .007f));
                    k.Box("steelPlate", V(x0 + .04f, y0 + .04f, .007f), V(x0 + cw - .04f, y0 + ch - .04f, .045f), .012f);
                    k.Box("chrome", V(hx - .03f, yc - .09f, .044f), V(hx + .03f, yc + .09f, .054f), .004f);
                    k.Tube("chrome", Round(.02f, V(hx, yc - .06f, .05f), V(hx, yc - .06f, .09f), V(hx, yc + .06f, .09f), V(hx, yc + .06f, .05f)), .011f);
                    foreach (var hy in new[] { y0 + .12f, y0 + ch - .2f }) k.Cyl("chrome", V(x0 + .045f, hy, .052f), V(x0 + .045f, hy + .08f, .052f), .012f, 8);
                    k.Box("trim", V(x0 + .15f, y0 + ch - .15f, .044f), V(x0 + .34f, y0 + ch - .09f, .052f), .003f);
                }
        });

        /// <summary>不锈钢台：底座、圆柱、托板、带挡边的台面</summary>
        static Mesh SteelTable() => Kit("SteelTable", k =>
        {
            k.Box("steelPlate", V(-.3f, 0, -.3f), V(.3f, .05f, .3f), .015f);
            k.Cyl("steelPlate", V(0, .05f, 0), V(0, .78f, 0), .1f, 20);
            k.Box("steelPlate", V(-.2f, .76f, -.4f), V(.2f, .82f, .4f), .01f);
            k.Box("steelPlate", V(-.38f, .82f, -1f), V(.38f, .86f, 1f), .01f);
            foreach (var sx in new[] { -1f, 1f }) k.Box("steelPlate", V(sx * .365f - .015f, .86f, -1f), V(sx * .365f + .015f, .9f, 1f), .004f);
            foreach (var sz in new[] { -1f, 1f }) k.Box("steelPlate", V(-.35f, .86f, sz * .985f - .015f), V(.35f, .9f, sz * .985f + .015f), .004f);
            k.Cyl("void", V(0, .858f, .88f), V(0, .864f, .88f), .03f, 12);
        });

        static void Wheel(MeshKit k, Vector3 c, Vector3 axis, float R)
        {
            k.Ring("redwheel", c, axis, R, .014f, 28, 8);
            var q = Quaternion.FromToRotation(Vector3.up, axis);
            for (int i = 0; i < 3; i++) { k.xf = Matrix4x4.TRS(c, q * Quaternion.Euler(0, i * 60, 0), Vector3.one); k.Box("redwheel", V(-R, -.008f, -.01f), V(R, .008f, .01f)); }
            k.xf = Matrix4x4.identity; k.Cyl("frame", c - axis * .02f, c + axis * .03f, .025f, 10);
        }

        static void Gauge(MeshKit k, Vector3 c, float r, float needle)
        {
            k.Cyl("frame", c, c + V(0, 0, .05f), r, 20);
            k.Cyl("linen", c + V(0, 0, .05f), c + V(0, 0, .052f), r * .88f, 20);
            k.Ring("brass", c + V(0, 0, .052f), Vector3.forward, r * .93f, .008f, 24, 6);
            k.xf = Matrix4x4.TRS(c + V(0, 0, .053f), Quaternion.Euler(0, 0, needle), Vector3.one); k.Box("void", V(-.003f, -.01f, 0), V(.003f, r * .75f, .003f));
            k.xf = Matrix4x4.identity;
        }

        /// <summary>锅炉：卧式筒体 + 碟形封头 + 铆接箍、鞍座、人孔、出口立管（接到墙上的总管）、压力表、阀门手轮</summary>
        static Mesh Boiler() => Kit("Boiler", k =>
        {
            const float L = 2.6f, R = .7f, cy = .95f;
            k.Cyl("boiler", V(-L / 2, cy, 0), V(L / 2, cy, 0), R, 32, false);
            k.xf = Matrix4x4.TRS(V(L / 2, cy, 0), Quaternion.Euler(0, 0, -90), Vector3.one);
            k.Lathe("boiler", new[] { (R, 0f), (R * .96f, .08f), (R * .72f, .17f), (R * .38f, .21f), (0f, .22f) }, 32);
            k.xf = Matrix4x4.TRS(V(-L / 2, cy, 0), Quaternion.Euler(0, 0, 90), Vector3.one);
            k.Lathe("boiler", new[] { (R, 0f), (R * .96f, .08f), (R * .72f, .17f), (R * .38f, .21f), (0f, .22f) }, 32);
            k.xf = Matrix4x4.identity;
            foreach (var x in new[] { -1.22f, -.4f, .4f, 1.22f }) k.Ring("boiler", V(x, cy, 0), Vector3.right, R + .006f, .016f, 40, 6);
            foreach (var x in new[] { -.8f, .8f })
            {
                k.Box("rust", V(x - .14f, 0, -.55f), V(x + .14f, .04f, .55f), .008f);
                k.Box("rust", V(x - .1f, .04f, -.5f), V(x + .1f, .5f, .5f), .008f);
            }
            k.Cyl("boiler", V(-.2f, 1.55f, 0), V(-.2f, 1.76f, 0), .22f, 22);
            k.Cyl("boiler", V(-.2f, 1.76f, 0), V(-.2f, 1.81f, 0), .27f, 22);
            for (int i = 0; i < 8; i++) { var p = V(-.2f, 1.81f, 0) + Quaternion.Euler(0, i * 45, 0) * V(.235f, 0, 0); k.Cyl("frame", p, p + V(0, .02f, 0), .014f, 6); }
            k.Tube("rust", Round(.18f, V(.8f, 1.5f, 0), V(.8f, 3.8f, 0), V(.8f, 3.8f, -.65f)), .08f, 12);
            k.Cyl("rust", V(.8f, 1.62f, 0), V(.8f, 1.67f, 0), .13f, 16);
            k.Cyl("rust", V(.8f, 3.0f, 0), V(.8f, 3.05f, 0), .13f, 16);
            k.Cyl("frame", V(-.6f, 1.2f, .55f), V(-.6f, 1.2f, .84f), .016f, 8);
            Gauge(k, V(-.6f, 1.2f, .84f), .09f, -40);
            k.Cyl("frame", V(.35f, 1.15f, .6f), V(.35f, 1.15f, .9f), .03f, 10);
            Wheel(k, V(.35f, 1.15f, .92f), Vector3.forward, .14f);
        });

        /// <summary>沿墙的总管：在走廊口上方过（3.8 米），管卡、托架、法兰、一只阀门</summary>
        static Mesh WallPipe() => Kit("WallPipe", k =>
        {
            const float y = 3.8f;
            k.Cyl("rust", V(-6.3f, y, 0), V(6.3f, y, 0), .1f, 14, false);
            for (float x = -5.6f; x <= 5.7f; x += 1.6f)
            {
                k.Ring("frame", V(x, y, 0), Vector3.right, .104f, .01f, 20, 5);
                k.Box("frame", V(x - .025f, y - .02f, -.205f), V(x + .025f, y + .02f, -.1f), .004f);
            }
            foreach (var x in new[] { -4.4f, -.8f, 3.6f }) k.Cyl("rust", V(x - .03f, y, 0), V(x + .03f, y, 0), .15f, 16);
            k.Cyl("frame", V(-3.2f, y + .09f, 0), V(-3.2f, y + .3f, 0), .02f, 8);
            Wheel(k, V(-3.2f, y + .3f, 0), Vector3.up, .15f);
        });

        /// <summary>库房货架：四根方管立柱、五层带折边的层板、背后的交叉拉条，层板上随机码着纸箱（封箱带）</summary>
        static Mesh Shelf(int v) => Kit("Shelf" + v, k =>
        {
            const float hw = .9f, d = .25f, H = 2f; var R = new System.Random(40 + v);
            float Rn(float a, float b) => a + (float)R.NextDouble() * (b - a);
            foreach (var x in new[] { -hw + .02f, hw - .02f }) foreach (var z in new[] { -d + .02f, d - .02f })
                {
                    k.Box("green", V(x - .02f, 0, z - .02f), V(x + .02f, H, z + .02f), .003f);
                    k.Box("rubber", V(x - .03f, 0, z - .03f), V(x + .03f, .012f, z + .03f));
                }
            k.Tube("green", new[] { V(-hw + .03f, .15f, -d + .005f), V(hw - .03f, 1.85f, -d + .005f) }, .006f, 5);
            k.Tube("green", new[] { V(hw - .03f, .15f, -d + .012f), V(-hw + .03f, 1.85f, -d + .012f) }, .006f, 5);
            foreach (var y in new[] { .12f, .55f, .98f, 1.41f, 1.84f })
            {
                k.Box("green", V(-hw, y, -d), V(hw, y + .025f, d), .004f);
                k.Box("green", V(-hw, y - .03f, d - .012f), V(hw, y, d), .002f);
                if (y > 1.8f) continue;
                float x = -hw + .05f;
                while (true)
                {
                    float w = Rn(.22f, .45f); if (x + w > hw - .04f) break;
                    if (R.NextDouble() < .18) { x += w * .6f; continue; }
                    float h = Rn(.18f, .37f), dd = Rn(.28f, .46f), b = y + .025f;
                    k.Box("card", V(x, b, -dd / 2), V(x + w, b + h, dd / 2), .006f);
                    k.Box("tape", V(x + w / 2 - .025f, b + h - .002f, -dd / 2 - .002f), V(x + w / 2 + .025f, b + h + .002f, dd / 2 + .002f));
                    x += w + Rn(.02f, .06f);
                }
            }
        });

        /// <summary>地上一摞纸箱（稍微错开、歪一点）</summary>
        static Mesh BoxStack(int v) => Kit("BoxStack" + v, k =>
        {
            var R = new System.Random(70 + v); float y = 0;
            for (int i = 0, n = 2 + v % 3; i < n; i++)
            {
                float w = .5f - i * .05f + (float)R.NextDouble() * .1f, d = .4f + (float)R.NextDouble() * .1f, h = .3f + (float)R.NextDouble() * .12f;
                k.xf = Matrix4x4.TRS(V((float)R.NextDouble() * .08f - .04f, y, (float)R.NextDouble() * .08f - .04f), Quaternion.Euler(0, (float)R.NextDouble() * 16 - 8, 0), Vector3.one);
                k.Box("card", V(-w / 2, 0, -d / 2), V(w / 2, h, d / 2), .008f);
                k.Box("tape", V(-.025f, h - .002f, -d / 2 - .002f), V(.025f, h + .002f, d / 2 + .002f));
                y += h + .001f;
            }
            k.xf = Matrix4x4.identity;
        });

        /// <summary>井口一圈黄黑警示条（地下室）</summary>
        static Mesh HazardRing() => Kit("HazardRing", k =>
        {
            const float a = 2.56f, b = 2.72f, y = .0025f;
            void Q(float x0, float z0, float x1, float z1) => k.Quad("hazard", V(x0, y, z0), V(x1, y, z0), V(x1, y, z1), V(x0, y, z1), Vector3.up);
            Q(-b, a, b, b); Q(-b, -b, b, -a); Q(-b, -a, -a, a); Q(a, -a, b, a);
        });

        /// <summary>石块：球面被十几个随机平面削出棱面，再压扁、沉进地里一点。只用石头一种材质</summary>
        static Mesh Rock(int seed, float size, float flat = .62f)
        {
            string key = $"Rock{seed}_{Mathf.RoundToInt(size * 100)}";
            if (setCache.TryGetValue(key, out var cm) && cm) return cm;
            var R = new System.Random(seed);
            var planes = new List<(Vector3 n, float d)>();
            for (int i = 0; i < 14; i++) { var n = RandDir(R); planes.Add((n, .72f + (float)R.NextDouble() * .24f)); }
            const int nu = 28, nv = 16; var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    float th = Mathf.PI * j / nv, ph = Mathf.PI * 2 * i / nu;
                    var dir = V(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float r = 1;
                    foreach (var (n, d) in planes) { float c = Vector3.Dot(dir, n); if (c > .01f) r = Mathf.Min(r, d / c); }
                    r *= 1 + (Mathf.PerlinNoise(dir.x * 3 + seed, dir.z * 3 + dir.y * 2) - .5f) * .08f;
                    var p = dir * r * size * .5f; p.y *= flat; p.y = Mathf.Max(p.y + size * .5f * flat * .72f, -.03f);
                    v.Add(p); uv.Add(new Vector2(ph * size * .5f, p.y * 1.4f));
                }
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++) { int a = j * (nu + 1) + i, b = a + nu + 1; t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b }); }
            var m = new Mesh { name = key }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            MeshKit.Orders[key] = new[] { "stone" };
            var path = SetDir + key + ".asset"; AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(m, path);
            setCache[key] = m; return m;
        }
        static Vector3 RandDir(System.Random R) { Vector3 n; do n = V((float)R.NextDouble() * 2 - 1, (float)R.NextDouble() * 2 - 1, (float)R.NextDouble() * 2 - 1); while (n.sqrMagnitude > 1 || n.sqrMagnitude < .05f); return n.normalized; }

        // ───────────────────────── 每层布景 ─────────────────────────
        /// <summary>第 1 层 大厅：护士台、药车、长椅、担架、输液架、屏风、药柜、轮椅（原来的一套）</summary>
        static void SetLobby(Transform s)
        {
            BuildDesk(s, new Vector3(4.1f, 0, -5.72f));
            AddP2(s, "medcart", 1.0f, V(-2.35f, 0, -5.75f), 170);
            AddP2(s, "bench", .85f, V(-3.9f, 0, -5.75f), 0);
            AddP2(s, "bench", .85f, V(-5.75f, 0, -3.9f), 90);
            AddP2(s, "gurney", .95f, V(4.7f, 0, 4.4f), 118);
            AddP2(s, "ivstand", 1.9f, V(5.4f, 0, 3.0f), 30);
            AddP2(s, "screen", 1.75f, V(-4.9f, 0, 4.9f), 45);
            AddP2(s, "cabinet", 1.95f, V(5.9f, 0, -3.75f), -90);
            AddP2(s, "cabinet", 1.95f, V(-5.9f, 0, 3.65f), 90);
            AddP2(s, "wheelchair", 1.0f, V(-3.3f, 0, 5.4f), 200);
            AddP2(s, "wheelchair", 1.0f, V(.85f, 0, 21.5f), 195);
            AddP2(s, "gurney", .95f, V(-.98f, 0, -16f), -51);
            AddP2(s, "ivstand", 1.9f, V(.98f, 0, -13f), 60);
            AddP2(s, "medcart", 1.0f, V(18f, 0, .95f), -90);
            AddP2(s, "screen", 1.75f, V(-14f, 0, -1.2f), 146);
        }

        /// <summary>第 2 层 候诊区：一排排连椅、角上的茶几、北墙走廊口上方的钟停在四点</summary>
        static void SetWaiting(Transform s)
        {
            var row = ChairRow(3); var row4 = ChairRow(4); var tbl = LowTable();
            for (int w = 0; w < 4; w++) foreach (var t in new[] { 3.85f, -3.85f }) Add(s, row, WP(w, t, .42f), WY(w));
            for (int i = 0; i < 4; i++) foreach (var z in new[] { 11f, 19.5f }) Add(s, row4, AP(i, -1.6f + .42f, z), 90 * i + 90);
            foreach (var (x, z) in new[] { (5.55f, 5.55f), (-5.55f, 5.55f), (5.55f, -5.55f), (-5.55f, -5.55f) }) Add(s, tbl, V(x, 0, z), 45 + x * 3);
            Add(s, WallClock(), WP(0, 0, .006f, 4.02f), WY(0), block: false, shadow: 0);
            Add(s, WallClock(), WP(2, 0, .006f, 4.02f), WY(2), block: false, shadow: 0);
            // 中景：一把椅子单独拖到井口边，正对着井（有人在这里等了很久）；另一把翻倒
            var mp = V(3.3f, 0, 3.25f); Add(s, SideChair(), mp, YawTo(mp, Vector3.zero));
            Add(s, StackChair(), V(-3.3f, 0, -3.2f), 215, V(0, 0, 90));
        }

        /// <summary>第 3 层 病房：病床、床头柜、隔帘、输液架；有一张床边拉着一把椅子（有人在床边叫你的名字）</summary>
        static void SetWard(Transform s)
        {
            var bed = Bed(); var loc = Locker();
            foreach (int w in new[] { 1, 3 })
                foreach (var t in new[] { 3.4f, -3.4f, -5.3f }) { Add(s, bed, WP(w, t, 1.02f), WY(w)); Add(s, loc, WP(w, t + .8f, .23f), WY(w)); }
            var cp = WP(1, 4.35f, 1.25f); Add(s, SideChair(), cp, YawTo(cp, WP(1, 3.4f, 1.1f)) + 14);
            AddP2(s, "screen", 1.75f, WP(3, 5.25f, .55f), WY(3) + 90);
            AddP2(s, "ivstand", 1.9f, WP(1, -4.35f, 1.6f), 20);
            AddP2(s, "ivstand", 1.9f, WP(3, -4.35f, 1.6f), 200);
            AddP2(s, "wheelchair", 1.0f, WP(0, 3.6f, .7f), WY(0) + 15);
            AddP2(s, "medcart", 1.0f, WP(2, -4.3f, .45f), WY(2));
            // 中景：一根输液架被推到井口边，一把椅子朝着井
            AddP2(s, "ivstand", 1.9f, V(-3.48f, 0, 3.48f), 70);
            var wp = V(3.25f, 0, -3.2f); Add(s, SideChair(), wp, YawTo(wp, Vector3.zero));
        }

        /// <summary>第 4 层 走廊：担架、轮椅、药车、输液架沿墙停着，越往里越暗（山路很窄，头灯只照得到脚前一步）</summary>
        static void SetCorridor(Transform s)
        {
            for (int i = 0; i < 4; i++)
            {
                AddP2(s, "gurney", .95f, AP(i, 1.0f, 12.5f), 90 * i + (i % 2 == 0 ? 3 : 177));
                AddP2(s, "wheelchair", 1.0f, AP(i, -1.0f, 17.5f), 90 * i + 160);
                if (i % 2 == 0) AddP2(s, "medcart", 1.0f, AP(i, 1.1f, 24f), 90 * i - 90); else AddP2(s, "ivstand", 1.9f, AP(i, 1.1f, 23f), 90 * i + 40);
                Add(s, StackChair(), AP(i, -1.15f, 9.2f), 90 * i + 90);
            }
            AddP2(s, "gurney", .95f, WP(1, 4.3f, .55f), WY(1) + 90);
            AddP2(s, "gurney", .95f, WP(3, -4.3f, .55f), WY(3) + 90);
            AddP2(s, "wheelchair", 1.0f, WP(0, -4.6f, .7f), WY(0) - 20);
            AddP2(s, "wheelchair", 1.0f, WP(2, 4.4f, .7f), WY(2) + 25);
            AddP2(s, "ivstand", 1.9f, WP(0, 4.5f, .4f), 0);
            var sc = StackChair();
            foreach (var (w, t) in new[] { (1, -4.0f), (1, -4.6f), (3, 4.2f), (2, -4.4f) }) Add(s, sc, WP(w, t, .35f), WY(w));
            // 中景：一辆轮椅背对着井、一把折叠椅
            var cw2 = V(-3.58f, 0, -3.58f); AddP2(s, "wheelchair", 1.0f, cw2, YawTo(cw2, Vector3.zero) + 180);
            Add(s, StackChair(), V(3.3f, 0, 3.3f), 130);
        }

        /// <summary>第 5 层 礼拜堂：南北两侧长椅都朝着中间的井；东西两侧是祭台、许愿蜡烛架、落地烛台（要在山顶看一次日出）</summary>
        static void SetChapel(Transform s)
        {
            var pew = Pew();
            foreach (int w in new[] { 0, 2 }) foreach (var t in new[] { 4.1f, -4.1f }) foreach (var d in new[] { 1.5f, 2.6f }) Add(s, pew, WP(w, t, d), WY(w));
            Add(s, Altar(), WP(1, 4.2f, .45f), WY(1));
            Add(s, Votive(), WP(1, -4.3f, .3f), WY(1));
            Add(s, Votive(), WP(3, 4.3f, .3f), WY(3));
            Add(s, Altar(), WP(3, -4.2f, .45f), WY(3));
            var tc = TallCandle();
            foreach (var (w, t) in new[] { (1, 5.4f), (1, 3.0f), (3, -5.4f), (3, -3.0f) }) Add(s, tc, WP(w, t, .45f), 0);
            // 中景：两座落地烛台立在井口斜角，像是给井点的
            Add(s, TallCandle(), V(3.1f, 0, 3.1f), 0); Add(s, TallCandle(), V(-3.1f, 0, -3.1f), 0);
        }

        /// <summary>第 6 层 重症监护：病床旁是监护仪和输液架；一张床边的椅子贴得很近（她握着你的手）</summary>
        static void SetICU(Transform s)
        {
            var bed = Bed(); var mon = Monitor(); var loc = Locker();
            foreach (int w in new[] { 0, 2 })
                foreach (var t in new[] { 4.0f, -4.0f })
                {
                    Add(s, bed, WP(w, t, 1.02f), WY(w));
                    float side = Mathf.Sign(t);
                    Add(s, mon, WP(w, t + side * .85f, .4f), WY(w) + 20 * side);
                    AddP2(s, "ivstand", 1.9f, WP(w, t - side * .82f, .45f), w * 90 + t * 10);
                }
            var cp = WP(0, 4.92f, 1.3f); Add(s, SideChair(), cp, YawTo(cp, WP(0, 4.0f, 1.15f)));
            Add(s, loc, WP(1, 4.4f, .23f), WY(1)); Add(s, loc, WP(3, -4.4f, .23f), WY(3));
            AddP2(s, "screen", 1.75f, WP(1, -4.4f, .55f), WY(1) + 90);
            AddP2(s, "screen", 1.75f, WP(3, 4.4f, .55f), WY(3) + 90);
            // 中景：一台监护仪被拖到井边（线还连着什么），一把椅子正对着井
            var mm = V(3.3f, 0, -3.3f); Add(s, Monitor(), mm, YawTo(mm, Vector3.zero));
            var mc = V(-3.3f, 0, 3.3f); Add(s, SideChair(), mc, YawTo(mc, Vector3.zero));
        }

        /// <summary>第 7 层 冷库：东西墙的冷柜门、两张不锈钢台、器械车，蓝白冷光（你回头看了一眼来时的路）</summary>
        static void SetMorgue(Transform s)
        {
            var cw = ColdWall();
            foreach (int w in new[] { 1, 3 }) foreach (var t in new[] { 4.25f, -4.25f }) Add(s, cw, WP(w, t, .87f), WY(w), shadow: .6f);
            Add(s, SteelTable(), WP(0, -4.3f, 1.3f), WY(0));
            Add(s, SteelTable(), WP(2, -4.3f, 1.3f), WY(2));
            Add(s, Trolley(), WP(0, 4.4f, .45f), WY(0) + 90);
            Add(s, Trolley(), WP(2, 4.6f, .45f), WY(2) + 90);
            // 中景：一辆器械车停在井口斜角
            Add(s, Trolley(), V(3.48f, 0, -3.45f), 35);
        }

        /// <summary>第 8 层 手术区：西北角一台手术台 + 吊顶无影灯；监护仪、器械车、氧气瓶（指尖上夹着什么。滴，滴，滴）</summary>
        static void SetSurgery(Transform s)
        {
            Add(s, ORTable(), WP(3, 4.7f, 1.25f), WY(3));
            Add(s, ORLamp(), V(-5.95f, KitBuilder.HallH - .01f, 4.7f), 0, block: false, shadow: 0);
            Add(s, Monitor(), WP(0, -5.6f, .45f), WY(0) + 30);
            Add(s, Trolley(), WP(3, 3.4f, .5f), WY(3));
            Add(s, ORTable(), WP(1, 4.7f, 1.25f), WY(1));
            Add(s, Monitor(), WP(1, 3.6f, .45f), WY(1) - 25);
            Add(s, Trolley(), WP(2, 4.2f, .5f), WY(2) + 90);
            Add(s, O2Rack(), WP(2, -3.6f, .2f), WY(2));
            Add(s, O2Rack(), WP(0, 3.6f, .2f), WY(0));
            AddP2(s, "ivstand", 1.9f, WP(3, 5.6f, 1.6f), 15);
            AddP2(s, "screen", 1.75f, WP(1, 5.6f, .6f), WY(1) + 90);
            // 中景：器械车和输液架被留在井口边
            Add(s, Trolley(), V(-3.3f, 0, -3.3f), -30);
            AddP2(s, "ivstand", 1.9f, V(3.5f, 0, 3.5f), 110);
        }

        /// <summary>第 9 层 停电：只剩应急灯的红光，椅子翻倒一地，一只药柜倒在地上；墙角一盏灭了的头灯（头灯灭了，你没有停下）</summary>
        static void SetOutage(Transform s)
        {
            var el = EmergencyLight();
            for (int w = 0; w < 4; w++) foreach (var t in new[] { 4.5f, -4.5f }) Add(s, el, WP(w, t, .002f, 2.7f), WY(w), block: false, shadow: 0);
            var sc = StackChair();
            foreach (var (x, z, yaw, tilt) in new[] {
                (4.2f, 3.6f, 30f, Vector3.zero), (5.0f, 3.1f, 75f, V(0, 0, 90)), (-4.5f, 4.8f, 160f, V(-90, 0, 0)), (-5.4f, -3.5f, 200f, Vector3.zero),
                (3.4f, -5.2f, -20f, V(0, 0, -90)), (-3.2f, -5.6f, 15f, Vector3.zero), (5.6f, -4.2f, 130f, Vector3.zero), (-3.6f, 4.0f, 250f, V(0, 0, 90)),
                (3.1f, 5.5f, 95f, V(90, 0, 0)), (-5.6f, -4.9f, 300f, V(0, 0, -90)) })
                Add(s, sc, V(x, 0, z), yaw, tilt);
            AddP2(s, "cabinet", 1.95f, WP(0, -4.3f, 1.25f), WY(0) + 90, .15f, V(-90, 0, 0));
            AddP2(s, "cabinet", 1.95f, WP(2, 4.0f, .3f), WY(2));
            AddP2(s, "wheelchair", 1.0f, WP(1, -5.0f, .8f), WY(1) + 40);
            Add(s, Headlamp(), V(5.35f, 0, 2.35f), 205, shadow: .5f);
        }

        /// <summary>第 10 层 锅炉房：四台卧式锅炉、沿墙一圈总管、阀门、压力表，热橙色（风太大，听不清她在喊什么）</summary>
        static void SetBoiler(Transform s)
        {
            var b = Boiler(); var p = WallPipe();
            foreach (int w in new[] { 1, 3 }) foreach (var t in new[] { 4.3f, -4.3f }) Add(s, b, WP(w, t, .85f), WY(w));
            for (int w = 0; w < 4; w++) Add(s, p, WP(w, 0, .2f), WY(w), block: false, shadow: 0);
            Add(s, BoxStack(1), WP(0, 4.4f, .5f), WY(0) + 10);
            Add(s, BoxStack(2), WP(2, -3.85f, .5f), WY(2) - 6);
            // 中景：两摞纸箱堆在井口斜角
            Add(s, BoxStack(3), V(3.35f, 0, -3.35f), 25); Add(s, BoxStack(0), V(-3.35f, 0, 3.4f), -15);
        }

        /// <summary>第 11 层 地下库房：货架、纸箱、头顶的管道；井口围了一圈黄黑警示条（她喊的是：注意脚下）</summary>
        static void SetBasement(Transform s)
        {
            int v = 0;
            foreach (int w in new[] { 0, 2 }) foreach (var t in new[] { 4.0f, -4.0f }) Add(s, Shelf(v++ % 3), WP(w, t, .27f), WY(w));
            Add(s, Shelf(1), WP(1, -4.0f, .27f), WY(1)); Add(s, Shelf(2), WP(3, -4.0f, .27f), WY(3));
            foreach (var (x, z, k) in new[] { (5.5f, 5.4f, 0), (-5.4f, 5.5f, 1), (5.4f, -5.5f, 2), (-5.5f, -5.4f, 3), (5.6f, 2.75f, 4), (-5.7f, 3.4f, 5) }) Add(s, BoxStack(k), V(x, 0, z), 20 * k + 7);
            var p = WallPipe();
            for (int w = 0; w < 4; w++) Add(s, p, WP(w, 0, .2f, .25f), WY(w), block: false, shadow: 0);
            Add(s, HazardRing(), Vector3.zero, 0, block: false, shadow: 0);
            // 中景：两摞纸箱靠在警示条外
            Add(s, BoxStack(4), V(3.4f, 0, 3.35f), 40); Add(s, BoxStack(5), V(-3.4f, 0, -3.35f), -25);
        }

        /// <summary>第 12 层 井底：医院的地面变成了山路的碎石，墙根堆着大石块，天快亮的冷白（你踩空了）</summary>
        static void SetBottom(Transform s)
        {
            foreach (var (x, z, sz, seed) in new[] { (4.6f, 5.4f, 1.3f, 1), (-5.3f, 4.4f, 1.1f, 2), (5.5f, -4.0f, 1.5f, 3), (-4.0f, -5.5f, 1.2f, 4), (5.6f, 3.2f, .7f, 5), (-3.4f, 5.7f, .8f, 6), (3.0f, -5.8f, .7f, 7), (-5.7f, -3.1f, .9f, 8) })
                Add(s, Rock(seed, sz), V(x, 0, z), seed * 47, shadow: 1.2f);
            var R = new System.Random(91); int n = 0;
            while (n < 18)
            {
                var p = V((float)R.NextDouble() * 12.4f - 6.2f, 0, (float)R.NextDouble() * 12.4f - 6.2f);
                float ax = Mathf.Abs(p.x), az = Mathf.Abs(p.z);
                if (ax < 3.3f && az < 3.3f) continue;                       // 离玩区远一点
                if (ax < 2.1f || az < 2.1f) continue;     // 通往走廊口的十字通道留出来
                Add(s, Rock(100 + n, .18f + (float)R.NextDouble() * .32f), p, n * 61, shadow: .9f); n++;
            }
            for (int i = 0; i < 4; i++) foreach (var (x, z, sz) in new[] { (-1.1f, 12f, .8f), (1.15f, 18f, .6f), (-1.05f, 25f, 1.0f) }) Add(s, Rock(200 + i * 3 + (int)z, sz), AP(i, x, z), i * 33 + z, shadow: 1.2f);
            // 中景：两块中等石头滚到了井口斜角
            Add(s, Rock(9, .5f), V(3.4f, 0, -3.4f), 80, shadow: 1.1f); Add(s, Rock(10, .45f), V(-3.45f, 0, 3.35f), 200, shadow: 1.1f);
        }

        struct TDef { public string name, tex; public float tile, k, gloss, rough, fogK; public bool grid; public Vector2 uv2; public Color light, shaft, tube, fog; public System.Action<Transform> set; }
        static TDef Def(string name, string tex, float tile, float k, float gloss, float rough, bool grid, Vector2 uv2, Color light, Color shaft, Color tube, Color fog, float fogK, System.Action<Transform> set)
            => new TDef { name = name, tex = tex, tile = tile, k = k, gloss = gloss, rough = rough, grid = grid, uv2 = uv2, light = light, shaft = shaft, tube = tube, fog = fog, fogK = fogK, set = set };
        static Color C(float r, float g, float b) => new Color(r, g, b);

        // 网格类地面（地砖、棋盘格、马赛克）的单格边长都整除 0.75 米，地砖的贴图错开量也是 0.75 米的整数倍：格子正好落在可塌砖的缝上
        static readonly TDef[] Themes =
        {
            Def("大厅", null, 0, 0, 0, 0, false, default, Color.white, Color.white, Color.white, C(.012f, .022f, .024f), 1, SetLobby),
            Def("候诊区", "fl_checker", 1 / 2.25f, .42f, .3f, .18f, true, new Vector2(1 / 3f, 2 / 3f), C(.86f, .94f, 1.08f), C(.85f, .95f, 1.1f), C(.85f, .95f, 1.1f), C(.01f, .02f, .03f), 1, SetWaiting),
            Def("病房", "fl_vct", 1 / 1.5f, .45f, .28f, .2f, true, new Vector2(.5f, .25f), C(1.06f, .97f, .86f), C(1.1f, .95f, .8f), C(1.08f, .98f, .85f), C(.016f, .02f, .02f), 1, SetWard),
            Def("走廊", "fl_lino2", 1 / 3f, .7f, .2f, .3f, false, default, C(.82f, .9f, .88f), C(.8f, .9f, .9f), C(.75f, .85f, .82f), C(.01f, .018f, .02f), 1.35f, SetCorridor),
            Def("礼拜堂", "fl_parquet", 1 / 1.5f, .62f, .22f, .28f, true, new Vector2(.5f, .5f), C(1.12f, .88f, .64f), C(1.25f, .85f, .5f), C(1.1f, .8f, .5f), C(.026f, .018f, .012f), 1.05f, SetChapel),
            Def("重症监护", "fl_rubber", 1 / 1.5f, 1.0f, .08f, .5f, false, default, C(.95f, 1.02f, 1.04f), C(.9f, 1f, 1.05f), C(.92f, 1f, 1.05f), C(.012f, .022f, .026f), 1, SetICU),
            Def("冷库", "fl_hex", 1f, .36f, .32f, .16f, false, default, C(.78f, .92f, 1.12f), C(.7f, .92f, 1.2f), C(.75f, .92f, 1.18f), C(.008f, .018f, .03f), 1.1f, SetMorgue),
            Def("手术区", "fl_surgery", 1 / 1.5f, .4f, .35f, .14f, true, new Vector2(.5f, .25f), C(.9f, 1.02f, 1.1f), C(.75f, .95f, 1.15f), C(.9f, 1.02f, 1.12f), C(.012f, .024f, .03f), 1, SetSurgery),
            Def("停电", "fl_epoxy", 1 / 3f, .5f, .22f, .25f, false, default, C(1.12f, .52f, .44f), C(1.4f, .38f, .26f), C(1.25f, .26f, .2f), C(.03f, .01f, .01f), 1.15f, SetOutage),
            Def("锅炉房", "fl_tread", 1f, .95f, .3f, .3f, false, default, C(1.15f, .78f, .5f), C(1.3f, .72f, .36f), C(1.15f, .72f, .4f), C(.03f, .017f, .008f), 1.25f, SetBoiler),
            Def("地下库房", "fl_concrete", 1 / 4f, .5f, .06f, .6f, false, default, C(1.06f, .9f, .62f), C(1.15f, .85f, .5f), C(1.1f, .85f, .5f), C(.022f, .019f, .01f), 1.15f, SetBasement),
            Def("井底", "fl_rock", 1 / 3f, .85f, .02f, .8f, false, default, C(.98f, .97f, 1.06f), C(.95f, .97f, 1.1f), C(.95f, .98f, 1.05f), C(.03f, .028f, .034f), .85f, SetBottom),
        };

        static Material FloorMat(TDef t, Material src, bool slab)
            => DLDArt.Mat($"K_fl{(slab ? "S" : "F")}_{t.tex}", "DLD/Lit", m =>
            {
                m.CopyPropertiesFromMaterial(src);
                m.SetTexture("_BaseMap", T(t.tex)); m.SetTextureScale("_BaseMap", Vector2.one * t.tile);
                m.SetTexture("_NormalMap", T(t.tex + "_n")); m.SetTexture("_MaskMap", T(t.tex + "_m"));
                m.SetColor("_BaseColor", new Color(t.k, t.k, t.k)); m.SetFloat("_Gloss", t.gloss); m.SetFloat("_Rough", t.rough);
                if (!slab) m.SetFloat("_Grid", 0);
                if (t.grid) { m.SetFloat("_UV2Scale", 1); m.SetVector("_UV2Off", new Vector4(t.uv2.x, t.uv2.y, 0, 0)); }
            });

        /// <summary>12 套布景都搭出来（先全部激活：后面散落的纸要避开所有布景），返回每层的根</summary>
        static GameObject[] BuildSets(Transform hallRoot, Dictionary<string, Material> mats)
        {
            setCache.Clear(); SetMats(mats);
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad); quadMesh = tmp.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(tmp);
            var root = new GameObject("Sets").transform; root.SetParent(hallRoot, false);
            var sets = new GameObject[Themes.Length];
            for (int i = 0; i < Themes.Length; i++)
            {
                var g = new GameObject($"Set{i + 1:00}_{Themes[i].name}"); g.transform.SetParent(root, false);
                Themes[i].set(g.transform); sets[i] = g;
            }
            return sets;
        }

        /// <summary>换装器：记下水磨石地面 / 地砖顶面两种基础材质，每层一套替换材质 + 灯色 + 雾 + 布景</summary>
        static void BuildDresser(Transform world, SceneLook look, Dictionary<string, Material> mats, GameObject[] sets)
        {
            var d = new GameObject("LayerDresser").AddComponent<LayerDresser>(); d.transform.SetParent(world, false);
            d.look = look; d.baseFloor = mats["terrazzo"]; d.baseSlab = mats["slabTop"];
            d.themes = Themes.Select((t, i) => new LayerDresser.Theme
            {
                name = t.name, floor = t.tex == null ? null : FloorMat(t, mats["terrazzo"], false), slab = t.tex == null ? null : FloorMat(t, mats["slabTop"], true),
                light = t.light, shaft = t.shaft, tube = t.tube, fog = t.fog, fogK = t.fogK, set = sets[i],
            }).ToArray();
            var gr = Object.FindFirstObjectByType<GameRoot>(FindObjectsInactive.Include);
            if (gr) { gr.dresser = d; d.lights = gr.lights; EditorUtility.SetDirty(gr); } else Debug.LogError("没找到 GameRoot：每层换装接不上");
            for (int i = 1; i < sets.Length; i++) sets[i].SetActive(false);
            AssetDatabase.SaveAssets();
        }
    }
}
