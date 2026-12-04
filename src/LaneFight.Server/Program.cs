using System;
using LaneFight.Core.Simulation;
using LaneFight.Host;

namespace LaneFight.Server
{
    internal static class Program
    {
        private static void Main()
        {
            MatchHost host = new MatchHost(new MatchConfig(), 0x1A2B3C4Du);
            for (int i = 0; i < 10; i++)
            {
                host.AdvanceIdle();
            }

            Console.WriteLine(
                "LaneFight M0 host OK — tick " + host.Match.Tick
                + ", heroes " + host.Match.Heroes.Count
                + ", hash 0x" + host.Match.ComputeStateHash().ToString("X16"));
        }
    }
}
