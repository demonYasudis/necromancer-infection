using UnityEngine;

namespace NecromancerInfection
{
    /// <summary>The leader's resource pool. All regeneration uses scaled game time.</summary>
    [DisallowMultipleComponent]
    public sealed class DarkEnergy : MonoBehaviour
    {
        [SerializeField, Min(1)] private float maxEnergy = 100;
        [SerializeField, Min(0)] private float startingEnergy = 100;
        [SerializeField, Min(0)] private float regenerationPerSecond = 1;
        [SerializeField, Min(0)] private float zombieReward = 5;
        [SerializeField, Min(0)] private float humanDeathReward = 3;
        [SerializeField, Min(0)] private float guardDeathReward = 8;
        [SerializeField] private float currentEnergy;
        private Necromancer owner;
        private SoulProgression progression;
        public event System.Action<float, Vector3> Rewarded;

        public float Current => currentEnergy;
        public float Maximum => maxEnergy;
        public float Regeneration => regenerationPerSecond;
        public void IncreaseCapacity(float amount)
        {
            if (amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            maxEnergy += amount;
            Restore(amount);
        }
        public void IncreaseRegeneration(float amount)
        {
            if (amount > 0 && !float.IsNaN(amount) && !float.IsInfinity(amount)) regenerationPerSecond += amount;
        }
        public bool IsAvailable => isActiveAndEnabled && owner && owner.Combat.IsAlive;

        private void Awake()
        {
            owner = GetComponent<Necromancer>();
            currentEnergy = Mathf.Clamp(startingEnergy, 0, maxEnergy);
        }

        private void OnEnable()
        {
            UnitCombat.AnyDied += OnUnitDied;
            Zombie.Raised += OnZombieRaised;
        }

        private void OnDisable()
        {
            UnitCombat.AnyDied -= OnUnitDied;
            Zombie.Raised -= OnZombieRaised;
        }

        private void Update() => Restore(regenerationPerSecond * Time.deltaTime);

        public bool CanSpend(float amount) => IsAvailable && !float.IsNaN(amount)
            && !float.IsInfinity(amount) && amount >= 0 && currentEnergy >= amount;

        public bool TrySpend(float amount)
        {
            if (!CanSpend(amount)) return false;
            currentEnergy -= amount;
            return true;
        }

        public void Restore(float amount)
        {
            if (!IsAvailable || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            currentEnergy = Mathf.Min(maxEnergy, currentEnergy + amount);
        }

        private void OnUnitDied(UnitCombat victim)
        {
            if (victim.gameObject.scene != gameObject.scene) return;
            if (!progression) { var game = FindFirstObjectByType<GameManager>(); if (game) progression = game.GetComponent<SoulProgression>(); }
            float bonus = 1 + (progression ? .2f * progression.Rank(SoulProgression.Upgrade.EnergyHarvest) : 0);
            if (victim.GetComponent<Civilian>()) RestoreReward(humanDeathReward * bonus, victim.transform.position);
            else if (victim.GetComponent<Guard>() || victim.GetComponent<Crossbowman>())
                RestoreReward(guardDeathReward * bonus, victim.transform.position);
        }

        private void OnZombieRaised(Zombie zombie)
        {
            if (zombie.Leader == owner && !zombie.GetComponent<RaisedGuard>() && !zombie.GetComponent<Skeleton>())
                RestoreReward(zombieReward, zombie.transform.position);
        }

        private void RestoreReward(float amount, Vector3 position)
        {
            float before = currentEnergy;
            Restore(amount);
            float gained = currentEnergy - before;
            if (gained > 0) Rewarded?.Invoke(gained, position);
        }

        private void OnValidate()
        {
            maxEnergy = Mathf.Max(1, maxEnergy);
            startingEnergy = Mathf.Clamp(startingEnergy, 0, maxEnergy);
            regenerationPerSecond = Mathf.Max(0, regenerationPerSecond);
            zombieReward = Mathf.Max(0, zombieReward);
            humanDeathReward = Mathf.Max(0, humanDeathReward);
            guardDeathReward = Mathf.Max(0, guardDeathReward);
        }
    }
}
