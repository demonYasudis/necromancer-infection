using System.Collections.Generic;
using UnityEngine;

namespace NecromancerInfection
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LevelObjective))]
    [DefaultExecutionOrder(20)]
    public sealed class SurvivalPopulation : MonoBehaviour
    {
        [SerializeField] private Transform civilianGroup;
        [SerializeField] private Civilian civilianPrefab;
        [SerializeField, Min(1)] private float vacancyDelay = 25;
        [SerializeField, Min(1)] private float arrivalInterval = 12;
        [SerializeField, Min(1)] private float undeadLifetime = 120;

        [SerializeField, Min(1)] private int arrivalBatch = 1;
        [SerializeField, Min(1)] private int residentsPerHome = 1;
        private SoulProgression progression;
        private sealed class Home
        {
            public Civilian Resident;
            public Vector3 Position;
            public Quaternion Rotation;
            public double ReturnAt = double.PositiveInfinity;
        }

        private readonly List<Home> homes = new List<Home>();
        private readonly List<(Zombie unit, double raisedAt)> undead = new List<(Zombie, double)>();
        private GameManager manager;
        private double nextCheck;
        private double nextArrival;

        private void Awake()
        {
            manager = GetComponent<GameManager>();
            progression = GetComponent<SoulProgression>();
            if (manager.IsSurvival && civilianGroup && civilianPrefab) return;
            Debug.LogError("Survival population requires a civilian group and prefab on a survival level.", this);
            enabled = false;
        }

        private void OnEnable() => Zombie.Raised += OnRaised;
        private void OnDisable() => Zombie.Raised -= OnRaised;

        private void Start()
        {
            foreach (var resident in civilianGroup.GetComponentsInChildren<Civilian>())
            {
                homes.Add(new Home { Resident = resident, Position = resident.transform.position, Rotation = resident.transform.rotation });
                for (int i = 1; i < residentsPerHome; i++)
                {
                    Vector3 position = resident.transform.position + new Vector3(i % 2 == 0 ? -1.4f : 1.4f, 0, (i + 1) / 2 * 1.6f);
                    Physics.SyncTransforms();
                    if (!IsClear(position)) continue;
                    var person = Instantiate(civilianPrefab, position, resident.transform.rotation, civilianGroup);
                    homes.Add(new Home { Resident = person, Position = position, Rotation = person.transform.rotation });
                }
            }
        }

        private void OnRaised(Zombie unit)
        {
            if (unit.Leader == manager.Necromancer && unit.gameObject.scene == gameObject.scene
                && !manager.IsFinished && !manager.IsRestarting)
                undead.Add((unit, manager.ElapsedSeconds));
        }

        private void LateUpdate()
        {
            if (Time.timeScale <= 0 || !manager.isActiveAndEnabled || manager.IsFinished || manager.IsRestarting
                || manager.Objective.RemainingSeconds <= 0) return;

            double now = manager.ElapsedSeconds;
            if (now < nextCheck) return;
            nextCheck = now + .25;

            for (int i = undead.Count - 1; i >= 0; i--)
            {
                var (unit, raisedAt) = undead[i];
                double expiresAt = raisedAt + undeadLifetime * (progression ? progression.UndeadLifetimeMultiplier : 1);
                if (unit && unit.Combat.IsAlive && now < expiresAt) continue;
                if (unit && unit.Combat.IsAlive)
                {
                    unit.gameObject.SetActive(false);
                    Destroy(unit.gameObject);
                }
                undead.RemoveAt(i);
            }

            bool hasDueHome = false;
            foreach (var home in homes)
            {
                if (!home.Resident && double.IsPositiveInfinity(home.ReturnAt)) home.ReturnAt = now + vacancyDelay;
                hasDueHome |= now >= home.ReturnAt;
            }

            if (!hasDueHome || now < nextArrival) return;
            bool arrived = false;
            for (int arrival = 0; arrival < arrivalBatch; arrival++)
            {
                Physics.SyncTransforms();
                Home nextHome = null;
                foreach (var home in homes)
                {
                    if (now < home.ReturnAt || (nextHome != null && home.ReturnAt >= nextHome.ReturnAt)
                        || !IsClear(home.Position)) continue;
                    nextHome = home;
                }
                if (nextHome == null) break;

                nextHome.Resident = Instantiate(civilianPrefab, nextHome.Position, nextHome.Rotation, civilianGroup);
                nextHome.ReturnAt = double.PositiveInfinity;
                arrived = true;
            }
            if (arrived) nextArrival = now + arrivalInterval;
        }

        private bool IsClear(Vector3 position)
        {
            Vector3 offset = manager.Necromancer.transform.position - position;
            offset.y = 0;
            return offset.sqrMagnitude >= 25 && manager.Ground.Raycast(new Ray(position + Vector3.up * 2, Vector3.down), out _, 4) && !Physics.CheckCapsule(position + Vector3.up * .5f,
                position + Vector3.up * 1.45f, .45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
