using System;
using System.IO;
using System.Linq;
using NoWebGame.Characters;
using NoWebGame.Diagnostics.Runtime;
using NoWebGame.Entities.Core;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Player;
using NoWebGame.Systems.Time;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ExitLab
{
    public static class StatsOverlaySetup
    {
        private const string Source = "Assets/Scenes/Battlefield.unity";

        [MenuItem("ExitLab/Stats/Create Player Check Scene")]
        private static void PlayerCheck() => Create(true);

        [MenuItem("ExitLab/Stats/Create Battle View Scene")]
        private static void BattleView() => Create(false);

        // 다른 씬이나 사용자의 미저장 편집을 닫지 않는다. 검증 사본에서만 새 경로를 만든다.
        private static void Create(bool isolated)
        {
            var source = SceneManager.GetActiveScene();
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                !File.Exists("TargetMaskMigrationTestCopy.marker") || SceneManager.sceneCount != 1 ||
                source.path != Source || source.isDirty || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Open only the saved Battlefield scene in a validation copy in Edit Mode.");

            var path = AssetDatabase.GenerateUniqueAssetPath(isolated
                ? "Assets/Scenes/StatsPlayerCheck.unity" : "Assets/Scenes/StatsBattleView.unity");
            if (!AssetDatabase.CopyAsset(Source, path))
                throw new IOException("Cannot copy Battlefield to " + path);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (scene.path != path) throw new InvalidOperationException("Cannot open " + path);
            var roots = scene.GetRootGameObjects();
            T[] All<T>() where T : Component =>
                roots.SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

            var players = All<PlayerEntity>().Where(p => p.isActiveAndEnabled).ToArray();
            if (players.Length != 1 || All<TickerRunner>().Count(t => t.isActiveAndEnabled) != 1 ||
                !All<Camera>().Any(c => c.isActiveAndEnabled))
                throw new InvalidOperationException("Expected one active Player, one TickerRunner and a camera.");
            var player = players[0];
            var enemies = All<EnemyEntity>().OrderBy(e => e.name, StringComparer.Ordinal).ToArray();
            Entity[] targets = { player };
            if (isolated)
            {
                // Player와 Dummy가 같은 원본 Spec을 참조할 수 있으므로 반드시 복제한 후 수정한다.
                var serialized = new SerializedObject(player);
                var field = serialized.FindProperty("spec");
                var spec = field?.objectReferenceValue as CharacterSpec;
                if (!spec || spec.CharacterVariables == null)
                    throw new InvalidOperationException("Player CharacterSpec or CharacterVariables missing.");
                foreach (var key in new[] { "AllowHealthGain", "AllowManaGain", "AllowAllyBenefit" })
                    if (spec.CharacterVariables.Count(v => v && v.name == key) != 1)
                        throw new InvalidOperationException("Expected exactly one " + key);

                var clone = UnityEngine.Object.Instantiate(spec);
                clone.baseHp = clone.baseMana = 100;
                clone.baseHpGen = clone.baseManaGen = 0;
                var asset = AssetDatabase.GenerateUniqueAssetPath("Assets/Scenes/StatsPlayerSpec.asset");
                AssetDatabase.CreateAsset(clone, asset);
                if (!AssetDatabase.Contains(clone)) throw new IOException("Cannot create " + asset);
                field.objectReferenceValue = clone;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                foreach (var enemy in enemies) enemy.gameObject.SetActive(false);
            }
            else
            {
                targets = targets.Concat(enemies).ToArray();
            }

            var host = new GameObject("Stats Debug Overlay") { tag = "EditorOnly" };
            host.AddComponent<StatsDebugOverlay>().SetTargets(targets);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Cannot save " + path);
            Selection.activeGameObject = host;
            Debug.Log($"[Stats UI] {path} — {targets.Length} rows. Press Play to view stats.");
        }
    }
}
