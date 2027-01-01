using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using NoWebGame.Combat.Stats;
using NoWebGame.Entities.Player;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    public static partial class V02IntegrationChecks
    {
        [MenuItem("ExitLab/Gain/Health 20")] static void PreviewHealth()=>PreviewGain(GainResource.Health);
        [MenuItem("ExitLab/Gain/Shield 20")] static void PreviewShield()=>PreviewGain(GainResource.Shield);
        [MenuItem("ExitLab/Gain/SpecialShield 20")] static void PreviewSpecial()=>PreviewGain(GainResource.SpecialShield);
        [MenuItem("ExitLab/Gain/Mana 20")] static void PreviewMana()=>PreviewGain(GainResource.Mana);
        [MenuItem("ExitLab/Gain/Shield 20 and hit 20")] static void PreviewBoth()=>PreviewGain(GainResource.Shield,true);

        // 수동 관찰용이다. 자동 검증 사본에서만 실제 수신 API를 한 번 호출한다.
        static void PreviewGain(GainResource kind,bool hit=false)
        {
            if(!Application.isPlaying || Application.isBatchMode || !File.Exists("TargetMaskMigrationTestCopy.marker"))
                throw new InvalidOperationException("Open a validation copy in Play Mode");
            var player=UnityEngine.Object.FindFirstObjectByType<PlayerEntity>();
            var clock=GameTime.Ticker;
            if(!player || clock==null)throw new InvalidOperationException("Active Player and combat clock required");
            var stats=((StatsBridge)Get(player,"_statsBridge")).Stats;
            string State()=>$"HP={stats.Health}/{stats.MaxHealth} MP={stats.Mana}/{stats.MaxMana} S={stats.Shield} SS={stats.SpecialShield}";
            string before=State();
            var receipt=kind switch {
                GainResource.Health=>player.GainHealth(player,20),
                GainResource.Shield=>player.GainShield(player,20),
                GainResource.SpecialShield=>player.GainSpecialShield(player,20),
                _=>player.GainMana(player,20)
            };
            if(hit)player.TakeDamage(new DamageData(DamageType.Fixed,20,100,attacker:player.transform));
            Debug.Log($"[GainPreview] {kind} #{receipt.Id} tick={clock.TickCount} queued={receipt.Queued} reason={receipt.Reason} before={before} received={State()}");
            clock.Schedule(1,t=>Debug.Log($"[GainPreview] #{receipt.Id} next={t} {State()}"));
        }
    }
}
