using System;
using System.Collections.Generic;
using UnityEngine;

namespace NecromancerInfection
{
    /// <summary>Attempt-local experience. Modal selection owns only the pause it creates.</summary>
    [DisallowMultipleComponent]
    public sealed class SoulProgression : MonoBehaviour
    {
        public enum Upgrade { EnergyCapacity, Regeneration, InfectionCost, ProtectionCost, BoneShards, PlagueCloud, SpectralScythes, DeadSouls, DarkWave, LongService, BoneArmor, PackHunger, InfectedBlood, EnergyHarvest, RitualCircle, RitualHaste, DoubleCurse, LastWill, EliteLegion, InsatiablePlague, LoneReaper, BoneRain, EternalPlague, SoulReaper }
        private const int CapacityBonus = 20;
        private const float RegenerationBonus = .5f;
        [SerializeField, Min(0)] private int defenderExperience = 3;
        private GameManager manager;
        private readonly List<Upgrade> offers = new List<Upgrade>();
        private readonly int[] ranks = new int[Enum.GetValues(typeof(Upgrade)).Length];
        private System.Random random;
        private int unlockFrame;
        public int Level { get; private set; } = 1;
        public int Experience { get; private set; }
        public int RequiredExperience => 4 + (Level - 1) * 3;
        public bool IsChoosing => isActiveAndEnabled && manager && !manager.IsFinished && !manager.IsRestarting && offers.Count == 3;
        public IReadOnlyList<Upgrade> Offers => offers;
        public int Rank(Upgrade upgrade) => ranks[(int)upgrade];

        private void Awake() { manager = GetComponent<GameManager>(); random = new System.Random(); if (!GetComponent<NecromancerSpells>()) gameObject.AddComponent<NecromancerSpells>(); }
        private void OnEnable() { Zombie.Raised += OnRaised; UnitCombat.AnyDied += OnDied; }
        private void OnDisable()
        {
            Zombie.Raised -= OnRaised; UnitCombat.AnyDied -= OnDied;
            ReleasePause();
        }
        private void OnRaised(Zombie zombie)
        {
            if (manager && zombie.gameObject.scene == gameObject.scene && zombie.Leader == manager.Necromancer
                && !zombie.GetComponent<RaisedGuard>() && !zombie.GetComponent<Skeleton>()) AddExperience(1);
        }
        private void OnDied(UnitCombat victim)
        {
            if (victim.gameObject.scene == gameObject.scene && (victim.GetComponent<Guard>() || victim.GetComponent<Crossbowman>()))
                AddExperience(defenderExperience);
        }
        public void AddExperience(int amount)
        {
            if (!isActiveAndEnabled || !manager || manager.IsFinished || manager.IsRestarting
                || !manager.Necromancer || !manager.Necromancer.Combat.IsAlive || amount <= 0) return;
            Experience = (int)Math.Min((long)Experience + amount, 1000000);
            // Open in LateUpdate so a kill's other rewards and victory callbacks finish first.
        }
        private void LateUpdate()
        {
            if (!manager || manager.IsFinished || manager.IsRestarting)
            { offers.Clear(); ReleasePause(); return; }
            if (IsChoosing && Time.timeScale > 0 && manager.TryPauseForUpgrade())
            {
                unlockFrame = Time.frameCount + 1;
            }
            if (!IsChoosing && Experience >= RequiredExperience && Time.timeScale > 0 && manager.TryPauseForUpgrade())
            {
                Experience -= RequiredExperience; Level++;
                var pool = new List<Upgrade>();
                foreach (Upgrade candidate in Enum.GetValues(typeof(Upgrade)))
                    if (CanOffer(candidate)) pool.Add(candidate);
                for (int i = 0; i < 3; i++)
                {
                    int index = random.Next(pool.Count);
                    if (IsRare(pool[index]) && random.Next(4) != 0)
                    {
                        var common = pool.FindAll(item => !IsRare(item));
                        if (common.Count > 0) index = pool.IndexOf(common[random.Next(common.Count)]);
                    }
                    offers.Add(pool[index]); pool.RemoveAt(index);
                }
                unlockFrame = Time.frameCount + 1;
            }
        }
        private void ReleasePause()
        {
            if (manager) manager.ResumeAfterUpgrade();
        }
        public bool TryChoose(int index)
        {
            if (!IsChoosing || !manager.IsUpgradePaused || manager.IsPaused
                || Time.frameCount <= unlockFrame || index < 0 || index >= offers.Count) return false;
            var upgrade = offers[index];
            var infection = FindFirstObjectByType<InfectionAbility>();
            var protection = FindFirstObjectByType<ProtectionAbility>();
            switch (upgrade)
            {
                case Upgrade.EnergyCapacity: manager.Necromancer.Energy.IncreaseCapacity(CapacityBonus); break;
                case Upgrade.Regeneration: manager.Necromancer.Energy.IncreaseRegeneration(RegenerationBonus); break;
                case Upgrade.InfectionCost: if (!infection) return false; infection.ReduceCost(); break;
                case Upgrade.ProtectionCost: if (!protection) return false; protection.ReduceCost(); break;
            }
            ranks[(int)upgrade]++;
            offers.Clear(); ReleasePause();
            return true;
        }
        public static bool IsSpell(Upgrade u) => u >= Upgrade.BoneShards && u <= Upgrade.DarkWave;
        public static bool IsRare(Upgrade u) => u >= Upgrade.EliteLegion && u <= Upgrade.LoneReaper;
        public static bool IsEvolution(Upgrade u) => u >= Upgrade.BoneRain;
        public int SpellCount { get { int count = 0; for (int i = 4; i <= 8; i++) if (ranks[i] > 0) count++; return count; } }
        public bool CanOffer(Upgrade u)
        {
            if (IsEvolution(u))
                return Rank(u) == 0 && (u == Upgrade.BoneRain ? Rank(Upgrade.BoneShards) >= 5 && Rank(Upgrade.DoubleCurse) > 0
                    : u == Upgrade.EternalPlague ? Rank(Upgrade.PlagueCloud) >= 5 && Rank(Upgrade.LongService) > 0
                    : Rank(Upgrade.SpectralScythes) >= 5 && Rank(Upgrade.EnergyHarvest) > 0);
            if (IsRare(u)) return Level >= 5 && Rank(u) == 0;
            if (IsSpell(u)) return Rank(u) < 5 && (Rank(u) > 0 || SpellCount < 3);
            return (int)u < 4 || Rank(u) < 5;
        }
        public float UndeadLifetimeMultiplier => (1 + .25f * Rank(Upgrade.LongService)) * (Rank(Upgrade.EliteLegion) > 0 ? .7f : 1);
        public float UndeadDamageMultiplier => (Rank(Upgrade.EliteLegion) > 0 ? 1.6f : 1) * (Rank(Upgrade.LoneReaper) > 0 ? .7f : 1);
        public float UndeadDefenseMultiplier => Mathf.Pow(.85f, Rank(Upgrade.BoneArmor)) * (Rank(Upgrade.EliteLegion) > 0 ? .75f : 1);
        public float AttackSpeedMultiplier => 1 + .15f * Rank(Upgrade.PackHunger);
        public float SpellDamageMultiplier => Rank(Upgrade.LoneReaper) > 0 ? 1.6f : 1;
        public float SpellCooldownMultiplier => 1 / (1 + .12f * Rank(Upgrade.RitualHaste));
        public float InfectionPriceMultiplier => Rank(Upgrade.InsatiablePlague) > 0 ? .65f : 1;
        public float ProtectionPriceMultiplier => Rank(Upgrade.InsatiablePlague) > 0 ? 1.4f : 1;
        public float RitualMultiplier => 1 + .15f * Rank(Upgrade.RitualCircle);
        public static string Title(Upgrade u) => Titles[(int)u];
        public static string Description(Upgrade u) => Descriptions[(int)u];
        private static readonly string[] Titles = {
            "СОСУД ДУШ", "ТЁМНЫЙ ИСТОЧНИК", "ЗАРАЗНОЕ ПРИКОСНОВЕНИЕ", "БЕРЕЖНЫЙ РИТУАЛ",
            "КОСТЯНЫЕ ОСКОЛКИ", "ЧУМНОЕ ОБЛАКО", "ПРИЗРАЧНЫЕ КОСЫ", "ДУШИ МЁРТВЫХ", "ТЁМНАЯ ВОЛНА",
            "ДОЛГАЯ СЛУЖБА", "КОСТЯНАЯ БРОНЯ", "ГОЛОД СТАИ", "ЗАРАЗНАЯ КРОВЬ", "ЖАТВА ЭНЕРГИИ",
            "РИТУАЛЬНЫЙ КРУГ", "УСКОРЕНИЕ РИТУАЛОВ", "ДВОЙНОЕ ПРОКЛЯТИЕ", "ПОСЛЕДНЯЯ ВОЛЯ",
            "ЭЛИТНЫЙ ЛЕГИОН", "НЕНАСЫТНАЯ ЧУМА", "ОДИНОКИЙ ЖНЕЦ", "КОСТЯНОЙ ЛИВЕНЬ", "ВЕЧНАЯ ЗАРАЗА", "ЖНЕЦ ДУШ"
        };
        private static readonly string[] Descriptions = {
            "Запас и текущая энергия +20.", "Восстановление +0,5 энергии/с.", "Стоимость заражения −20%.", "Стоимость защиты −20%.",
            "Автовыстрел каждые 3 с. Ранги усиливают урон и пробивание.", "Облако наносит урон и замедляет на 35%.",
            "Вращающиеся косы бьют врагов рядом с героем.", "Гибель врага может выпустить атакующий дух.", "Периодический удар конусом перед героем.",
            "Срок службы нежити +25% от базового.", "Получаемый нежитью урон −15%.", "Скорость атак орды +15% от базовой.",
            "Цепное обращение лечит ближайшую нежить.", "Энергия за убийства +20% от базовой.",
            "Радиус и время защиты +15% от базовых.", "Частота автоматических атак +12% от базовой.", "На один осколок и дух больше за залп.",
            "Гибель нежити вызывает взрыв вокруг неё.", "Урон орды +60%, входящий −25%, срок −30%.", "Цена заражения −35%, защиты +40%.",
            "Урон заклинаний +60%, урон орды −30%.", "Эволюция: веер пробивающих осколков.", "Эволюция: облако преследует новые цели.", "Эволюция: убийства косами дают энергию."
        };
        public string StatChange(Upgrade u)
        {
            if (IsEvolution(u)) return "ЭВОЛЮЦИЯ";
            if (IsRare(u)) return "РЕДКАЯ · С ЦЕНОЙ";
            if (IsSpell(u)) return Rank(u) == 0 ? $"Способность · {SpellCount + 1}/3" : $"Ранг {Rank(u) + 1}/5";
            switch (u)
            {
                case Upgrade.EnergyCapacity: return $"{manager.Necromancer.Energy.Maximum:0} → {manager.Necromancer.Energy.Maximum + CapacityBonus:0} эн.";
                case Upgrade.Regeneration: return $"{manager.Necromancer.Energy.Regeneration:0.#} → {manager.Necromancer.Energy.Regeneration + RegenerationBonus:0.#} эн./с";
                case Upgrade.InfectionCost: return "Цена ×0,8";
                case Upgrade.ProtectionCost: return "Цена ×0,8";
                default: return $"Ранг {Rank(u) + 1}/5";
            }
        }
    }
}
