#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NoWebGame.Combat.Stats;
using NoWebGame.Systems.Time;
using GameTime = NoWebGame.Systems.Time.Time;

namespace ExitLab
{
    // 내부 큐와 영수증은 런타임 어셈블리의 Editor 전용 코드에서만 읽는다.
    public static class GainRegression
    {
        public static int Waiting(Ticker clock) => clock.Gains.Waiting;
        public static List<string> Sessions(string output, string mode)
        {
            var rows=new List<string>();
            var costs=new List<string>{"session,targets,requests,stepStopwatchTicks,frequency,waiting"};
            var previous=Ticker.Instance;
            try
            {
                for(int session=0;session<30;session++)
                {
                    int size=session==29?32:2;
                    int repeats=session==29?4:2;
                    var clock=new Ticker();
                    var queue=clock.Gains;
                    var actors=new List<StatsContainer>();
                    var outcomes=new List<GainResult>();
                    queue.Observed+=outcomes.Add;
                    try
                    {
                        for(int i=0;i<size;i++)
                        {
                            var actor=new StatsContainer(new BaseStatsContainer(100,0,100,0,100,0,100),clock);
                            actors.Add(actor);
                            actor.TrySpendMana(80);
                            for(int j=0;j<repeats;j++)
                                foreach(GainResource resource in Enum.GetValues(typeof(GainResource)))
                                    if(!queue.Enqueue(actor,new GainData(resource,3)).Queued)
                                        throw new Exception("admission failed");
                        }
                        var n=size*repeats*4;
                        if(queue.Waiting!=n || outcomes.Count!=0)throw new Exception("early resolution");
                        var watch=Stopwatch.StartNew();
                        clock.Step();
                        watch.Stop();
                        if(queue.Waiting!=0 || outcomes.Count!=n)throw new Exception("not drained");
                        costs.Add($"{session},{size},{n},{watch.ElapsedTicks},{Stopwatch.Frequency},{queue.Waiting}");
                        clock.Step();
                        foreach(var actor in actors)
                            if(actor.Health!=100 || actor.Mana!=20+3*repeats ||
                                actor.Shield!=3*repeats || actor.SpecialShield!=3*repeats)
                                throw new Exception("state mismatch");
                        queue.Enqueue(actors[0],new GainData(GainResource.Shield,99));
                        GameTime.Release(clock,null);
                        GameTime.Release(clock,null);
                        if(!queue.Released || queue.Waiting!=0 || outcomes.Count!=n+1)
                            throw new Exception("session release");
                        for(int i=0;i<outcomes.Count;i++)
                        {
                            var r=outcomes[i];
                            if(r.Receipt.Id!=i+1)throw new Exception("receipt order");
                            rows.Add($"{session},{r.Receipt.Id},{r.Receipt.ReceivedTick},{r.Resource},{r.Requested},{r.Status},{r.Reason},{r.Before},{r.After},{r.Applied},{r.Overflow}");
                        }
                    }
                    finally { GameTime.Release(clock,null); }
                }
            }
            finally
            {
                Ticker.Instance=previous;
                File.WriteAllLines(Path.Combine(output,mode+"-cost.csv"),costs);
                File.WriteAllLines(Path.Combine(output,mode+"-results.csv"),rows);
            }
            return rows;
        }
    }
}
#endif
