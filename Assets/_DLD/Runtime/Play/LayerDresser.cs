using System.Collections.Generic;
using UnityEngine;

namespace DLD.Play
{
    /// <summary>
    /// 每层换装（12-08）：同一座医院往下走，每一层都换一身——地面材质、灯光冷暖、竖井里灯的颜色、雾色，
    /// 困难模式下还有这一层自己的一组布景（候诊椅、礼拜堂长椅、冷藏柜门、锅炉管道……）。
    /// 地面换的是材质引用（不改材质资产本身）：所有用水磨石地面 / 地砖顶面的渲染器在开局时记下来，进层时整体换掉。
    /// 简单 / 普通是透视模式，看不到医院，但地砖和井里的灯色照样跟着层变
    /// </summary>
    public class LayerDresser : MonoBehaviour
    {
        [System.Serializable]
        public class Theme
        {
            public string name;
            public Material floor, slab;                      // 大厅 / 走廊的地面、可塌的地砖顶面
            public Color light = Color.white, shaft = Color.white, tube = Color.white;      // 场景灯光的冷暖、竖井里的灯、灯管自己的颜色
            public Color fog = new Color(.012f, .022f, .024f); public float fogK = 1;
            public GameObject set;                            // 这一层的布景（只在困难模式的医院里）
        }

        public SceneLook look; public LightDirector lights; public Material baseFloor, baseSlab; public Theme[] themes;
        public static float FogK = 1;
        readonly List<(Renderer r, int slot, bool slab)> targets = new();
        int cur = -2;

        void Collect()
        {
            if (targets.Count > 0) return;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == baseFloor) targets.Add((r, i, false));
                    else if (ms[i] == baseSlab) targets.Add((r, i, true));
                }
            }
        }

        /// <summary>换到第 idx 层（-1 = 标题页 / 新手教学：用第一层大厅的样子）</summary>
        public void Apply(int idx)
        {
            if (themes == null || themes.Length == 0) return;
            Collect();
            int k = Mathf.Clamp(idx, 0, themes.Length - 1);
            if (k == cur) return;
            cur = k; var t = themes[k];
            foreach (var (r, slot, slab) in targets)
            {
                if (!r) continue;
                var ms = r.sharedMaterials; var want = slab ? (t.slab ? t.slab : baseSlab) : (t.floor ? t.floor : baseFloor);
                if (ms[slot] == want) continue;
                ms[slot] = want; r.sharedMaterials = ms;
            }
            for (int i = 0; i < themes.Length; i++) if (themes[i].set) themes[i].set.SetActive(i == k);
            if (look) { look.lightTint = t.light; look.shaftTint = t.shaft; look.fogColor = t.fog; look.Apply(); }
            FogK = t.fogK;
            if (lights) lights.Tint(t.tube);
        }
    }
}
