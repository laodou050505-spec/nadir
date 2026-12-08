using UnityEngine;

namespace DLD.Play
{
    /// <summary>
    /// 故事的字（12-08 方案 A）：只出现在裂隙里那几秒的黑暗中，不打断玩法。最多三行：
    /// 第一行是很小的暗色题注（“病历” / “第 N 层”），下面一两行蜡笔手写字一行一行显影出来。
    /// 摆在走进裂隙时面朝的方向、离眼 2 米、和眼睛一样高，世界里固定不动（转头时不跟着走）
    /// </summary>
    public class StoryCard : MonoBehaviour
    {
        public UIScreen screen; public UILang[] lines;      // 0 题注 1、2 正文
        public Texture2D[] proZh, proEn, memZh, memEn, capZh, capEn; public Texture2D lostZh, lostEn;      // 开场病历三行；每层的记忆；题注“第 N 层”；没找回时的那一句
        public const float Dist = 2.0f;
        public float proCap = 1.75f, floorCap = .62f;      // 题注缩放：病历两个字的贴图字小、楼层号的贴图字大，分开设，两种都是眼里约 1.1°～1.2°
        float t = -1;
        void Start() { if (t < 0) screen.HideNow(); }      // 开场先收起来：没 Show 之前不该有任何字（哪怕显影为 0）留在场景里

        public void Show(Vector3 head, Vector3 ahead, Texture2D[] zh, Texture2D[] en)
        {
            if (lines.Length > 0) lines[0].scale = zh == proZh ? proCap : floorCap;
            ahead.y = 0; ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : Vector3.forward;
            transform.SetPositionAndRotation(head + ahead * Dist + Vector3.up * .02f, Quaternion.LookRotation(ahead));
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i]; bool on = zh != null && i < zh.Length && zh[i];
                l.gameObject.SetActive(on);
                if (!on) continue;
                l.zh = zh[i]; l.en = en != null && i < en.Length ? en[i] : null; l.Apply();
            }
            screen.HideNow(); screen.Show(); t = 0;
        }

        public void Hide() { if (t >= 0) screen.Hide(); t = -1; }
        public void HideNow() { screen.HideNow(); t = -1; }

        public void Tick(float dt) { if (t >= 0) t += dt; screen.Tick(dt); }
    }
}
