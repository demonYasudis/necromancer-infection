using System.Collections.Generic;
using UnityEngine;
using U = NecromancerInfection.SoulProgression.Upgrade;

namespace NecromancerInfection
{
    /// <summary>Attempt-owned automatic weapons. Every timer uses scaled time; effects die with the scene.</summary>
    [DisallowMultipleComponent]
    public sealed class NecromancerSpells : MonoBehaviour
    {
        private GameManager manager;
        private SoulProgression progression;
        private readonly List<UnitCombat> enemies = new List<UnitCombat>();
        private readonly List<Shot> shots = new List<Shot>();
        private readonly List<Cloud> clouds = new List<Cloud>();
        private readonly List<(LineRenderer line, float until)> flashes = new List<(LineRenderer, float)>();
        private readonly List<LineRenderer> scythes = new List<LineRenderer>();
        private Material material;
        private float scanAt, boneAt, cloudAt, waveAt, scytheAt, soulAt;
        private readonly Queue<Vector3> deaths = new Queue<Vector3>();
        private sealed class Shot
        {
            public Vector3 Position, Direction;
            public UnitCombat Target;
            public bool Homing;
            public float Until;
            public int Damage, Pierces;
            public LineRenderer Visual;
            public readonly HashSet<UnitCombat> Hit = new HashSet<UnitCombat>();
        }
        private sealed class Cloud { public Vector3 Position; public float Until, TickAt; public LineRenderer Visual; }
        public int ActiveProjectileCount => shots.Count;
        private bool Running => manager && manager.Necromancer && manager.Necromancer.Combat.IsAlive
            && !manager.IsFinished && !manager.IsRestarting && manager.isActiveAndEnabled;
        private void Awake() { manager = GetComponent<GameManager>(); progression = GetComponent<SoulProgression>(); }
        private void OnEnable() { UnitCombat.AnyDied += OnDeath; Zombie.Raised += OnRaised; }
        private void OnDisable() { UnitCombat.AnyDied -= OnDeath; Zombie.Raised -= OnRaised; ClearEffects(); }
        private void OnDestroy() { if (material) Destroy(material); }
        private int Rank(U u) => progression ? progression.Rank(u) : 0;
        private bool Valid(UnitCombat unit) => unit && unit.isActiveAndEnabled && unit.IsAlive && unit.gameObject.scene == gameObject.scene
            && unit.GetComponent<LivingTarget>() && (!unit.TryGetComponent<Civilian>(out var human) || human.IsAvailableTarget)
            && (!unit.TryGetComponent<DefenderInfection>(out var infection) || !infection.IsInfected);
        private UnitCombat Nearest(Vector3 from, float range = 16)
        {
            UnitCombat best = null; float distance = range * range;
            foreach (var unit in enemies)
            {
                if (!Valid(unit)) continue;
                float next = (unit.transform.position - from).sqrMagnitude;
                if (next >= distance) continue;
                best = unit; distance = next;
            }
            return best;
        }
        private void RefreshTargets()
        {
            enemies.Clear();
            foreach (var target in FindObjectsByType<LivingTarget>(FindObjectsSortMode.None))
            {
                var unit = target.GetComponent<UnitCombat>();
                if (Valid(unit) && (unit.transform.position - manager.Necromancer.transform.position).sqrMagnitude < 900) enemies.Add(unit);
            }
            scanAt = Time.time + .25f;
        }
        private void Update()
        {
            if (!Running) { ClearEffects(); return; }
            if (Time.deltaTime <= 0 || !progression.isActiveAndEnabled) return;
            if (progression.SpellCount == 0 && Rank(U.LastWill) == 0) return;
            float now = Time.time;
            if (now >= scanAt) RefreshTargets();
            Vector3 origin = manager.Necromancer.transform.position;
            var target = Nearest(origin);
            if (Rank(U.BoneShards) > 0 && target && now >= boneAt)
            {
                int count = 1 + Rank(U.DoubleCurse) + (Rank(U.BoneRain) > 0 ? 4 : 0);
                for (int i = 0; i < count; i++)
                {
                    Vector3 direction = Quaternion.Euler(0, (i - (count - 1) * .5f) * 9, 0) * (target.transform.position - origin).normalized;
                    Fire(origin, direction, target, false, 10 + 5 * Rank(U.BoneShards), 1 + Rank(U.BoneShards) / 2 + Rank(U.BoneRain) * 3);
                }
                boneAt = now + 3 * progression.SpellCooldownMultiplier;
            }
            if (Rank(U.PlagueCloud) > 0 && target && now >= cloudAt)
            {
                if (clouds.Count < 3) clouds.Add(new Cloud { Position = target.transform.position, Until = now + 4 + Rank(U.PlagueCloud), Visual = Line(new Color(.3f, .85f, .18f, .7f), .13f) });
                cloudAt = now + 7 * progression.SpellCooldownMultiplier;
            }
            if (Rank(U.DarkWave) > 0 && now >= waveAt && target)
            {
                Vector3 forward = manager.Necromancer.transform.forward;
                float range = 6 + Rank(U.DarkWave);
                foreach (var enemy in enemies)
                {
                    if (!Valid(enemy)) continue;
                    Vector3 offset = enemy.transform.position - origin; offset.y = 0;
                    if (offset.sqrMagnitude <= range * range && Vector3.Dot(offset.normalized, forward) >= .5f) Damage(enemy, 16 + 8 * Rank(U.DarkWave));
                }
                var visual = Line(new Color(.7f, .25f, 1), .22f);
                var points = new Vector3[25]; points[0] = origin + Vector3.up * .2f;
                for (int i = 1; i < 24; i++) points[i] = origin + Quaternion.Euler(0, -60 + (i - 1) * 120f / 22, 0) * forward * range + Vector3.up * .2f;
                points[24] = points[0]; visual.positionCount = points.Length; visual.SetPositions(points);
                flashes.Add((visual, now + .35f));
                waveAt = now + 6 * progression.SpellCooldownMultiplier;
            }
            UpdateScythes(origin, now);
            for (int i = clouds.Count - 1; i >= 0; i--)
            {
                var cloud = clouds[i];
                if (now >= cloud.Until) { Destroy(cloud.Visual.gameObject); clouds.RemoveAt(i); continue; }
                if (Rank(U.EternalPlague) > 0)
                {
                    var chase = Nearest(cloud.Position, 12);
                    if (chase) cloud.Position = Vector3.MoveTowards(cloud.Position, chase.transform.position, 3 * Time.deltaTime);
                }
                float radius = 2 + .2f * Rank(U.PlagueCloud);
                Circle(cloud.Visual, cloud.Position, radius);
                if (now < cloud.TickAt) continue;
                cloud.TickAt = now + 1;
                foreach (var enemy in enemies)
                    if (Valid(enemy) && (enemy.transform.position - cloud.Position).sqrMagnitude <= radius * radius)
                    { enemy.Slow(1.25f); Damage(enemy, 3 + 3 * Rank(U.PlagueCloud)); }
            }
            UpdateShots(now);
            for (int i = flashes.Count - 1; i >= 0; i--)
                if (now >= flashes[i].until) { Destroy(flashes[i].line.gameObject); flashes.RemoveAt(i); }
            // Resolve death-triggered souls outside damage callbacks to avoid recursive death chains.
            if (deaths.Count > 0 && now >= soulAt)
            {
                Vector3 position = deaths.Dequeue(); var victim = Nearest(position);
                if (victim) for (int i = 0; i < 1 + Rank(U.DoubleCurse); i++) Fire(position + Vector3.right * i * .2f, Vector3.forward, victim, true, 10 + 6 * Rank(U.DeadSouls), 1);
                soulAt = now + .3f * progression.SpellCooldownMultiplier;
            }
        }
        private void UpdateScythes(Vector3 origin, float now)
        {
            int count = Rank(U.SpectralScythes) > 0 ? 1 + (Rank(U.SpectralScythes) + 1) / 2 : 0;
            while (scythes.Count < count) scythes.Add(Line(new Color(.55f, 1, .85f), .17f));
            bool hit = now >= scytheAt;
            for (int i = 0; i < count; i++)
            {
                float angle = now * 140 + i * 360f / count;
                Vector3 center = origin + Quaternion.Euler(0, angle, 0) * Vector3.forward * 2.8f;
                var line = scythes[i]; line.positionCount = 9;
                for (int j = 0; j < 9; j++) line.SetPosition(j, center + Quaternion.Euler(0, angle + j * 15, 0) * Vector3.forward * (.9f - j * .065f) + Vector3.up * .8f);
                if (!hit) continue;
                foreach (var enemy in enemies)
                    if (Valid(enemy) && (enemy.transform.position - center).sqrMagnitude < 2.25f)
                    {
                        Damage(enemy, 6 + 4 * Rank(U.SpectralScythes));
                        if ((!enemy || !enemy.IsAlive) && Rank(U.SoulReaper) > 0) manager.Necromancer.Energy.Restore(3);
                    }
            }
            if (hit) scytheAt = now + .6f * progression.SpellCooldownMultiplier;
        }
        private void Fire(Vector3 from, Vector3 direction, UnitCombat target, bool homing, int damage, int pierces)
        {
            if (shots.Count >= 64) return;
            shots.Add(new Shot { Position = from + Vector3.up * .7f, Direction = direction, Target = target, Homing = homing,
                Damage = damage, Pierces = pierces, Until = Time.time + 2.5f, Visual = Line(homing ? new Color(.4f, .8f, 1) : new Color(.94f, .9f, .7f), homing ? .2f : .12f) });
        }
        private void UpdateShots(float now)
        {
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var shot = shots[i];
                if (shot.Homing)
                {
                    if (!Valid(shot.Target)) shot.Target = Nearest(shot.Position);
                    if (shot.Target) shot.Direction = (shot.Target.transform.position + Vector3.up * .7f - shot.Position).normalized;
                }
                Vector3 previous = shot.Position;
                shot.Position += shot.Direction * (shot.Homing ? 10 : 15) * Time.deltaTime;
                shot.Visual.positionCount = 2; shot.Visual.SetPosition(0, shot.Position); shot.Visual.SetPosition(1, shot.Position - shot.Direction * .7f);
                foreach (var enemy in enemies)
                {
                    if (!Valid(enemy) || shot.Hit.Contains(enemy)) continue;
                    Vector3 point = enemy.transform.position + Vector3.up * .7f;
                    Vector3 delta = shot.Position - previous;
                    float t = delta.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(point - previous, delta) / delta.sqrMagnitude) : 0;
                    if ((point - (previous + delta * t)).sqrMagnitude > .65f * .65f) continue;
                    shot.Hit.Add(enemy); Damage(enemy, shot.Damage);
                    if (--shot.Pierces <= 0) break;
                }
                if (shot.Pierces > 0 && now < shot.Until) continue;
                Destroy(shot.Visual.gameObject); shots.RemoveAt(i);
            }
        }
        private void Damage(UnitCombat target, int amount) { if (Valid(target)) target.TakeDamage(Mathf.RoundToInt(amount * progression.SpellDamageMultiplier), manager.Necromancer.Combat); }
        private void OnDeath(UnitCombat victim)
        {
            if (!Running || victim.gameObject.scene != gameObject.scene) return;
            Vector3 position = victim.transform.position;
            if (victim.TryGetComponent<Zombie>(out var zombie) && zombie.Leader == manager.Necromancer && Rank(U.LastWill) > 0)
            {
                // Snapshot is not mutated by callbacks; dead units are excluded by Valid.
                foreach (var enemy in enemies)
                    if (Valid(enemy) && (enemy.transform.position - position).sqrMagnitude <= 9) Damage(enemy, 8 * Rank(U.LastWill));
                var visual = Line(new Color(.9f, .35f, .8f), .16f); Circle(visual, position, 3); flashes.Add((visual, Time.time + .4f));
            }
            else if (victim.GetComponent<LivingTarget>() && Rank(U.DeadSouls) > 0 && deaths.Count < 12
                && Random.value < .2f + .12f * Rank(U.DeadSouls)) deaths.Enqueue(position);
        }
        private void OnRaised(Zombie unit)
        {
            if (!Running || !unit.WasChainRaised || unit.Leader != manager.Necromancer || Rank(U.InfectedBlood) == 0 || unit.GetComponent<RaisedGuard>() || unit.GetComponent<Skeleton>()) return;
            foreach (var ally in FindObjectsByType<Zombie>(FindObjectsSortMode.None))
                if (ally.Leader == unit.Leader && (ally.transform.position - unit.transform.position).sqrMagnitude <= 25) ally.Combat.Heal(5 * Rank(U.InfectedBlood));
        }
        private LineRenderer Line(Color color, float width)
        {
            if (!material) { material = new Material(Shader.Find("NecromancerInfection/ProtectionArea")); material.color = Color.white; }
            var obj = new GameObject("Necromancer spell effect"); obj.transform.SetParent(transform);
            var line = obj.AddComponent<LineRenderer>(); line.sharedMaterial = material;
            line.startColor = line.endColor = color; line.startWidth = line.endWidth = width; line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; line.receiveShadows = false;
            return line;
        }
        private void Circle(LineRenderer line, Vector3 center, float radius)
        {
            line.positionCount = 33;
            for (int i = 0; i <= 32; i++) { float angle = i * Mathf.PI / 16; line.SetPosition(i, center + new Vector3(Mathf.Cos(angle) * radius, .15f, Mathf.Sin(angle) * radius)); }
        }
        private void ClearEffects()
        {
            foreach (var shot in shots) if (shot.Visual) Destroy(shot.Visual.gameObject);
            foreach (var cloud in clouds) if (cloud.Visual) Destroy(cloud.Visual.gameObject);
            foreach (var flash in flashes) if (flash.line) Destroy(flash.line.gameObject);
            foreach (var line in scythes) if (line) Destroy(line.gameObject);
            shots.Clear(); clouds.Clear(); flashes.Clear(); scythes.Clear(); deaths.Clear();
        }
    }
}
