using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using U = NecromancerInfection.SoulProgression.Upgrade;
namespace NecromancerInfection.Editor
{
    [InitializeOnLoad]
    public static class CardCombatChecks
    {
        private const string Key = "Necromancer.CardCombatChecks";
        private static IEnumerator routine;
        private static double deadline;
        private static string error;
        static CardCombatChecks() { EditorApplication.update += Tick; }
        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(MainMenu.SurvivalLevelPath);
            SessionState.SetBool(Key, true);
            MenuSceneSetup.EnterPlayModeInCurrentScene();
        }
        private static void Watch(string message, string stack, LogType type)
        {
            if (stack.Contains("UnityEditor.Search.SearchDatabase")) return;
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) error = message;
        }
        private static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            try
            {
                if (routine == null) { routine = Check(); deadline = EditorApplication.timeSinceStartup + 180; Application.logMessageReceived += Watch; }
                Require(error == null, error); Require(EditorApplication.timeSinceStartup < deadline, "Timeout");
                if (routine.MoveNext()) return;
                Finish(true, "Cards, five spells, modifiers, evolutions, pause, nine mass waves and restart passed.");
            }
            catch (Exception e) { Finish(false, e.ToString()); }
        }
        private static void Finish(bool success, string message)
        {
            SessionState.SetBool(Key, false); Time.captureDeltaTime = 0; Time.timeScale = 1;
            Application.logMessageReceived -= Watch;
            if (success) Debug.Log("PASS: " + message); else Debug.LogError("FAIL: " + message);
            EditorApplication.Exit(success ? 0 : 1);
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static IEnumerator Check()
        {
            yield return null;
            Time.captureDeltaTime = .05f;
            var game = Object.FindFirstObjectByType<GameManager>();
            var p = game.GetComponent<SoulProgression>();
            var spells = game.GetComponent<NecromancerSpells>();
            var waves = game.GetComponent<SurvivalWaves>();
            var population = game.GetComponent<SurvivalPopulation>();
            game.Necromancer.enabled = false; waves.enabled = false; population.enabled = false;
            int residents = Object.FindObjectsByType<Civilian>(FindObjectsSortMode.None).Length;
            Require(residents > 150 && residents <= 300, "Mass population created safely: " + residents);
            foreach (var human in Object.FindObjectsByType<Civilian>(FindObjectsSortMode.None)) human.gameObject.SetActive(false);
            var ranks = (int[])typeof(SoulProgression).GetField("ranks", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(p);
            var offers = (List<U>)typeof(SoulProgression).GetField("offers", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(p);
            Require(Enum.GetValues(typeof(U)).Length == 24 && p.SpellCount == 0, "24 cards, fresh spell slots");
            p.AddExperience(4); for (int i = 0; i < 4; i++) yield return null;
            Require(p.IsChoosing && Time.timeScale == 0 && p.Offers.Count == 3, "Level-up opens three paused cards");
            offers[0] = U.BoneShards;
            Require(p.TryChoose(0) && p.Rank(U.BoneShards) == 1 && Time.timeScale > 0 && !p.TryChoose(0), "Card granted exactly once");
            ranks[(int)U.PlagueCloud] = ranks[(int)U.SpectralScythes] = 1;
            Require(p.SpellCount == 3 && !p.CanOffer(U.DeadSouls) && p.CanOffer(U.BoneShards), "Three-slot limit retains owned upgrades");
            Require(!p.CanOffer(U.BoneRain), "Evolution locked initially");
            ranks[(int)U.BoneShards] = 5; ranks[(int)U.DoubleCurse] = 1;
            Require(p.CanOffer(U.BoneRain) && !p.CanOffer(U.BoneShards), "Evolution prerequisites and weapon cap");
            ranks[(int)U.BoneRain] = 1; Require(!p.CanOffer(U.BoneRain), "Evolution offered only once");
            ranks[(int)U.PlagueCloud] = ranks[(int)U.SpectralScythes] = 5;
            ranks[(int)U.LongService] = ranks[(int)U.EnergyHarvest] = 1;
            Require(p.CanOffer(U.EternalPlague) && p.CanOffer(U.SoulReaper), "Cloud and scythe evolution prerequisites");
            Array.Clear(ranks, 0, ranks.Length);
            var origin = game.Necromancer.transform.position;
            UnitCombat Target(Vector3 at)
            {
                var obj = new GameObject("Spell test target"); obj.transform.position = at;
                var unit = obj.AddComponent<UnitCombat>(); obj.AddComponent<LivingTarget>(); return unit;
            }
            foreach (U weapon in new[] { U.BoneShards, U.PlagueCloud, U.SpectralScythes, U.DarkWave, U.DeadSouls })
            {
                Array.Clear(ranks, 0, ranks.Length); ranks[(int)weapon] = 5;
                // Restart the effect owner between scenarios, clearing all residual projectiles.
                spells.enabled = false; spells.enabled = true;
                var victim = Target(origin + game.Necromancer.transform.forward * (weapon == U.SpectralScythes ? 2.8f : 4));
                float hp = victim.CurrentHealth;
                if (weapon == U.DeadSouls)
                {
                    UnityEngine.Random.InitState(17);
                    for (int i = 0; i < 12; i++) Target(origin + Vector3.right * .2f * i).TakeDamage(1000);
                }
                float until = Time.time + 9;
                while (victim && victim.IsAlive && victim.CurrentHealth == hp && Time.time < until) yield return null;
                Require(!victim || victim.CurrentHealth < hp, weapon + " deals actual damage");
                if (victim) Object.Destroy(victim.gameObject);
                yield return null;
            }
            Array.Clear(ranks, 0, ranks.Length); spells.enabled = false; spells.enabled = true;
            ranks[(int)U.BoneShards] = 1;
            var pausedTarget = Target(origin + Vector3.forward * 4);
            float launchUntil = Time.time + 4;
            while (spells.ActiveProjectileCount == 0 && Time.time < launchUntil) yield return null;
            Require(spells.ActiveProjectileCount > 0, "Projectile launched before pause");
            Require(game.TryPauseGame(), "Pause opens"); float frozen = pausedTarget.CurrentHealth; double elapsed = game.ElapsedSeconds;
            for (int i = 0; i < 10; i++) yield return null;
            Require(pausedTarget.CurrentHealth == frozen && game.ElapsedSeconds == elapsed, "Pause freezes projectiles and clock");
            Require(game.TryResumeGame(), "Resume works"); Object.Destroy(pausedTarget.gameObject);
            Array.Clear(ranks, 0, ranks.Length); spells.enabled = false;
            var zombie = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie.prefab"), origin + Vector3.right * 2, Quaternion.identity).GetComponent<Zombie>();
            zombie.Initialize(game.Necromancer); zombie.enabled = false;
            float cooldown = zombie.Combat.AttackCooldown; int damage = zombie.Combat.Damage;
            ranks[(int)U.PackHunger] = ranks[(int)U.BoneArmor] = ranks[(int)U.EliteLegion] = 1;
            Require(zombie.Combat.AttackCooldown < cooldown && zombie.Combat.Damage > damage, "Existing horde receives attack buffs");
            float health = zombie.Combat.CurrentHealth; zombie.Combat.TakeDamage(10);
            Require(Mathf.Abs(health - zombie.Combat.CurrentHealth - 6.375f) < .01f, "Armor and elite reduction stack correctly");
            ranks[(int)U.LongService] = 2; Require(Mathf.Approximately(p.UndeadLifetimeMultiplier, 1.05f), "Lifetime bonus includes elite tradeoff");
            var infection = Object.FindFirstObjectByType<InfectionAbility>(); var protection = Object.FindFirstObjectByType<ProtectionAbility>();
            float infectionPrice = infection.InfectionCost, guardPrice = infection.SoldierInfectionCost, shieldPrice = protection.EnergyCost;
            ranks[(int)U.InsatiablePlague] = 1;
            Require(Mathf.Approximately(infection.InfectionCost, infectionPrice * .65f) && Mathf.Approximately(infection.SoldierInfectionCost, guardPrice * .65f)
                && Mathf.Approximately(protection.EnergyCost, shieldPrice * 1.4f), "Bargain prices cover civilian, soldier and protection");
            ranks[(int)U.RitualCircle] = 2;
            Require(Mathf.Approximately(protection.Radius, protection.AreaPrefab.Radius * 1.3f), "Protection preview scales");
            var area = Object.Instantiate(protection.AreaPrefab, origin, Quaternion.identity); area.Enhance(p.RitualMultiplier);
            Require(Mathf.Approximately(area.Duration, protection.Duration) && Mathf.Approximately(area.Radius, protection.Radius), "Protection gameplay matches preview");
            Object.Destroy(area.gameObject);
            ranks[(int)U.InfectedBlood] = 1;
            float wounded = zombie.Combat.CurrentHealth;
            var healer = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie.prefab"), origin + Vector3.right * 2.5f, Quaternion.identity).GetComponent<Zombie>();
            spells.enabled = true; healer.Initialize(game.Necromancer, true); healer.enabled = false;
            Require(Mathf.Approximately(zombie.Combat.CurrentHealth, wounded + 5), "Chain conversion heals nearby wounded undead");
            ranks[(int)U.LastWill] = 1;
            var blastTarget = Target(zombie.transform.position + Vector3.forward);
            float scanUntil = Time.time + .4f; while (Time.time < scanUntil) yield return null;
            zombie.Combat.TakeDamage(1000);
            Require(blastTarget.CurrentHealth == blastTarget.MaxHealth - 8, "Undead death explodes exactly once");
            Object.Destroy(blastTarget.gameObject); Object.Destroy(healer.gameObject);
            spells.enabled = false;
            ranks[(int)U.EnergyHarvest] = 1;
            var rewardGuard = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Guard.prefab"), origin + Vector3.forward * 12, Quaternion.identity).GetComponent<Guard>();
            rewardGuard.enabled = false;
            game.Necromancer.Energy.TrySpend(50);
            float energyBefore = game.Necromancer.Energy.Current;
            rewardGuard.Combat.TakeDamage(1000);
            Require(Mathf.Approximately(game.Necromancer.Energy.Current - energyBefore, 7.2f), "Energy harvest increases defender kill reward");
            foreach (var raised in Object.FindObjectsByType<Zombie>(FindObjectsSortMode.None)) Object.Destroy(raised.gameObject);
            yield return null;
            Array.Clear(ranks, 0, ranks.Length);
            // Four vacant homes return together, never during pause.
            var populationSettings = new SerializedObject(population);
            var group = (Transform)populationSettings.FindProperty("civilianGroup").objectReferenceValue;
            int beforeResidents = group.childCount;
            for (int i = 10; i < 14; i++) Object.Destroy(group.GetChild(i).gameObject);
            yield return null;
            population.enabled = true;
            var populationClock = typeof(GameManager).GetField("attemptStartedAt", BindingFlags.Instance | BindingFlags.NonPublic);
            float mark = Time.time + .4f; while (Time.time < mark) yield return null;
            populationClock.SetValue(game, Time.timeAsDouble - (game.ElapsedSeconds + 19));
            Require(game.TryPauseGame(), "Population pause");
            for (int i = 0; i < 5; i++) yield return null;
            Require(group.childCount == beforeResidents - 4, "No arrivals during pause");
            Require(game.TryResumeGame(), "Population resume");
            mark = Time.time + .5f; while (Time.time < mark) yield return null;
            Require(group.childCount == beforeResidents, "Four civilians replenish in one batch");
            population.enabled = false;
            foreach (Transform person in group) person.gameObject.SetActive(false);
            p.enabled = false;
            var settings = new SerializedObject(waves); var schedule = settings.FindProperty("waves"); var sectors = settings.FindProperty("sectors");
            Require(settings.FindProperty("enemyLimit").intValue == 72, "Mass enemy cap is 72");
            var clock = typeof(GameManager).GetField("attemptStartedAt", BindingFlags.Instance | BindingFlags.NonPublic);
            waves.enabled = true;
            for (int i = 0; i < schedule.arraySize; i++)
            {
                var wave = schedule.GetArrayElementAtIndex(i);
                int size = wave.FindPropertyRelative("knights").intValue + wave.FindPropertyRelative("archers").intValue;
                var anchor = (Transform)sectors.GetArrayElementAtIndex(wave.FindPropertyRelative("sector").intValue).FindPropertyRelative("anchor").objectReferenceValue;
                game.Necromancer.transform.position = anchor.position + Vector3.forward * 10;
                clock.SetValue(game, Time.timeAsDouble - wave.FindPropertyRelative("arrivalSeconds").floatValue);
                float until = Time.time + 3;
                while (waves.WavesSpawned <= i && Time.time < until) yield return null;
                Require(waves.WavesSpawned == i + 1 && waves.LivingEnemyCount == size, "Entire mass wave " + (i + 1) + " spawned: " + size);
                foreach (Transform enemy in waves.Reinforcements)
                {
                    if (enemy.TryGetComponent<Crossbowman>(out var ranged)) Require(ranged.Combat.AttackRange == 12, "Wave archers cover expanded spawn sector");
                    if (enemy.TryGetComponent<Guard>(out var melee)) Require(new SerializedObject(melee).FindProperty("detectionRadius").floatValue == 18, "Wave knights acquire distant targets");
                    Object.Destroy(enemy.gameObject);
                }
                yield return null;
            }
            Require(game.TryPauseGame() && game.TryRestartLevel(), "Restart accepted from pause");
            while (game) yield return null;
            yield return null;
            game = Object.FindFirstObjectByType<GameManager>(); p = game.GetComponent<SoulProgression>();
            Require(p.SpellCount == 0 && p.Level == 1 && p.Rank(U.EliteLegion) == 0 && game.GetComponent<NecromancerSpells>().ActiveProjectileCount == 0, "Restart clears cards, weapons and effects");
        }
    }
}
