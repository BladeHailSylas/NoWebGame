using NoWebGame.Combat.Definitions;
using NoWebGame.Combat.Mechanisms;
using NoWebGame.Moves;
using NoWebGame.Entities.Relations;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Editor;



using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExitLab
{
    public static class TargetMaskMigrationChecks
    {
        private static readonly List<string> Results = new();
        private const string Scratch = "Assets/ExitLab/TargetMigrationCheckTemp";
        private static void Check(bool ok, string name)
        { if (!ok) throw new InvalidOperationException(name); Results.Add("PASS " + name); }
        private static void ExpectBlocked(Action action, string name)
        {
            try { action(); }
            catch (InvalidOperationException) { Check(true, name); return; }
            throw new InvalidOperationException("Expected rejection: " + name);
        }
        private static void RequireTestCopy()
        {
            if (!Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Run only in an explicitly marked batch validation copy.");
        }
        private static string Ids(SkillData asset)
        {
            var values = new HashSet<string>();
            using var serialized = new SerializedObject(asset);
            var it = serialized.GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ManagedReference)
                    values.Add(it.managedReferenceId + ":" + it.managedReferenceFullTypename);
            return string.Join("|", values.OrderBy(v => v, StringComparer.Ordinal));
        }
        // 현재 에셋의 명시 정책을 기준으로 검증합니다. 구형 Mask로 관계를 역산하지 않습니다.
        private static void Policies(SkillData asset, string label)
        {
            Check(asset != null, label + " loads as SkillData");
            var path = AssetDatabase.GetAssetPath(asset);
            var rows = new List<TargetMaskMigration.Row>();
            TargetMaskMigration.AnalyzeText(path, File.ReadAllText(path), rows);
            var expected = rows.ToDictionary(r => long.Parse(r.Reference));
            using var serialized = new SerializedObject(asset);
            var it = serialized.GetIterator();
            var seen = new HashSet<long>();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ManagedReference ||
                    !seen.Add(it.managedReferenceId) || it.managedReferenceValue is not NewMechanism node) continue;
                Check(expected.TryGetValue(it.managedReferenceId, out var row) && row.Status == "UNCHANGED" &&
                    row.Type == node.GetType().Name && node.Targeting.IsValid &&
                    (int)node.Targeting.Relations == row.Relations,
                    $"{label} rid={it.managedReferenceId} {node.GetType().Name} {node.Targeting.Relations}");
                expected.Remove(it.managedReferenceId);
            }
            Check(expected.Count == 0, label + " no missing nodes");
        }

        private static void CheckInvalidInputs()
        {
            // 이미 v1인 저장 데이터는 상충하는 과거 비트가 있어도 관계를 바꾸지 않습니다.
            const string header = "    - rid: 7\n      type: {class: DamageMechanism, ns: NoWebGame.Combat.Mechanisms, asm: Assembly-CSharp}\n      data:\n";
            const string oldMask = "        mask:\n          serializedVersion: 2\n          m_Bits: 128\n";
            const string current = "        targetMaskVersion: 1\n        targetRelations: 2\n";
            var cleanup = new List<TargetMaskMigration.Row>();
            var cleaned = TargetMaskMigration.AnalyzeText("memory", header + oldMask + current, cleanup);
            Check(cleaned.After == header + current && cleanup.Single().Status == "CLEAN", "v1 Ally wins over stale Foe bits");
            var ambiguous = new List<TargetMaskMigration.Row>();
            var duplicate = TargetMaskMigration.AnalyzeText("memory", header + oldMask + oldMask + current, ambiguous);
            Check(duplicate.After == duplicate.Before && ambiguous.Single().Status == "REVIEW", "duplicate mask blocks cleanup");
            foreach (var version in new[] { "", "0", "99", "1" })
            {
                var text = "    - rid: 7\n      type: {class: DamageMechanism, ns: NoWebGame.Combat.Mechanisms, asm: Assembly-CSharp}\n" +
                    "      data:\n        mask:\n          serializedVersion: 2\n          m_Bits: 0\n";
                if (version != "") text += "        targetMaskVersion: " + version + "\n";
                if (version == "1") text += "        targetRelations: 128\n";
                var rows = new List<TargetMaskMigration.Row>();
                var result = TargetMaskMigration.AnalyzeText("memory", text, rows);
                if (version == "" || version == "0") Check(!result.After.Contains("        mask:") && result.After.Contains("targetRelations: 0"), "legacy None import strips physical mask");
                Check(rows.Count == 1 && rows[0].Status == (version == "99" || version == "1" ? "REVIEW" : "CONVERT"),
                    "invalid or legacy input detected: " + (version == "" ? "missing" : version));
            }
        }

        /// <summary>첫 적용 전 사본에서만 실행합니다. 원본 콘텐츠에 쓸 최소 변경 결과를 검증합니다.</summary>
        public static void ApplyAndVerify()
        {
            RequireTestCopy(); Results.Clear();
            if (AssetDatabase.IsValidFolder(Scratch)) throw new InvalidOperationException("Scratch folder already exists; no cleanup of pre-existing data.");
            var createdScratch = false;
            try
            {
                var plan = TargetMaskMigration.Scan();
                TargetMaskMigration.WriteReport(plan, Path.GetFullPath(Application.dataPath + "/../../target-stage3-dry-run.txt"));
                Check(!plan.HasReview && plan.Files.Count > 0, "dry-run has only approved conversions");
                var untouched = plan.Rows.Select(r => r.Path).Distinct()
                    .Except(plan.Files.Select(f => f.Path)).ToDictionary(p => p, File.ReadAllBytes);
                var identities = plan.Files.ToDictionary(f => f.Path, f => Ids(AssetDatabase.LoadAssetAtPath<SkillData>(f.Path)));
                foreach (var file in plan.Files)
                {
                    // 허용한 필드를 제외한 YAML은 바이트 단위로 유지되어야 합니다.
                    string Payload(string value) => Regex.Replace(Regex.Replace(value,
                        @"(?m)^        (mask|enemyMask):\r?\n          serializedVersion: 2\r?\n          m_Bits: \d+\r?\n", ""),
                        @"(?m)^        (targetMaskVersion|targetRelations): \d+\r?\n", "");
                    Check(Payload(file.Before) == Payload(file.After), "only policy fields changed: " + file.Path);
                    var again = TargetMaskMigration.AnalyzeText(file.Path, file.After, new List<TargetMaskMigration.Row>());
                    Check(again.After == file.After, "text transform idempotent: " + file.Path);
                }
                var sample = "    - rid: 7\n      type: {class: MeleeMechanism, ns: NoWebGame.Combat.Mechanisms, asm: Assembly-CSharp}\n" +
                    "      data:\n        angleDeg: 120\n        mask:\n          serializedVersion: 2\n          m_Bits: 128\n" +
                    "        enemyMask:\n          serializedVersion: 2\n          m_Bits: 128\n";
                void Review(string text, string name)
                {
                    var rows = new List<TargetMaskMigration.Row>(); TargetMaskMigration.AnalyzeText("synthetic.asset", text, rows);
                    Check(rows.Any(r => r.Status == "REVIEW"), name);
                }
                Review(sample.Replace("m_Bits: 128", "m_Bits: 64"), "You is not automatically converted");
                Review(sample.Replace("m_Bits: 128", "m_Bits: 136"), "mixed wall mask requires review");
                Review(sample.Replace("m_Bits: 128", "m_Bits: 4294967295"), "Everything requires review");
                Review(sample.Replace("angleDeg: 120", "targetMaskVersion: 99\n        angleDeg: 120"), "unknown version rejected");
                Review(sample.Replace("angleDeg: 120", "targetMaskVersion: 1\n        targetRelations: 128\n        angleDeg: 120"), "invalid relative bits rejected");
                Review(Regex.Replace(sample, @"(enemyMask:\r?\n          serializedVersion: 2\r?\n          m_Bits: )128", "${1}0"), "Melee double-mask disagreement rejected");
                var changedHash = plan.Files[0].Hash; plan.Files[0].Hash = "changed";
                ExpectBlocked(() => TargetMaskMigration.Apply(plan, "unused"), "stale dry-run rejected before writing");
                plan.Files[0].Hash = changedHash;
                plan.Rows.Add(new TargetMaskMigration.Row { Status = "REVIEW" });
                ExpectBlocked(() => TargetMaskMigration.Apply(plan, "unused"), "review blocks entire plan"); plan.Rows.RemoveAt(plan.Rows.Count - 1);
                var dirty = AssetDatabase.LoadAssetAtPath<SkillData>(plan.Files[0].Path); EditorUtility.SetDirty(dirty);
                ExpectBlocked(() => TargetMaskMigration.Apply(plan, "unused"), "unsaved asset edits protected"); EditorUtility.ClearDirty(dirty);
                foreach (var file in plan.Files) Check(File.ReadAllText(file.Path) == file.Before, "rejected operations preserve file: " + file.Path);
                var backup = Path.GetFullPath(Application.dataPath + "/../../target-stage3-validation-backup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff"));
                TargetMaskMigration.Apply(plan, backup);
                foreach (var file in plan.Files)
                {
                    Check(File.ReadAllText(file.Path) == file.After, "applied exact reviewed bytes: " + file.Path);
                    var asset = AssetDatabase.LoadAssetAtPath<SkillData>(file.Path);
                    Check(Ids(asset) == identities[file.Path], "managed reference IDs/types preserved: " + file.Path);
                    Policies(asset, file.Path);
                    Resources.UnloadAsset(asset);
                    Policies(AssetDatabase.LoadAssetAtPath<SkillData>(file.Path), "unload/reload " + file.Path);
                }
                foreach (var pair in untouched)
                    Check(File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value), "untouched asset " + pair.Key);
                var migrated = TargetMaskMigration.Scan();
                Check(!migrated.HasReview && migrated.Files.Count == 0, "second full scan produces zero changes");
                TargetMaskMigration.Apply(migrated, backup); // 빈 재실행에서는 백업을 덮어쓰지 않습니다.
                Check(!TargetMaskMigration.Scan().HasReview, "repeat apply safe");

                // 원본을 재저장하지 않고 복제본만 Unity에서 저장·재로드합니다.
                AssetDatabase.CreateFolder("Assets/ExitLab", "TargetMigrationCheckTemp"); createdScratch = true;
                foreach (var file in plan.Files)
                {
                    var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<SkillData>(file.Path));
                    var path = AssetDatabase.GenerateUniqueAssetPath(Scratch + "/RoundTrip.asset");
                    AssetDatabase.CreateAsset(copy, path); AssetDatabase.SaveAssetIfDirty(copy);
                    var identity = Ids(copy); var json = EditorJsonUtility.ToJson(copy);
                    Resources.UnloadAsset(copy);
                    var loaded = AssetDatabase.LoadAssetAtPath<SkillData>(path);
                    Check(Ids(loaded) == identity && EditorJsonUtility.ToJson(loaded) == json, "Unity save/reload preserves complete graph: " + file.Path);
                    Policies(loaded, "saved copy");
                }
                Check(TargetMaskDrawersCheck(), "Inspector masks and new-object defaults");
                Debug.Log($"TargetMaskMigrationChecks PASS {Results.Count}");
            }
            catch (Exception error) { Results.Add("FAIL " + error); throw; }
            finally
            {
                if (createdScratch) AssetDatabase.DeleteAsset(Scratch);
                File.WriteAllLines(Path.GetFullPath(Application.dataPath + "/../../target-stage3-migration-tests.txt"), Results);
            }
        }
        private static bool TargetMaskDrawersCheck()
        {
            if (TargetRelationMaskDrawer.FromSelection(-1) != 31 || TargetRelationMaskDrawer.FromSelection(0) != 0) return false;
            var node = (NewMechanism)TargetMaskEditorDefaults.Create(typeof(DamageMechanism));
            if (node.Targeting.Version != 1 || node.Targeting.Relations != TargetRelationMask.None) return false;
            var asset = ScriptableObject.CreateInstance<SkillData>();
            try
            {
                asset.mechanismData = new MechanismData { mechanism = node };
                using var so = new SerializedObject(asset);
                var field = so.FindProperty("mechanismData").FindPropertyRelative("mechanism");
                var mask = field.FindPropertyRelative("targetRelations"); var version = field.FindPropertyRelative("targetMaskVersion");
                if (field.FindPropertyRelative("mask") != null || mask == null || version.intValue != 1 || mask.intValue != 0) return false;
                var drawer = new TargetRelationMaskDrawer();
                var normal = drawer.GetPropertyHeight(mask, GUIContent.none);
                mask.intValue = 128;
                return drawer.GetPropertyHeight(mask, GUIContent.none) > normal;
            }
            finally { Object.DestroyImmediate(asset); }
        }
        /// <summary>적용된 콘텐츠를 재시작 후 확인합니다. 에셋은 변경하지 않습니다.</summary>
        public static void VerifyMigrated()
        {
            Results.Clear();
            var plan = TargetMaskMigration.Scan();
            Check(!plan.HasReview && plan.Files.Count == 0, "all saved Mechanisms migrated / idempotent");
            foreach (var path in plan.Rows.Select(r => r.Path).Distinct()) Policies(AssetDatabase.LoadAssetAtPath<SkillData>(path), path);
            CheckInvalidInputs();
            var obsolete = typeof(MeleeMechanism).GetField("enemyMask");
            Check(obsolete == null, "Melee has no serialized physics mask");
            // 생성자는 구형 역직렬화와 공유하므로 새 객체에만 명시적으로 정책을 지정합니다.
            var types = TypeCache.GetTypesDerivedFrom<INewMechanism>()
                .Where(t => !t.IsAbstract && t.Namespace == typeof(DamageMechanism).Namespace).ToArray();
            Check(types.Length > 0, "runtime mechanism types discovered");
            foreach (var type in types.OrderBy(t => t.Name))
            {
                var node = TargetMaskEditorDefaults.Create(type) as NewMechanism;
                Check(node != null && node.Targeting.IsValid && node.Targeting.Relations == TargetRelationMask.None,
                    type.Name + " editor default v1 None");
            }
            var sample = new DamageMechanism();
            Check(sample.Targeting.Version == 0, "unconfigured compatibility sample stays v0");
            sample.ConfigureRelativeTargets(TargetRelationMask.Self);
            Check(sample.Targeting.IsValid && sample.Targeting.Relations == TargetRelationMask.Self, "explicit runtime Self");
            Check(TargetMaskDrawersCheck(), "Inspector defaults");
            Debug.Log($"Target policy scan: {plan.ScannedFiles} files, {plan.Rows.Count} nodes");
            File.WriteAllLines(Path.GetFullPath(Application.dataPath + "/../../target-stage3-reload-tests.txt"), Results);
            Debug.Log($"TargetMaskMigrationReload PASS {Results.Count}");
        }
    }
}
