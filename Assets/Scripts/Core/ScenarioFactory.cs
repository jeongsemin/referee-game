using System;
using System.Collections.Generic;

namespace RefereeGame.Core
{
    public static class ScenarioFactory
    {
        // 리그가 올라갈수록 새 장면 유형이 열린다.
        static readonly Incident[][] Unlocked =
        {
            new[] { Incident.FoulTackle, Incident.CleanTackle, Incident.Handball },
            new[] { Incident.FoulTackle, Incident.CleanTackle, Incident.Handball, Incident.NaturalArm, Incident.Dive },
            new[] { Incident.FoulTackle, Incident.CleanTackle, Incident.Handball, Incident.NaturalArm, Incident.Dive, Incident.Offside, Incident.Onside },
            new[] { Incident.FoulTackle, Incident.CleanTackle, Incident.Handball, Incident.NaturalArm, Incident.Dive, Incident.Offside, Incident.Onside },
        };

        public static List<Scenario> Create(int leagueIndex, Random random)
        {
            var league = League.All[leagueIndex];
            var pool = Unlocked[leagueIndex];
            var list = new List<Scenario>();
            var bag = new List<Incident>();

            for (int i = 0; i < league.Highlights; i++)
            {
                // 같은 유형이 몰리지 않도록 주머니에서 하나씩 꺼낸다.
                if (bag.Count == 0) bag.AddRange(pool);
                int pick = random.Next(bag.Count);
                var incident = bag[pick];
                bag.RemoveAt(pick);

                var scenario = new Scenario
                {
                    Incident = incident,
                    Severity = PickSeverity(leagueIndex, random),
                    InBox = incident != Incident.Offside && incident != Incident.Onside && random.Next(100) < 45,
                    Minute = MinuteOf(i, league.Highlights, random),
                    Protester = (Temper)random.Next(4),
                    // 상위 리그일수록 차이가 작아 구별이 어렵다.
                    Margin = 1.1f - leagueIndex * 0.22f + (float)random.NextDouble() * 0.2f,
                };
                scenario.Commentary = Describe(scenario, random);
                list.Add(scenario);
            }
            return list;
        }

        // 장면을 전후반에 나눠 고르게 놓는다. 45분을 넘지 않고 순서대로다.
        static int MinuteOf(int i, int count, Random random)
        {
            int first = (count + 1) / 2;
            bool second = i >= first;
            int inHalf = second ? i - first : i, size = second ? count - first : first;
            return (second ? 45 : 0) + 2 + inHalf * 40 / size + random.Next(3);
        }

        static Severity PickSeverity(int leagueIndex, Random random)
        {
            if (leagueIndex == 0) return Severity.Careless;
            int roll = random.Next(100);
            if (roll < 55) return Severity.Careless;
            return roll < 85 ? Severity.Reckless : Severity.Excessive;
        }

        // 해설은 상황만 알려 주고 정답은 드러내지 않는다.
        static string Describe(Scenario s, Random random)
        {
            switch (s.Incident)
            {
                case Incident.Handball:
                case Incident.NaturalArm:
                    return s.InBox ? "페널티 지역 안에서 강한 슈팅! 수비수 쪽으로 향합니다." : "중거리 슈팅이 수비벽을 향합니다.";
                case Incident.Offside:
                case Incident.Onside:
                    return "역습! 최전방으로 긴 패스가 들어갑니다.";
                default:
                    if (s.InBox) return "공격수가 박스 안으로 파고듭니다. 수비수가 태클!";
                    return random.Next(2) == 0 ? "중원 싸움이 치열합니다. 거친 경합!" : "빠른 역습을 수비수가 끊으려 합니다.";
            }
        }
    }
}
