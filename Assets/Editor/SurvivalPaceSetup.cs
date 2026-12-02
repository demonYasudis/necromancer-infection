using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NecromancerInfection.Editor
{
    public static class SurvivalPaceSetup
    {
        [MenuItem("Necromancer Infection/Match Survival Pace to Tutorial")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorSceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Stop Play Mode and save the scene first.");
            // Read the authored tutorial speed, including any prefab overrides.
            EditorSceneManager.OpenScene(TutorialLevelSetup.ScenePath(1));
            float speed = Object.FindFirstObjectByType<GameManager>().Necromancer.MoveSpeed;
            var scene = EditorSceneManager.OpenScene(MainMenu.SurvivalLevelPath);
            var game = Object.FindFirstObjectByType<GameManager>();
            float duration = new SerializedObject(game.Objective).FindProperty("survivalDuration").floatValue;
            float start = game.StartPoint.position.z;
            float end = start + speed * duration;
            float shift = end - game.CaptureTarget.position.z;
            if (Mathf.Abs(shift) < .01f && Mathf.Abs(game.Necromancer.MoveSpeed - speed) < .001f) return;
            var leader = new SerializedObject(game.Necromancer);
            leader.FindProperty("moveSpeed").floatValue = speed;
            leader.ApplyModifiedPropertiesWithoutUndo();
            game.CaptureTarget.position = new Vector3(game.CaptureTarget.position.x, 0, end);
            game.Ground.transform.position = new Vector3(0, -.25f, (start + end) / 2 + 4);
            game.Ground.transform.localScale = new Vector3(42, .5f, end - start + 24);
            var terrain = game.Ground.GetComponent<Renderer>().sharedMaterial;
            terrain.SetVector("_Road0", new Vector4(0, (start + end) / 2, 3.4f, (end - start) / 2 + 8));
            terrain.SetVector("_Road1", new Vector4(0, end - 2, 6.2f, 5));
            EditorUtility.SetDirty(terrain);

            var scenery = GameObject.Find("Scenery").transform;
            var original = scenery.Cast<Transform>().ToArray();
            // Preserve the town square as a group, with buildings at their original scale.
            foreach (var item in original.Where(item => item.position.z >= 213))
                item.position += Vector3.forward * shift;
            var roadside = original.Where(item => item.position.z < 213).ToArray();
            for (float offset = 220; offset < end - start; offset += 220)
                foreach (var item in roadside)
                {
                    Vector3 position = item.position + Vector3.forward * offset;
                    if (position.z >= end - 16) continue;
                    var prefab = PrefabUtility.GetCorrespondingObjectFromSource(item.gameObject);
                    var copy = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scenery)).transform;
                    copy.SetPositionAndRotation(position, item.rotation);
                    copy.localScale = item.localScale;
                }

            var population = new SerializedObject(game.GetComponent<SurvivalPopulation>());
            var group = (Transform)population.FindProperty("civilianGroup").objectReferenceValue;
            var resident = ((Civilian)population.FindProperty("civilianPrefab").objectReferenceValue).gameObject;
            foreach (var child in group.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            int index = 0;
            for (float z = start + 3; z <= end; z += 18)
            {
                var person = ((GameObject)PrefabUtility.InstantiatePrefab(resident, group)).transform;
                person.position = new Vector3(index % 2 == 0 ? 3.5f : -3.5f, 0, z);
                person.rotation = Quaternion.Euler(0, index++ * 47 % 360, 0);
            }

            var waves = new SerializedObject(game.GetComponent<SurvivalWaves>());
            var schedule = waves.FindProperty("waves");
            var sectors = waves.FindProperty("sectors");
            for (int i = 0; i < schedule.arraySize; i++)
            {
                var wave = schedule.GetArrayElementAtIndex(i);
                var anchor = (Transform)sectors.GetArrayElementAtIndex(wave.FindPropertyRelative("sector").intValue)
                    .FindPropertyRelative("anchor").objectReferenceValue;
                // Keep attacks close enough to engage a moving leader, including rear attacks.
                float offset = i % 4 == 1 ? 10 : i % 4 == 3 ? -5 : 2;
                anchor.position = new Vector3(anchor.position.x, 0,
                    start + speed * wave.FindPropertyRelative("arrivalSeconds").floatValue + offset);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"Survival pace: {speed} m/s, {end - start} m, {duration} seconds; scenery, residents and waves repositioned.");
        }
    }
}
