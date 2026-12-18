using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShootShoot.Benchmark
{
    /// <summary>
    /// Replays the post-kill area load independently of projectile aim and kills.
    /// The actual prefab owns physics, ticks, status effects and expiry in Play Mode.
    /// </summary>
    internal sealed class SkillFixture : IDisposable
    {
        const string PrefabGuid = "3c5277f47d2734e98a03e337d1df47fb";
        readonly Vector3 center;
        readonly GameObject prefab;
        readonly BallLightningRuntimeData data;
        readonly PlazmaBall[] areas;

        internal int Created { get; private set; }

        internal int Active
        {
            get
            {
                int count = 0;
                foreach (var area in areas)
                    if (area != null && area.isActiveAndEnabled) count++;
                return count;
            }
        }

        internal SkillFixture(Vector3 center, int count)
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Skill benchmark requires Play Mode.");
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            int layer = LayerMask.NameToLayer("Monster");
            if (layer < 0) throw new InvalidOperationException("Missing Monster layer.");
            this.center = center;
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(PrefabGuid));
            if (prefab == null || !prefab.TryGetComponent<PlazmaBall>(out _))
                throw new InvalidOperationException("Expected the Ball Lightning area prefab with PlazmaBall at its root.");
            areas = new PlazmaBall[count];

            // Fixed 1 damage, no critical RNG. Use Main's unupgraded 3 s lifetime,
            // 0.5 s tick and 30% slow refreshed every 0.2 game seconds.
            var hit = new DamageContext(5, null, 1f, 1f, 1, false, false, 0f, 1f);
            var slow = MonsterStatusEffectRequest.Timed(MonsterStatusEffectType.PlazmaSlow, .2f, value: .7f);
            data = new BallLightningRuntimeData(10f, 4f, 3, 0f, default, 1 << layer,
                true, prefab, hit, 3f, .5f, .2f, slow);
        }

        // Replace naturally expired areas on the next frame. Never drive Update by hand.
        internal void Step(int frame)
        {
            for (int i = 0; i < areas.Length; i++)
            {
                if (areas[i] != null) continue;
                Vector3 offset = (i % 5) switch
                {
                    1 => Vector3.right, 2 => Vector3.left,
                    3 => Vector3.up, 4 => Vector3.down,
                    _ => Vector3.zero
                };
                var instance = Object.Instantiate(prefab, center + offset * 1.25f, prefab.transform.rotation);
                areas[i] = instance.GetComponent<PlazmaBall>();
                areas[i].Initialize(data);
                Created++;
            }
        }

        public void Dispose()
        {
            foreach (var area in areas)
                if (area != null) Object.DestroyImmediate(area.gameObject);
        }
    }
}
