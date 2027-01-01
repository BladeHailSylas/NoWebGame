#if UNITY_EDITOR
using System;
using NoWebGame.Entities.Core;
using NoWebGame.Entities.Enemy;
using NoWebGame.Entities.Player;
using UnityEngine;
using GameTime = NoWebGame.Systems.Time.Time;

namespace NoWebGame.Diagnostics.Runtime
{
    // 복제한 검증 씬의 독립 오브젝트에 둔다. 대상의 비활성화와 UI 수명을 분리한다.
    [DisallowMultipleComponent]
    public sealed class StatsDebugOverlay : MonoBehaviour
    {
        [SerializeField] private Entity[] targets = Array.Empty<Entity>();
        private Row[] rows = Array.Empty<Row>();
        private long? tick;
        private string heading = "Tick  —";
        private GUIStyle label;

        public void SetTargets(Entity[] entities) => targets = entities ?? Array.Empty<Entity>();

        private sealed class Row
        {
            public Entity Target;
            public string Name, Hp, Mp, Shield, Special, State;
            private (int hp, int maxHp, int mp, int maxMp, int shield, int special) last;

            public void Read(Entity entity, int index)
            {
                // Unity의 파괴된 객체도 Missing으로 전환하고 마지막 수치를 지운다.
                if (!entity)
                {
                    if (State != "Missing") Name = $"#{index + 1}  —";
                    Target = null;
                    Clear("Missing");
                    return;
                }
                if (Target != entity)
                {
                    Target = entity;
                    Name = $"#{index + 1}  {entity.name}";
                }
                if (!entity.isActiveAndEnabled) { Clear("Inactive"); return; }
                var stats = entity.TraceContext?.Stats?.Stats;
                if (stats == null)
                {
                    Clear(entity is PlayerEntity || entity is EnemyEntity ? "Waiting" : "N/A");
                    return;
                }

                // 요청량이나 예상 피해를 합산하지 않고 현재 확정된 두 보호막을 각각 읽는다.
                var values = (stats.Health, stats.MaxHealth, stats.Mana, stats.MaxMana,
                              stats.Shield, stats.SpecialShield);
                State = stats.IsDead ? "Dead" : "Alive";
                if (Hp != null && values == last) return;
                last = values;
                Hp = $"{stats.Health}/{stats.MaxHealth}";
                Mp = $"{stats.Mana}/{stats.MaxMana}";
                Shield = stats.Shield.ToString();
                Special = stats.SpecialShield.ToString();
            }

            private void Clear(string state)
            {
                State = state;
                Hp = Mp = Shield = Special = null;
            }
        }

        private void OnDisable()
        {
            rows = Array.Empty<Row>();
            tick = null;
            heading = "Tick  —";
        }

        private void LateUpdate()
        {
            var current = GameTime.Ticker?.TickCount;
            if (tick != current)
            {
                tick = current;
                heading = current.HasValue ? $"Tick  {current.Value}" : "Tick  —";
            }
            if (rows.Length != targets.Length) Array.Resize(ref rows, targets.Length);
            for (int i = 0; i < rows.Length; i++)
                (rows[i] ??= new Row()).Read(targets[i], i);
        }

        // IMGUI는 한 프레임에 여러 번 호출된다. Repaint에서만 캐시를 그리고 입력은 소비하지 않는다.
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Application.isBatchMode) return;
            label ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 15, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                wordWrap = false, richText = false, normal = { textColor = Color.white }
            };
            var matrix = GUI.matrix;
            var color = GUI.color;
            try
            {
                float scale = Mathf.Min(1f, Screen.width / 1000f, Screen.height / (80f + 25f * rows.Length));
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
                GUI.color = new Color(.035f, .055f, .09f, .92f);
                GUI.DrawTexture(new Rect(12, 12, 976, 56 + rows.Length * 25), Texture2D.whiteTexture);
                GUI.color = new Color(.45f, .9f, 1f);
                Cell(24, 16, 550, heading);
                Line(40, "Entity", "HP / Max", "MP / Max", "S", "SS", "State");
                for (int i = 0; i < rows.Length; i++)
                {
                    var r = rows[i];
                    GUI.color = r.State == "Alive" ? Color.white :
                        r.State == "Dead" ? new Color(1f, .62f, .55f) : Color.gray;
                    Line(65 + 25 * i, r.Name, r.Hp, r.Mp, r.Shield, r.Special, r.State);
                }
            }
            finally { GUI.matrix = matrix; GUI.color = color; }
        }

        private void Line(int y, string name, string hp, string mp, string shield, string special, string state)
        {
            Cell(24, y, 205, name);
            Cell(230, y, 205, hp);
            Cell(436, y, 205, mp);
            Cell(642, y, 115, shield);
            Cell(758, y, 115, special);
            Cell(874, y, 108, state);
        }

        private void Cell(int x, int y, int width, string value) =>
            GUI.Label(new Rect(x, y, width, 24), value ?? "—", label);
    }
}
#endif
