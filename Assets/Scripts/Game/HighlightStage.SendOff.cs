using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 퇴장. 카드 대상 역할(홍룡 공격수, 청해 수비수)을 같은 팀 다른 선수에게 넘기고,
    /// 나간 선수는 숨긴다. 일반 진행에서는 그 선수가 맡던 자리 하나가 빈다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        // 역할을 이어받는 선수(extras 번호)와 일반 진행에서 비는 자리. 순서는 MatchSession의 등번호와 같다.
        static readonly int[] RedHeirs = { 5, 4, 3 }, BlueHeirs = { 5, 3, 4 };
        static readonly int[] RedEmptySlots = { 5, 4, 3 }, BlueEmptySlots = { 19, 16, 17 };

        int redOff, blueOff;

        public void SetSentOff(int red, int blue)
        {
            if (red == redOff && blue == blueOff) return;
            // 인원이 늘어나는 것은 새 경기뿐이므로 일반 진행도 새로 시작한다.
            if (red < redOff || blue < blueOff) openPlay = null;

            Change(ref attacker, redExtras, RedHeirs, ref redOff, red);
            Change(ref defender, blueExtras, BlueHeirs, ref blueOff, blue);

            foreach (var figure in new[] { attacker, defender }) Show(figure, true);
            foreach (var extras in new[] { redExtras, blueExtras })
                foreach (var figure in extras) Show(figure, !IsSentOff(figure));
            ApplyAbsences();
        }

        // 퇴장은 자리를 맞바꾸고, 되돌릴 때는 거꾸로 다시 맞바꾼다.
        static void Change(ref PlayerFigure player, PlayerFigure[] extras, int[] heirs, ref int now, int wanted)
        {
            while (now < wanted) Swap(ref player, ref extras[heirs[now++]]);
            while (now > wanted) Swap(ref player, ref extras[heirs[--now]]);
        }

        static void Swap(ref PlayerFigure a, ref PlayerFigure b)
        {
            var held = a;
            a = b;
            b = held;
        }

        bool IsSentOff(PlayerFigure figure)
        {
            for (int i = 0; i < redOff; i++) if (redExtras[RedHeirs[i]] == figure) return true;
            for (int i = 0; i < blueOff; i++) if (blueExtras[BlueHeirs[i]] == figure) return true;
            return false;
        }

        // 켜고 끄기(SetActive)는 장면마다 바뀌므로, 그리는 것만 끈다.
        static void Show(PlayerFigure figure, bool visible)
        {
            foreach (var renderer in figure.Root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible;
        }

        /// <summary>
        /// 일반 진행 중 퇴장당하는 선수가 실제로 사라지도록 자리를 맞춘다. 퇴장은 카드 대상 역할의 선수가 나가는 방식이므로,
        /// 반칙한 선수를 그 역할로 돌려 두면 SetSentOff가 그 선수를 내보낸다. SetSentOff보다 먼저 부른다.
        /// </summary>
        public void PrepareDismissal(int slot)
        {
            if (openPlayers == null) return;
            bool red = slot < Size;
            int heroSlot = red ? 8 : Size + 1;
            if (slot == heroSlot) return;
            var extras = red ? redExtras : blueExtras;
            var figure = openPlayers[slot];
            int k = System.Array.IndexOf(extras, figure);
            if (k < 0) return;
            var hero = red ? attacker : defender;
            extras[k] = hero;
            if (red) attacker = figure;
            else defender = figure;
            openPlayers[slot] = hero;
            openPlayers[heroSlot] = figure;
        }

        void ApplyAbsences()
        {
            if (openPlay == null) return;
            for (int i = 0; i < redOff; i++) openPlay.SendOff(RedEmptySlots[i]);
            for (int i = 0; i < blueOff; i++) openPlay.SendOff(BlueEmptySlots[i]);
        }
    }
}