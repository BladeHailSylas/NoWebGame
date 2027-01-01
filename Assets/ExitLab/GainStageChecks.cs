#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NoWebGame.Combat.Stats;
using NoWebGame.Moves;
using NoWebGame.Systems.Data;
using NoWebGame.Systems.Time;
using GameTime = NoWebGame.Systems.Time.Time;
using R = NoWebGame.Combat.Stats.GainResource;

namespace ExitLab
{
    public static class GainStageChecks
    {
        // Play Mode의 실제 시전 취소와 첫 일반 구독자 사이를 관찰한다.
        public static void Observe(Ticker clock, Action<long> observer, bool attach)
        {
            if (attach) clock.Gains.Boundary += observer;
            else clock.Gains.Boundary -= observer;
        }

        public static void Run()
        {
            var path = Path.Combine(File.ReadAllText("g1-output-path.txt").Trim(), "gain.txt");
            var lines = new List<string>();
            void Check(bool ok, string label)
            {
                lines.Add((ok ? "PASS " : "FAIL ") + label);
                if (!ok) throw new Exception(label);
            }
            try { Verify(Check); }
            finally { File.WriteAllLines(path, lines); }
        }

        private static void Verify(Action<bool,string> check)
        {
            var clock = new Ticker();
            var q = clock.Gains;
            StatsContainer Target(Ticker owner = null) =>
                new(new BaseStatsContainer(100,0,100,0,100,0,100),owner ?? clock);
            var t = Target();
            var results = new List<GainResult>();
            q.Observed += results.Add;
            int boundaries = 0;
            q.Boundary += tick => boundaries++;
            GainReceipt Add(R kind,int amount,int p=0,int r=0) => q.Enqueue(t,new GainData(kind,amount,p,r));
            void Hit(StatsContainer victim,int n) => victim.QueueDamage(new DamageData(DamageType.Fixed,n,100));
            clock.Step();
            check(boundaries==1 && results.Count==0,"empty tick");
            var receipt=Add(R.Health,20);
            Hit(t,40);
            check(receipt.Queued && receipt.ReceivedTick==1 && t.Health==100,"receipt deferred even when full");
            bool first=false;
            clock.Schedule(1,_=>first=t.Health==80 && boundaries==2);
            clock.Step();
            check(first && results.Single().Before==60 && results[0].After==80,"damage then gain then schedule");
            Add(R.Health,15);Add(R.Health,20);Add(R.Health,25);clock.Step();
            check(results[1].Applied==15 && results[2].Applied==5 && results[2].Overflow==15,"ordered gains");
            check(results[3].Success && results[3].Status==GainStatus.AcceptedZero && results[3].Overflow==25,"full success");
            Add(R.Shield,10);Add(R.SpecialShield,15,100,-100);Hit(t,10);clock.Step();
            check(t.Health==90 && t.Shield==10 && t.SpecialShield==15,"new shields do not absorb prior damage");
            Hit(t,18);clock.Step();
            check(t.Shield==7 && t.SpecialShield==0 && t.Health==90,"special shield first");
            Add(R.Shield,100,20,-25);Add(R.Shield,3,50,50);clock.Step();
            check(t.Shield==103 && results.Last().Adjusted==6,"shield percent and single final floor");
            Add(R.Shield,int.MaxValue);clock.Step();
            check(t.Shield==int.MaxValue && results.Last().Overflow==103,"shield safe cap");
            Add(R.SpecialShield,int.MaxValue);Add(R.SpecialShield,1);clock.Step();
            check(t.SpecialShield==int.MaxValue && results.Last().Status==GainStatus.AcceptedZero,"special safe cap");
            check(t.TrySpendMana(95),"mana cost");
            Add(R.Mana,10,100,-100);
            check(!t.TrySpendMana(10) && t.Mana==5,"no early mana");
            clock.Step();check(t.Mana==15 && t.TrySpendMana(10),"mana ignores modifiers");
            Add(R.Mana,110);clock.Step();
            check(t.Mana==100 && results.Last().Overflow==15,"mana cap");
            var data=new GainData(R.Health,100,20,-25);
            q.Enqueue(t,data);data=new GainData(R.Health,1);
            clock.Step();
            check(results.Last().Adjusted==90 && results.Last().Applied==10 && results.Last().Overflow==80,"snapshot both sides");
            Add(R.Health,10,-100);clock.Step();
            check(results.Last().Success && results.Last().Adjusted==0 && results.Last().Overflow==0,"zero adjusted success");
            check(Add(R.Health,0).Reason==GainReason.InvalidAmount && !Add(R.Mana,-1).Queued,"invalid amounts");
            check(Add((R)999,10).Reason==GainReason.InvalidResource,"invalid kind");
            check(Add(R.Shield,int.MaxValue,int.MaxValue,int.MaxValue).Reason==GainReason.OutOfRange,"large product");
            check(!results.Last().Success && results.Last().Adjusted==null,"rejected not accepted zero");
            check(results.Where(x=>x.Success).All(x=>x.After-x.Before==x.Applied && x.Adjusted==x.Applied+x.Overflow),"conservation");
            Add(R.Shield,7);t.ResetToBase();Add(R.Shield,2);clock.Step();
            check(t.Shield==2 && results[results.Count-2].Reason==GainReason.Lifetime,"reset separates lives");
            var a=Target();var b=Target();var c=Target();
            int deaths=0;
            a.Died+=()=>{
                deaths++;
                c.ResetToBase();
                q.Enqueue(c,new GainData(R.Shield,4));
                Hit(c,9);
                clock.Step();
            };
            b.Died+=()=>deaths++;
            Hit(a,120);Hit(b,120);
            foreach(R res in Enum.GetValues(typeof(R)))q.Enqueue(a,new GainData(res,2));
            q.Enqueue(c,new GainData(R.Shield,20));
            bool after=false;
            long due=clock.TickCount+1;
            q.Boundary+=n=>{if(n==due)after=a.IsDead && b.IsDead && deaths==2;};
            clock.Step();
            check(after && clock.TickCount==due && c.Shield==0 && c.Health==100,"both deaths before gain, frozen reset");
            check(results.Count(x=>x.Reason==GainReason.Dead)==4 && results.Last().Reason==GainReason.Lifetime,"all dead gains denied");
            clock.Step();
            check(c.Shield==4 && c.Health==91 && q.Waiting==0,"callback gain and damage next tick");
            check(!q.Enqueue(a,data).Queued,"already dead");
            var other=new Ticker();
            var context=new NoWebGame.Combat.Runtime.Context(null,null,null,null,null,null,null);
            context.RegisterScheduler(null,other);
            check(context.Gains==other.Gains && context.Gains!=q,"manual context shares only its own gain processor");
            check(other.Gains.Enqueue(t,data).Reason==GainReason.WrongClock,"isolated clocks");
            Add(R.Shield,3);GameTime.Release(clock,null);
            check(q.Released && q.Waiting==0 && results.Last().Reason==GainReason.Released && !other.Gains.Released,"session discard");
            check(!Add(R.Health,3).Queued && results.Select(x=>x.Receipt.Id).Distinct().Count()==results.Count,"unique results after release");

            foreach(bool fail in new[]{false,true})
            {
                var owner=new Ticker();var dead=Target(owner);var live=Target(owner);
                int calls=0;bool ticked=false,threw=false;
                owner.OnTick+=_=>ticked=true;
                owner.Gains.Observed+=x=>{if(x.Status==GainStatus.Discarded)calls++;};
                owner.Gains.Enqueue(live,new GainData(R.Shield,1));
                dead.Died+=()=>{
                    owner.Gains.Enqueue(live,new GainData(R.Shield,2));
                    if(fail)throw new InvalidOperationException("expected death failure");
                    GameTime.Release(owner,null);
                };
                Hit(dead,100);
                try { owner.Step(); } catch(AggregateException) { threw=true; }
                check(threw==fail && !ticked && calls==2 && live.Shield==0 && owner.Gains.Waiting==0,
                    fail?"death exception drops both buffers":"death release drops both buffers");
                bool stopped=false;
                try { owner.Step(); } catch(ObjectDisposedException) { stopped=true; }
                check(stopped && calls==2,"no replay after shutdown");
            }
        }
    }
}
#endif
