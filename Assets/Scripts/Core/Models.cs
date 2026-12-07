// 게임 규칙 데이터. UnityEngine에 의존하지 않아 에디터 없이도 테스트할 수 있다.
namespace RefereeGame.Core
{
    public enum Incident { FoulTackle, CleanTackle, Dive, Handball, NaturalArm, Offside, Onside }

    public enum Call { PlayOn, Foul, Simulation, Offside }

    public enum Card { None, Yellow, Red }

    public enum Severity { Careless, Reckless, Excessive }

    public enum Position { Behind, Side, Far }

    public enum Temper { Calm, Hothead, Veteran, Actor }

    /// <summary>판정이 확정된 뒤의 관중 분위기.</summary>
    public enum Mood { Cheer, Murmur, Angry }

    /// <summary>공격은 홈(홍룡), 수비는 원정(청해)이다.</summary>
    public enum Side { Attack, Defence }

    public sealed class Scenario
    {
        public Incident Incident;
        public Severity Severity;
        public bool InBox;
        public int Minute;
        public string Commentary;
        public Temper Protester;
        /// <summary>연출용 오차(m). 오프사이드 폭, 헛다리 간격 등.</summary>
        public float Margin;

        public Call CorrectCall
        {
            get
            {
                switch (Incident)
                {
                    case Incident.FoulTackle:
                    case Incident.Handball: return Call.Foul;
                    case Incident.Dive: return Call.Simulation;
                    case Incident.Offside: return Call.Offside;
                    default: return Call.PlayOn;
                }
            }
        }

        public Card CorrectCard
        {
            get
            {
                if (Incident == Incident.Dive) return Card.Yellow;
                if (Incident != Incident.FoulTackle) return Card.None;
                if (Severity == Severity.Excessive) return Card.Red;
                return Severity == Severity.Reckless ? Card.Yellow : Card.None;
            }
        }

        /// <summary>카드를 받을 수 있는 쪽. 태클은 수비(청해 4번), 다이빙은 공격(홍룡 9번)이다.</summary>
        public Side Offender { get { return Incident == Incident.Dive ? Side.Attack : Side.Defence; } }

        public bool CardsApply { get { return Incident == Incident.FoulTackle || Incident == Incident.Dive; } }

        /// <summary>이미 경고를 받은 선수가 또 경고감이면 두 번째 경고로 퇴장이다.</summary>
        public Card CardFor(int priorYellows)
        {
            var card = CorrectCard;
            return card == Card.Yellow && priorYellows > 0 ? Card.Red : card;
        }
    }

    public sealed class League
    {
        public string Name;
        public int Highlights;
        public int Replays;
        public int VarChecks;
        /// <summary>판정 제한 시간(초). 0이면 제한 없음.</summary>
        public float DecisionSeconds;
        public int ProtestBase;
        public int PassRating;

        public static readonly League[] All =
        {
            new League { Name = "유소년 리그 (튜토리얼)", Highlights = 10, Replays = 3, VarChecks = 0, DecisionSeconds = 0f,  ProtestBase = 15, PassRating = 55 },
            new League { Name = "지역 아마추어 리그",     Highlights = 11, Replays = 2, VarChecks = 0, DecisionSeconds = 15f, ProtestBase = 35, PassRating = 65 },
            new League { Name = "프로 1부 리그",          Highlights = 12, Replays = 1, VarChecks = 1, DecisionSeconds = 10f, ProtestBase = 50, PassRating = 70 },
            new League { Name = "국제 대회",              Highlights = 12, Replays = 1, VarChecks = 2, DecisionSeconds = 7f,  ProtestBase = 60, PassRating = 75 },
        };
    }
}
